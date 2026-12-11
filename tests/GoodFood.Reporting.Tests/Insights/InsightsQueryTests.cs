using GoodFood.Reporting.Api.Insights;

namespace GoodFood.Reporting.Tests.Insights;

public sealed class InsightsQueryTests
{
    private static readonly DateOnly Today = new(2026, 11, 18);

    [Fact]
    public void ComparesWithThePreviousPeriodOfTheSameLength()
    {
        var query = InsightsQuery.Parse("2026-11-16", "2026-11-18", null, Today, out var error);

        Assert.Null(error);
        Assert.Equal(new DateOnly(2026, 11, 13), query!.PreviousFrom);
        Assert.Equal(new DateOnly(2026, 11, 15), query.PreviousTo);
        Assert.Equal(InsightsQuery.DefaultLimit, query.Limit);
    }

    [Fact]
    public void DefaultsToTheLastThirtyDays()
    {
        var query = InsightsQuery.Parse(null, null, "5", Today, out _);

        Assert.Equal(new DateOnly(2026, 10, 20), query!.From);
        Assert.Equal(Today, query.To);
        Assert.Equal(new DateOnly(2026, 9, 20), query.PreviousFrom);
        Assert.Equal(5, query.Limit);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("-1")]
    [InlineData("dix")]
    public void RejectsAnInvalidLimit(string limit)
    {
        Assert.Null(InsightsQuery.Parse(null, null, limit, Today, out var error));
        Assert.Equal("La limite (limit) doit être un entier entre 1 et 100", error);
    }

    [Fact]
    public void RejectsAnInvalidPeriod()
    {
        Assert.Null(InsightsQuery.Parse("2026-11-18", "2026-11-01", null, Today, out var error));
        Assert.Equal("La date de début (from) doit précéder la date de fin (to)", error);
    }
}
