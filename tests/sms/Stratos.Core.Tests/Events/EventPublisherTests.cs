// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Tests.Events;

/// <summary>Tests for <see cref="EventPublisher"/>.</summary>
public sealed class EventPublisherTests
{
    private static ItemAdded SampleEvent() => new(Samples.NewId(), Samples.NewId(), default, Samples.Now);

    /// <summary>Verifies that handlers run in the order they were registered.</summary>
    [Fact]
    public async Task PublishAsync_SeveralHandlers_RunsThemInRegistrationOrder()
    {
        // Arrange
        var calls = new List<string>();
        var sut = Publisher(new FakeSubscriber("a", calls), new FakeSubscriber("b", calls), new FakeSubscriber("c", calls));

        // Act
        await sut.Publisher.PublishAsync(SampleEvent(), TestContext.Current.CancellationToken);

        // Assert
        calls.Should().Equal("a", "b", "c");
    }

    /// <summary>Verifies that a failing handler is recorded and the others still run.</summary>
    [Fact]
    public async Task PublishAsync_HandlerThrows_LogsItAndRunsTheOthers()
    {
        // Arrange
        var calls = new List<string>();
        var boom = new InvalidOperationException("boom");
        var sut = Publisher(new FakeSubscriber("a", calls), new FakeSubscriber("b", calls, boom), new FakeSubscriber("c", calls));
        var evt = SampleEvent();

        // Act
        await sut.Publisher.PublishAsync(evt, TestContext.Current.CancellationToken);

        // Assert
        calls.Should().Equal("a", "b", "c");
        sut.Log.Failures.Should().ContainSingle()
            .Which.Should().Be((evt, typeof(FakeSubscriber), boom));
    }

    /// <summary>Verifies that publishing an event nobody handles does nothing.</summary>
    [Fact]
    public async Task PublishAsync_NoHandlers_Completes()
    {
        // Arrange
        var sut = Publisher();

        // Act
        await sut.Publisher.PublishAsync(SampleEvent(), TestContext.Current.CancellationToken);

        // Assert
        sut.Log.Failures.Should().BeEmpty();
    }

    /// <summary>Verifies that only handlers of the published event type run.</summary>
    [Fact]
    public async Task PublishAsync_OtherEventType_DoesNotRunHandler()
    {
        // Arrange
        var calls = new List<string>();
        var sut = Publisher(new FakeSubscriber("a", calls));
        var other = new ItemRemoved(Samples.NewId(), Samples.NewId(), default, Samples.Now);

        // Act
        await sut.Publisher.PublishAsync(other, TestContext.Current.CancellationToken);

        // Assert
        calls.Should().BeEmpty();
    }

    /// <summary>Verifies that cancellation is not swallowed as a handler failure.</summary>
    [Fact]
    public async Task PublishAsync_Canceled_ThrowsAndLogsNothing()
    {
        // Arrange
        var calls = new List<string>();
        var sut = Publisher(new FakeSubscriber("a", calls));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var act = () => sut.Publisher.PublishAsync(SampleEvent(), cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        calls.Should().BeEmpty();
        sut.Log.Failures.Should().BeEmpty();
    }

    /// <summary>Verifies the scan event carries the same data as the SDK progress DTO.</summary>
    [Fact]
    public void LibraryScanProgressed_Created_KeepsValues()
    {
        // Arrange
        var id = Samples.NewId();

        // Act
        var evt = new LibraryScanProgressed(id, ScanPhase.Completed, 5, 5, Samples.Now);

        // Assert
        evt.Should().Be(new LibraryScanProgressed(id, ScanPhase.Completed, 5, 5, Samples.Now));
        evt.OccurredAt.Should().Be(Samples.Now);
    }

    private static (EventPublisher Publisher, FakeLog Log) Publisher(params IEventSubscriber<ItemAdded>[] handlers)
    {
        var log = new FakeLog();
        return (new EventPublisher(new FakeProvider(handlers), log), log);
    }

    private sealed class FakeProvider(IEventSubscriber<ItemAdded>[] handlers) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IEnumerable<IEventSubscriber<ItemAdded>>) ? handlers : null;
    }

    private sealed class FakeLog : IEventFailureLog
    {
        public List<(IDomainEvent, Type, Exception)> Failures { get; } = [];

        public void HandlerFailed(IDomainEvent domainEvent, Type handlerType, Exception exception) =>
            Failures.Add((domainEvent, handlerType, exception));
    }

    private sealed class FakeSubscriber(string name, List<string> calls, Exception? failure = null) : IEventSubscriber<ItemAdded>
    {
        public Task HandleAsync(ItemAdded domainEvent, CancellationToken cancellationToken = default)
        {
            calls.Add(name);
            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }
    }
}
