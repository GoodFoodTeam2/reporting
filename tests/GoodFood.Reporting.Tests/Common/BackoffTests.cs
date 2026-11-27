using GoodFood.Reporting.Api.Common;

namespace GoodFood.Reporting.Tests.Common;

public sealed class BackoffTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(5, 16)]
    [InlineData(6, 30)]
    [InlineData(1000, 30)]
    public void DoublesTheDelayUpToTheMaximum(int attempt, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), Backoff.Delay(attempt, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void RejectsAnAttemptBelowOne()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Backoff.Delay(0, TimeSpan.FromSeconds(30)));
    }
}
