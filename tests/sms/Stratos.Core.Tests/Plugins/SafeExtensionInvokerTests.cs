// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Plugins;
using Stratos.Core.Results;

namespace Stratos.Core.Tests.Plugins;

/// <summary>
/// Tests for <see cref="SafeExtensionInvoker"/>. Time comes from a <see cref="ManualTimeProvider"/>, so no test
/// waits for a timeout or a cool-down; the real-time guard only stops a broken test from hanging.
/// </summary>
public sealed class SafeExtensionInvokerTests
{
    private static readonly TimeSpan _guard = TimeSpan.FromSeconds(10);

    private static readonly ExtensionInvokerOptions _options = new()
    {
        CallTimeout = TimeSpan.FromSeconds(10),
        FailureThreshold = 3,
        CoolDown = TimeSpan.FromSeconds(60),
    };

    private readonly ManualTimeProvider _clock = new(Samples.Now);
    private readonly RecordingExtensionFailureLog _log = new();
    private readonly SafeExtensionInvoker _sut;

    /// <summary>Creates the invoker under test with a threshold of 3, a 10 s timeout, and a 60 s cool-down.</summary>
    public SafeExtensionInvokerTests() => _sut = new SafeExtensionInvoker(_options, _clock, _log);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<Result<string>> CallAsync(ScriptedExtension extension, CancellationToken cancellationToken = default) =>
        _sut.InvokeAsync(extension, (e, token) => e.RunAsync(token), cancellationToken);

    private async Task OpenCircuitAsync(ScriptedExtension failing)
    {
        for (var i = 0; i < _options.FailureThreshold; i++)
        {
            (await CallAsync(failing, Token)).IsFailure.Should().BeTrue();
        }
    }

    /// <summary>Verifies that a healthy extension's value comes back and leaves no trace.</summary>
    [Fact]
    public async Task InvokeAsync_HealthyExtension_ReturnsItsValue()
    {
        // Arrange
        var extension = ScriptedExtension.Healthy();

        // Act
        var result = await CallAsync(extension, Token);

        // Assert
        result.Value.Should().Be("ok");
        _sut.GetUnhealthy().Should().BeEmpty();
        _log.Entries.Should().BeEmpty();
    }

    /// <summary>Verifies that a slow extension that honors its token is cut off at the timeout.</summary>
    [Fact]
    public async Task InvokeAsync_ExtensionExceedsTimeout_ReturnsTimedOutError()
    {
        // Arrange
        var extension = new ScriptedExtension(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return "late";
        });

        // Act
        var pending = CallAsync(extension, Token);
        _clock.Advance(_options.CallTimeout);
        var result = await pending.WaitAsync(_guard, Token);

