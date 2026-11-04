using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Updates;

/// <summary>How far apart two versions are, with versions as winget prints them.</summary>
public class VersionGapTests
{
    [Theory]
    [InlineData("1.16.5", "2.5.5", VersionGap.Major)]
    [InlineData("18.17.1", "20.0.0", VersionGap.Major)]
    [InlineData("14.32.31332.0", "14.51.36247.0", VersionGap.Minor)]
    [InlineData("2.7032.0.0", "2.42304.2", VersionGap.Minor)]
    [InlineData("3.11", "3.14.7", VersionGap.Minor)]
    [InlineData("16.11.61", "16.11.62", VersionGap.Patch)]
    [InlineData("3.0.23", "3.0.24", VersionGap.Patch)]
    [InlineData("8.8.8", "8.9.8.1", VersionGap.Minor)]
    [InlineData("< 4.0", "4.2", VersionGap.Minor)]
    [InlineData("v1.2.3", "1.2.4", VersionGap.Patch)]
    [InlineData("1.24.12741.0", "1.25.2733.0", VersionGap.Minor)]
    [InlineData("156.0.4314.50", "156.0.4314.58", VersionGap.Patch)]
    [InlineData("1.2.3-beta", "1.2.3", VersionGap.Patch)]
    public void VersionsAreComparedPartByPart(string installed, string available, VersionGap gap)
    {
        Assert.Equal(gap, VersionGaps.Of(installed, available));
    }

    [Theory]
    [InlineData(null, "KB5031234")]
    [InlineData("Unknown", "2.0")]
    [InlineData("1.0", "")]
    [InlineData("", "")]
    public void WhatIsNotAVersionHasNoGap(string? installed, string available)
    {
        Assert.Equal(VersionGap.Unknown, VersionGaps.Of(installed, available));
    }
}
