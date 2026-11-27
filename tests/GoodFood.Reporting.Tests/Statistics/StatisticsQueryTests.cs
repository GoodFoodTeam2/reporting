using GoodFood.Reporting.Api.Statistics;

namespace GoodFood.Reporting.Tests.Statistics;

public sealed class StatisticsQueryTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);

    [Fact]
    public void DefaultsToTheLastThirtyDaysByDay()
    {
        var query = StatisticsQuery.Parse(null, null, null, Today, out var error);

        Assert.Null(error);
        Assert.Equal(new StatisticsQuery(new DateOnly(2026, 10, 28), Today, Granularity.Day), query);
    }

    [Fact]
    public void ReadsDatesAndGranularity()
    {
        var query = StatisticsQuery.Parse("2026-11-01", "2026-11-30", "WEEK", Today, out _);

        Assert.Equal(new StatisticsQuery(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), Granularity.Week), query);
    }

    [Fact]
    public void CountsThirtyDaysBackFromTheGivenEnd()
    {
        var query = StatisticsQuery.Parse(null, "2026-02-28", "month", Today, out _);

        Assert.Equal(new DateOnly(2026, 1, 30), query!.From);
    }

    [Theory]
    [InlineData("26/11/2026", null, "Date invalide pour from : « 26/11/2026 » (format attendu AAAA-MM-JJ)")]
    [InlineData(null, "2026-13-01", "Date invalide pour to : « 2026-13-01 » (format attendu AAAA-MM-JJ)")]
    [InlineData("2026-11-30", "2026-11-01", "La date de début (from) doit précéder la date de fin (to)")]
    [InlineData("2025-01-01", "2026-01-02", "La période ne peut pas dépasser 366 jours")]
    public void RejectsInvalidDates(string? from, string? to, string expectedError)
    {
        Assert.Null(StatisticsQuery.Parse(from, to, null, Today, out var error));
        Assert.Equal(expectedError, error);
    }

    [Fact]
    public void AcceptsExactly366Days()
    {
        Assert.NotNull(StatisticsQuery.Parse("2024-01-01", "2024-12-31", null, Today, out _));
    }

    [Fact]
    public void RejectsAnUnknownGranularity()
    {
        Assert.Null(StatisticsQuery.Parse(null, null, "year", Today, out var error));
        Assert.Equal("Le découpage (period) doit valoir day, week ou month", error);
    }
}
