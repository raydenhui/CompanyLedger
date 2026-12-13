using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class GilParserTests
{
    [Theory]
    [InlineData("500000", 500_000)]
    [InlineData("1,250,000 Gil", 1_250_000)]
    [InlineData("450k", 450_000)]
    [InlineData("1.5m", 1_500_000)]
    [InlineData("2b", 2_000_000_000)]
    [InlineData(" 750 K ", 750_000)]
    public void TryParse_ValidShorthandAndCommas_ReturnsExpectedGil(string input, long expected)
    {
        var ok = GilParser.TryParse(input, out var gil);
        Assert.True(ok);
        Assert.Equal(expected, gil);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-500k")]
    [InlineData("abc")]
    [InlineData("12.5")]
    [InlineData("999999b")]
    public void TryParse_InvalidOrNonPositive_ReturnsFalse(string? input)
    {
        var ok = GilParser.TryParse(input, out _);
        Assert.False(ok);
    }

    [Fact]
    public void TryParse_AllowZero_AcceptsZeroOnlyWhenEnabled()
    {
        Assert.True(GilParser.TryParse("0", out var gil, allowZero: true));
        Assert.Equal(0, gil);
    }
}
