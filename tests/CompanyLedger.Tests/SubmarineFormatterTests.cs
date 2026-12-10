using CompanyLedger.Core;

namespace CompanyLedger.Tests;

public sealed class SubmarineFormatterTests
{
    [Theory]
    [InlineData(1, "W")]
    [InlineData(2, "U")]
    [InlineData(3, "S")]
    [InlineData(4, "C")]
    [InlineData(5, "Y")]
    [InlineData(6, "W+")]
    [InlineData(7, "U+")]
    [InlineData(8, "S+")]
    [InlineData(9, "C+")]
    [InlineData(10, "Y+")]
    [InlineData(0, "?")]
    [InlineData(99, "?")]
    public void FormatPartClass_MapsKnownAndUnknownIds(ushort classId, string expected)
    {
        Assert.Equal(expected, SubmarineFormatter.FormatPartClass(classId));
    }

    [Fact]
    public void FormatBuildCode_FormatsAllEmptyAsDashAndOrdersHullSternBowBridge()
    {
        Assert.Equal("-", SubmarineFormatter.FormatBuildCode(0, 0, 0, 0));
        Assert.Equal("W+S+C+C+", SubmarineFormatter.FormatBuildCode(6, 8, 9, 9));
        Assert.Equal("SSUC", SubmarineFormatter.FormatBuildCode(3, 3, 2, 4));
    }

    [Fact]
    public void FormatRoute_JoinsSectorCodesAndHandlesEmpty()
    {
        Assert.Equal("-", SubmarineFormatter.FormatRoute([null, "", "  "]));
        Assert.Equal("JORZ", SubmarineFormatter.FormatRoute(["J", "O", "R", "Z", ""]));
    }

    [Fact]
    public void FormatReturnStatus_HandlesIdleReadyMinutesHoursAndDays()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);

        Assert.Equal((false, "Idle"), SubmarineFormatter.FormatReturnStatus(0, now));
        Assert.Equal((true, "Ready!"), SubmarineFormatter.FormatReturnStatus(1_699_999_999, now));
        Assert.Equal((true, "Ready!"), SubmarineFormatter.FormatReturnStatus(1_700_000_000, now));

        var in20Min = (uint)(now.ToUnixTimeSeconds() + 20 * 60);
        Assert.Equal((false, "20m"), SubmarineFormatter.FormatReturnStatus(in20Min, now));

        var in3Hours = (uint)(now.ToUnixTimeSeconds() + 3 * 3600 + 15 * 60);
        Assert.Equal((false, "3h 15m"), SubmarineFormatter.FormatReturnStatus(in3Hours, now));

        var in1Day = (uint)(now.ToUnixTimeSeconds() + 26 * 3600);
        Assert.Equal((false, "1d 02h"), SubmarineFormatter.FormatReturnStatus(in1Day, now));
    }
}
