// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.People;
using Stratos.Core.People.Queries;
using Stratos.Core.Results;

namespace Stratos.Core.Tests.People;

/// <summary>Tests for <see cref="PersonDetailHandler"/>: the person page's visibility and the six-month fetch rule (VID-08.2c).</summary>
public sealed class PersonDetailHandlerTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid _profile = Guid.CreateVersion7();
    private static readonly Guid _person = Guid.CreateVersion7();

    /// <summary>Verifies that a person with no credit the profile may see is not found, and that no source is asked.</summary>
    [Fact]
    public async Task GetAsync_NoVisibleCredit_IsNotFound()
    {
        // Arrange
        var (store, source) = Setup(visibleCredit: false, record: Stored(fetchedAt: null));
        var handler = new PersonDetailHandler(store, [source], new FixedTimeProvider(_now));

        // Act
        var result = await handler.GetAsync(_profile, _person, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeFalse();
        result.Error.Code.Should().Be(PersonErrors.NotFound(_person).Code);
        await source.DidNotReceiveWithAnyArgs().FetchAsync(default!, TestContext.Current.CancellationToken);
    }

    /// <summary>Verifies that a record fetched less than six months ago is returned without a call to the source.</summary>
    [Fact]
    public async Task GetAsync_RecordFetchedRecently_DoesNotCallTheSource()
    {
        // Arrange
        var (store, source) = Setup(visibleCredit: true, record: Stored(fetchedAt: _now.AddMonths(-3)));
        var handler = new PersonDetailHandler(store, [source], new FixedTimeProvider(_now));

        // Act
        var result = await handler.GetAsync(_profile, _person, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await source.DidNotReceiveWithAnyArgs().FetchAsync(default!, TestContext.Current.CancellationToken);
    }

    /// <summary>Verifies that a person never fetched is fetched once, stored with the fetch time, and not fetched again on the next call.</summary>
    [Fact]
    public async Task GetAsync_NeverFetched_FetchesOnceAndStores()
    {
        // Arrange
        var stale = Stored(fetchedAt: null);
        var fresh = stale with { Biography = "Fetched.", FetchedAt = _now };
        var (store, source) = Setup(visibleCredit: true, record: stale);
        source.FetchAsync(Arg.Any<PersonRecord>(), Arg.Any<CancellationToken>()).Returns(Result.Success(fresh with { FetchedAt = null }));
        var handler = new PersonDetailHandler(store, [source], new FixedTimeProvider(_now));

        // Act
        var first = await handler.GetAsync(_profile, _person, TestContext.Current.CancellationToken);
        store.GetAsync(_person, Arg.Any<CancellationToken>()).Returns(fresh);
        var second = await handler.GetAsync(_profile, _person, TestContext.Current.CancellationToken);

        // Assert
        first.Value.Biography.Should().Be("Fetched.");
        first.Value.FetchedAt.Should().Be(_now);
        await source.Received(1).FetchAsync(Arg.Any<PersonRecord>(), Arg.Any<CancellationToken>());
        await store.Received(1).SaveRecordAsync(Arg.Is<PersonRecord>(record => record.FetchedAt == _now), Arg.Any<CancellationToken>());
        second.IsSuccess.Should().BeTrue();
    }

    private static PersonRecord Stored(DateTimeOffset? fetchedAt) => new(
        _person, "Some Person", null, null, null, null, null, new Dictionary<string, string> { ["tmdb"] = "77" }, [], fetchedAt);

    private static (IPersonStore Store, IPersonRecordSource Source) Setup(bool visibleCredit, PersonRecord record)
    {
        var store = Substitute.For<IPersonStore>();
        store.HasVisibleCreditAsync(_person, _profile, Arg.Any<CancellationToken>()).Returns(visibleCredit);
        store.GetAsync(_person, Arg.Any<CancellationToken>()).Returns(record);
        var source = Substitute.For<IPersonRecordSource>();
        return (store, source);
    }
}