        // Assert
        result.Error.Should().Be(PluginErrors.ExtensionTimedOut);
        _log.Entries.Should().Equal("failed:Timeout");
    }

    /// <summary>Verifies that an extension that ignores its token still cannot hold the caller past the timeout.</summary>
    [Fact]
    public async Task InvokeAsync_ExtensionIgnoresToken_StillReturnsAtTheTimeout()
    {
        // Arrange
        var never = new TaskCompletionSource<string>();
        var extension = new ScriptedExtension(_ => never.Task);

        // Act
        var pending = CallAsync(extension, Token);
        _clock.Advance(_options.CallTimeout);
        var result = await pending.WaitAsync(_guard, Token);
        never.SetResult("late");

        // Assert
        result.Error.Should().Be(PluginErrors.ExtensionTimedOut);
    }

    /// <summary>Verifies that an extension that blocks its thread does not block the caller.</summary>
    [Fact]
    public async Task InvokeAsync_ExtensionBlocksItsThread_ReturnsControlToTheCaller()
    {
        // Arrange
        using var gate = new ManualResetEventSlim();
        var extension = new ScriptedExtension(_ =>
        {
            gate.Wait(_guard, CancellationToken.None);
            return Task.FromResult("late");
        });

        // Act
        var pending = CallAsync(extension, Token);
        var returnedBeforeTheExtensionFinished = !pending.IsCompleted;
        _clock.Advance(_options.CallTimeout);
        var result = await pending.WaitAsync(_guard, Token);
        gate.Set();

        // Assert
        returnedBeforeTheExtensionFinished.Should().BeTrue();
        result.Error.Should().Be(PluginErrors.ExtensionTimedOut);
    }

    /// <summary>Verifies that an exception becomes an error that does not repeat the plugin's text.</summary>
    [Fact]
    public async Task InvokeAsync_ExtensionThrows_ReturnsFailedErrorAndLogsTheException()
    {
        // Arrange
        var extension = ScriptedExtension.Failing("secret-detail");

        // Act
        var result = await CallAsync(extension, Token);

        // Assert
        result.Error.Should().Be(PluginErrors.ExtensionFailed);
        result.Error.Message.Should().NotContain("secret-detail");
        _log.Entries.Should().Equal("failed:Exception");
        _log.Exceptions.Should().ContainSingle().Which.Message.Should().Be("secret-detail");
    }

    /// <summary>Verifies that an extension that breaks the contract by returning null counts as a failure.</summary>
    [Fact]
    public async Task InvokeAsync_ExtensionReturnsNull_CountsAsFailure()
    {
        // Arrange
        var extension = ScriptedExtension.Healthy();

        // Act
        var result = await _sut.InvokeAsync<ScriptedExtension, string?>(extension, (_, _) => Task.FromResult<string?>(null), Token);

        // Assert
        result.Error.Should().Be(PluginErrors.ExtensionFailed);
        _log.Exceptions.Should().ContainSingle().Which.Should().BeOfType<InvalidOperationException>();
    }

    /// <summary>Verifies the <see cref="ValueTask{TResult}"/> overload for success and for failure.</summary>
    [Fact]
    public async Task InvokeAsync_ValueTaskOperation_ReturnsValueOrError()
    {
        // Arrange
        var healthy = ScriptedExtension.Healthy();
        var failing = ScriptedExtension.Failing();

        // Act
        var ok = await _sut.InvokeAsync(healthy, (e, token) => new ValueTask<string>(e.RunAsync(token)), Token);
        var failed = await _sut.InvokeAsync(failing, (e, token) => new ValueTask<string>(e.RunAsync(token)), Token);

        // Assert
        ok.Value.Should().Be("ok");
        failed.Error.Should().Be(PluginErrors.ExtensionFailed);
    }

    /// <summary>Verifies that the extension is quarantined on the failure that reaches the threshold, and not before.</summary>
    [Fact]
    public async Task InvokeAsync_FailuresReachThreshold_QuarantinesAndStopsCalling()
    {
        // Arrange
        var extension = ScriptedExtension.Failing();

        // Act
        await CallAsync(extension, Token);
        await CallAsync(extension, Token);
        var quarantinedTooEarly = _sut.IsQuarantined(typeof(ScriptedExtension));
        var third = await CallAsync(extension, Token);
        var fourth = await CallAsync(extension, Token);

        // Assert
        quarantinedTooEarly.Should().BeFalse();
        third.Error.Should().Be(PluginErrors.ExtensionFailed);
        fourth.Error.Should().Be(PluginErrors.ExtensionQuarantined);
        extension.Calls.Should().Be(3);
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeTrue();
        _log.Entries.Should().Equal("failed:Exception", "failed:Exception", "failed:Exception", "circuit:Open");
    }

    /// <summary>Verifies that the quarantine state names what the plugin list needs.</summary>
    [Fact]
    public async Task GetUnhealthy_QuarantinedExtension_ReportsStateAndRetryTime()
    {
        // Arrange
        await OpenCircuitAsync(ScriptedExtension.Failing());

        // Act
        var unhealthy = _sut.GetUnhealthy();

        // Assert
        unhealthy.Should().ContainSingle().Which.Should().Be(new ExtensionHealth(
            typeof(ScriptedExtension),
            CircuitState.Open,
            3,
            ExtensionFailureKind.Exception,
            Samples.Now,
            Samples.Now + _options.CoolDown));
    }

    /// <summary>Verifies that a success in between restarts the count, so only failures in a row quarantine.</summary>
    [Fact]
    public async Task InvokeAsync_SuccessBetweenFailures_ResetsTheCount()
    {
        // Arrange
        var fail = true;
        var extension = new ScriptedExtension(_ => fail
            ? Task.FromException<string>(new InvalidOperationException("boom"))
            : Task.FromResult("ok"));

        // Act
        await CallAsync(extension, Token);
        await CallAsync(extension, Token);
        fail = false;
        await CallAsync(extension, Token);
        fail = true;
        await CallAsync(extension, Token);
        await CallAsync(extension, Token);

        // Assert
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeFalse();
        _sut.GetUnhealthy().Should().ContainSingle().Which.Should().Match<ExtensionHealth>(
            health => health.State == CircuitState.Closed && health.ConsecutiveFailures == 2);
    }

    /// <summary>Verifies that a timeout counts toward the threshold like an exception does.</summary>
    [Fact]
    public async Task InvokeAsync_TimeoutsReachThreshold_Quarantines()
    {
        // Arrange
        var never = new TaskCompletionSource<string>();
        var extension = new ScriptedExtension(_ => never.Task);

        // Act
        for (var i = 0; i < _options.FailureThreshold; i++)
        {
            var pending = CallAsync(extension, Token);
            _clock.Advance(_options.CallTimeout);
            await pending.WaitAsync(_guard, Token);
        }

        // Assert
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeTrue();
        _sut.GetUnhealthy().Should().ContainSingle().Which.LastFailure.Should().Be(ExtensionFailureKind.Timeout);
    }

    /// <summary>Verifies that the cool-down is respected to the second.</summary>
    [Fact]
    public async Task InvokeAsync_CoolDownNotOver_StaysQuarantined()
    {
        // Arrange
        var extension = ScriptedExtension.Failing();
        await OpenCircuitAsync(extension);
        _clock.Advance(_options.CoolDown - TimeSpan.FromSeconds(1));

        // Act
        var result = await CallAsync(extension, Token);

        // Assert
        result.Error.Should().Be(PluginErrors.ExtensionQuarantined);
        extension.Calls.Should().Be(3);
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeTrue();
    }

    /// <summary>Verifies that a successful trial call after the cool-down closes the circuit.</summary>
    [Fact]
    public async Task InvokeAsync_TrialCallSucceeds_ClosesTheCircuit()
    {
        // Arrange
        var healthy = false;
        var extension = new ScriptedExtension(_ => healthy
            ? Task.FromResult("ok")
            : Task.FromException<string>(new InvalidOperationException("boom")));
        await OpenCircuitAsync(extension);
        _clock.Advance(_options.CoolDown);
        healthy = true;

        // Act
        var trial = await CallAsync(extension, Token);
        var after = await CallAsync(extension, Token);

        // Assert
        trial.Value.Should().Be("ok");
        after.Value.Should().Be("ok");
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeFalse();
        _sut.GetUnhealthy().Should().BeEmpty();
        _log.Entries.Skip(4).Should().Equal("circuit:HalfOpen", "circuit:Closed");
    }

    /// <summary>Verifies that a failed trial call opens the circuit again for a whole new cool-down.</summary>
    [Fact]
    public async Task InvokeAsync_TrialCallFails_OpensAgainWithNewCoolDown()
    {
        // Arrange
        var extension = ScriptedExtension.Failing();
        await OpenCircuitAsync(extension);
        _clock.Advance(_options.CoolDown);

        // Act
        var trial = await CallAsync(extension, Token);
        var right = await CallAsync(extension, Token);
        _clock.Advance(_options.CoolDown);
        var secondTrial = await CallAsync(extension, Token);

        // Assert
        trial.Error.Should().Be(PluginErrors.ExtensionFailed);
        right.Error.Should().Be(PluginErrors.ExtensionQuarantined);
        secondTrial.Error.Should().Be(PluginErrors.ExtensionFailed);
        extension.Calls.Should().Be(5);
        _log.Entries.Skip(4).Take(3).Should().Equal("circuit:HalfOpen", "failed:Exception", "circuit:Open");
        _sut.GetUnhealthy().Should().ContainSingle().Which.ConsecutiveFailures.Should().Be(5);
    }

    /// <summary>Verifies that two extension types have separate circuits.</summary>
    [Fact]
    public async Task InvokeAsync_OtherExtensionType_IsNotAffected()
    {
        // Arrange
        await OpenCircuitAsync(ScriptedExtension.Failing());
        var other = new OtherScriptedExtension(_ => Task.FromResult("fine"));

        // Act
        var result = await CallAsync(other, Token);

        // Assert
        result.Value.Should().Be("fine");
        _sut.IsQuarantined(typeof(OtherScriptedExtension)).Should().BeFalse();
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeTrue();
    }

    /// <summary>Verifies that a call admitted before the circuit opened cannot close it when it finishes late.</summary>
    [Fact]
    public async Task InvokeAsync_CallAdmittedEarlierFinishesWhileOpen_DoesNotCloseTheCircuit()
    {
        // Arrange
        var release = new TaskCompletionSource<string>();
        var slow = new ScriptedExtension(_ => release.Task);
        var early = CallAsync(slow, Token);
        await OpenCircuitAsync(ScriptedExtension.Failing());

        // Act
        release.SetResult("late");
        var result = await early.WaitAsync(_guard, Token);

        // Assert
        result.Value.Should().Be("late");
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeTrue();
    }

    /// <summary>Verifies that only one trial call runs at a time, however many callers arrive together.</summary>
    [Fact]
    public async Task InvokeAsync_ManyCallersAfterCoolDown_LetsExactlyOneTrialThrough()
    {
        // Arrange
        var release = new TaskCompletionSource<string>();
        var open = ScriptedExtension.Failing();
        await OpenCircuitAsync(open);
        var trial = new ScriptedExtension(_ => release.Task);
        _clock.Advance(_options.CoolDown);

        // Act
        var calls = Enumerable.Range(0, 50).Select(_ => Task.Run(() => CallAsync(trial, Token), Token)).ToArray();
        SpinWait.SpinUntil(() => calls.Count(call => call.IsCompleted) == 49 && trial.Calls == 1, _guard).Should().BeTrue();
        var refused = calls.Where(call => call.IsCompleted).Select(call => call.Result).ToArray();
        var quarantinedWhileTrialRuns = _sut.IsQuarantined(typeof(ScriptedExtension));
        release.SetResult("ok");
        var results = await Task.WhenAll(calls).WaitAsync(_guard, Token);

        // Assert
        refused.Should().HaveCount(49).And.OnlyContain(result => result.Error == PluginErrors.ExtensionQuarantined);
        quarantinedWhileTrialRuns.Should().BeTrue();
        results.Count(result => result.IsSuccess).Should().Be(1);
        trial.Calls.Should().Be(1);
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeFalse();
        _log.Entries.Skip(4).Should().Equal("circuit:HalfOpen", "circuit:Closed");
    }

    /// <summary>Verifies that many failing callers at once open the circuit exactly once and every call gets an answer.</summary>
    [Fact]
    public async Task InvokeAsync_ManyConcurrentFailures_OpensTheCircuitOnce()
    {
        // Arrange
        var extension = ScriptedExtension.Failing();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 200)
            .Select(_ => Task.Run(() => CallAsync(extension, Token), Token)))
            .WaitAsync(_guard, Token);

        // Assert
        results.Should().OnlyContain(result => result.IsFailure);
        results.Count(result => result.Error == PluginErrors.ExtensionFailed).Should().Be(extension.Calls);
        results.Count(result => result.Error == PluginErrors.ExtensionQuarantined).Should().Be(200 - extension.Calls);
        extension.Calls.Should().BeGreaterThanOrEqualTo(_options.FailureThreshold);
        _log.Entries.Count(entry => entry == "circuit:Open").Should().Be(1);
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeTrue();
    }

    /// <summary>Verifies that many healthy callers at once all succeed and leave the extension healthy.</summary>
    [Fact]
    public async Task InvokeAsync_ManyConcurrentSuccesses_AllSucceed()
    {
        // Arrange
        var extension = ScriptedExtension.Healthy();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 200)
            .Select(_ => Task.Run(() => CallAsync(extension, Token), Token)))
            .WaitAsync(_guard, Token);

        // Assert
        results.Should().OnlyContain(result => result.IsSuccess);
        extension.Calls.Should().Be(200);
        _sut.GetUnhealthy().Should().BeEmpty();
    }

    /// <summary>Verifies that a caller who cancels gets the cancellation, and the extension is not blamed.</summary>
    [Fact]
    public async Task InvokeAsync_CallerCancels_ThrowsAndDoesNotCountAFailure()
    {
        // Arrange
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var extension = new ScriptedExtension(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return "late";
        });

        // Act
        var pending = CallAsync(extension, cts.Token);
        await cts.CancelAsync();
        var act = () => pending.WaitAsync(_guard, Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        _sut.GetUnhealthy().Should().BeEmpty();
        _log.Entries.Should().BeEmpty();
    }

    /// <summary>Verifies that a token that is already canceled stops the call before the extension runs.</summary>
    [Fact]
    public async Task InvokeAsync_TokenAlreadyCanceled_ThrowsWithoutCallingTheExtension()
    {
        // Arrange
        var extension = ScriptedExtension.Healthy();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var act = () => CallAsync(extension, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        extension.Calls.Should().Be(0);
    }

    /// <summary>Verifies that canceling the trial call gives the trial back, so the next caller can run it.</summary>
    [Fact]
    public async Task InvokeAsync_TrialCallCanceled_LetsTheNextCallerTryAgain()
    {
        // Arrange
        var open = ScriptedExtension.Failing();
        await OpenCircuitAsync(open);
        _clock.Advance(_options.CoolDown);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var hanging = new ScriptedExtension(async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return "late";
        });
        var canceledTrial = CallAsync(hanging, cts.Token);
        await cts.CancelAsync();
        await FluentActions.Awaiting(() => canceledTrial.WaitAsync(_guard, Token)).Should().ThrowAsync<OperationCanceledException>();
        var stateAfterCancel = _sut.GetUnhealthy().Single().State;

        // Act
        var next = await CallAsync(ScriptedExtension.Healthy(), Token);

        // Assert
        stateAfterCancel.Should().Be(CircuitState.HalfOpen);
        next.Value.Should().Be("ok");
        _sut.IsQuarantined(typeof(ScriptedExtension)).Should().BeFalse();
        _sut.GetUnhealthy().Should().BeEmpty();
    }

    /// <summary>Verifies that an extension that never failed is not quarantined, and that the type must be given.</summary>
    [Fact]
    public void IsQuarantined_UnknownType_IsFalseAndNullThrows()
    {
        // Act
        var unknown = _sut.IsQuarantined(typeof(ScriptedExtension));
        var act = () => _sut.IsQuarantined(null!);

        // Assert
        unknown.Should().BeFalse();
        act.Should().Throw<ArgumentNullException>();
    }

    /// <summary>Verifies that limits that cannot work are refused when the invoker is built.</summary>
    /// <param name="timeoutSeconds">The per-call timeout in seconds.</param>
    /// <param name="threshold">The failure threshold.</param>
    /// <param name="coolDownSeconds">The cool-down in seconds.</param>
    [Theory]
    [InlineData(0, 3, 60)]
    [InlineData(-1, 3, 60)]
    [InlineData(10, 0, 60)]
    [InlineData(10, 3, -1)]
    public void Constructor_InvalidOptions_Throws(int timeoutSeconds, int threshold, int coolDownSeconds)
    {
        // Arrange
        var options = new ExtensionInvokerOptions
        {
            CallTimeout = TimeSpan.FromSeconds(timeoutSeconds),
            FailureThreshold = threshold,
            CoolDown = TimeSpan.FromSeconds(coolDownSeconds),
        };

        // Act
        var act = () => new SafeExtensionInvoker(options, _clock, _log);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that every dependency and argument is required.</summary>
    [Fact]
    public async Task Constructor_AndInvokeAsyncNullArguments_Throw()
    {
        // Act
        var noOptions = () => new SafeExtensionInvoker(null!, _clock, _log);
        var noClock = () => new SafeExtensionInvoker(_options, null!, _log);
        var noLog = () => new SafeExtensionInvoker(_options, _clock, null!);
        var noExtension = () => _sut.InvokeAsync<ScriptedExtension, string>(null!, (e, t) => e.RunAsync(t), Token);
        var noOperation = () => _sut.InvokeAsync(ScriptedExtension.Healthy(), (Func<ScriptedExtension, CancellationToken, Task<string>>)null!, Token);

        // Assert
        noOptions.Should().Throw<ArgumentNullException>();
        noClock.Should().Throw<ArgumentNullException>();
        noLog.Should().Throw<ArgumentNullException>();
        await noExtension.Should().ThrowAsync<ArgumentNullException>();
        await noOperation.Should().ThrowAsync<ArgumentNullException>();
    }
}
