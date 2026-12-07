// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using Bogus;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk.Tests.Paging;

/// <summary>
/// Checks <see cref="PageRequest"/> and <see cref="PagedResult{T}"/> against the paging rules of
/// api-conventions.md.
/// </summary>
public sealed class PagingTests
{
    private static readonly Faker _faker = new();

    /// <summary>
    /// Verifies the defaults: first page, 20 items, and a maximum of 100.
    /// </summary>
    [Fact]
    public void Constructor_NoArguments_UsesPageOneAndTwentyItems()
    {
        // Act
        var request = new PageRequest();

        // Assert
        request.Page.Should().Be(1);
        request.PageSize.Should().Be(20);
        PageRequest.MaxPageSize.Should().Be(100);
        request.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Verifies which page and page-size values count as valid.
    /// </summary>
    /// <param name="page">The page number.</param>
    /// <param name="pageSize">The page size.</param>
    /// <param name="expected">Whether the request is valid.</param>
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(1, 100, true)]
    [InlineData(int.MaxValue, 100, true)]
    [InlineData(0, 20, false)]
    [InlineData(-1, 20, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 101, false)]
    public void IsValid_PageAndPageSize_FollowsTheApiLimits(int page, int pageSize, bool expected)
    {
        // Arrange
        var request = new PageRequest(page, pageSize);

        // Act
        var isValid = request.IsValid;

        // Assert
        isValid.Should().Be(expected);
    }

    /// <summary>
    /// Verifies that out-of-range values are corrected and valid ones are kept.
    /// </summary>
    /// <param name="page">The page number sent.</param>
    /// <param name="pageSize">The page size sent.</param>
    /// <param name="expectedPage">The corrected page number.</param>
    /// <param name="expectedPageSize">The corrected page size.</param>
    [Theory]
    [InlineData(3, 50, 3, 50)]
    [InlineData(0, 20, 1, 20)]
    [InlineData(-7, 20, 1, 20)]
    [InlineData(2, 0, 2, 20)]
    [InlineData(2, -5, 2, 20)]
    [InlineData(2, 500, 2, 100)]
    public void Normalize_AnyValues_ReturnsAValidRequest(int page, int pageSize, int expectedPage, int expectedPageSize)
    {
        // Arrange
        var request = new PageRequest(page, pageSize);

        // Act
        var normalized = request.Normalize();

        // Assert
        normalized.Should().Be(new PageRequest(expectedPage, expectedPageSize));
        normalized.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Verifies the offset, including a page number large enough to overflow an <see cref="int"/>.
    /// </summary>
    /// <param name="page">The page number.</param>
    /// <param name="pageSize">The page size.</param>
    /// <param name="expectedOffset">The number of items before the page.</param>
    [Theory]
    [InlineData(1, 20, 0L)]
    [InlineData(3, 20, 40L)]
    [InlineData(int.MaxValue, 100, 214748364600L)]
    public void Offset_ValidRequest_CountsTheItemsBeforeThePage(int page, int pageSize, long expectedOffset)
    {
        // Arrange
        var request = new PageRequest(page, pageSize);

        // Act
        var offset = request.Offset;

        // Assert
        offset.Should().Be(expectedOffset);
    }

    /// <summary>
    /// Verifies that the helper properties are not part of the JSON form.
    /// </summary>
    [Fact]
    public void Serialize_PageRequest_WritesOnlyPageAndPageSize()
    {
        // Arrange
        var request = new PageRequest(2, 50);

        // Act
        var json = JsonSerializer.Serialize(request, StratosJson.Options);

        // Assert
        json.Should().Be("{\"page\":2,\"pageSize\":50}");
    }

    /// <summary>
    /// Verifies the total page count, including the example from api-conventions.md (1542 items, 78 pages).
    /// </summary>
    /// <param name="totalItems">The size of the whole collection.</param>
    /// <param name="pageSize">The page size.</param>
    /// <param name="expectedTotalPages">The number of pages.</param>
    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(1542, 20, 78)]
    [InlineData(int.MaxValue, 1, int.MaxValue)]
    [InlineData(int.MaxValue, 100, 21474837)]
    public void Create_TotalItemsAndPageSize_CalculatesTotalPages(int totalItems, int pageSize, int expectedTotalPages)
    {
        // Arrange
        var request = new PageRequest(1, pageSize);

        // Act
        var result = PagedResult.Create(Array.Empty<string>(), request, totalItems);

        // Assert
        result.TotalPages.Should().Be(expectedTotalPages);
        result.TotalItems.Should().Be(totalItems);
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(pageSize);
    }

    /// <summary>
    /// Verifies that an out-of-range request is rejected instead of producing a wrong page count.
    /// </summary>
    [Fact]
    public void Create_InvalidRequest_ThrowsArgumentException()
    {
        // Arrange
        var request = new PageRequest(1, 0);

        // Act
        var act = () => PagedResult.Create(Array.Empty<string>(), request, 10);

        // Assert
        act.Should().Throw<ArgumentException>().WithParameterName("request");
    }

    /// <summary>
    /// Verifies that a negative total is rejected.
    /// </summary>
    [Fact]
    public void Create_NegativeTotalItems_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var act = () => PagedResult.Create(Array.Empty<string>(), new PageRequest(), -1);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Verifies that a page has the JSON shape documented in api-conventions.md and survives a round trip.
    /// </summary>
    [Fact]
    public void Serialize_PagedResult_RoundTripsWithTheDocumentedShape()
    {
        // Arrange
        string[] titles = [_faker.Random.AlphaNumeric(8), _faker.Random.AlphaNumeric(8)];
        var page = PagedResult.Create(titles, new PageRequest(), 1542);

        // Act
        var json = JsonSerializer.Serialize(page, StratosJson.Options);
        var back = JsonSerializer.Deserialize<PagedResult<string>>(json, StratosJson.Options);

        // Assert
        json.Should().Be(
            $"{{\"items\":[\"{titles[0]}\",\"{titles[1]}\"],\"page\":1,\"pageSize\":20,\"totalItems\":1542,\"totalPages\":78}}");
        back.Should().NotBeNull();
        back.Items.Should().Equal(titles);
        back.Should().BeEquivalentTo(page);
    }
}
