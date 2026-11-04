using System.Globalization;
using WinLevers.Core.SystemInfo;
using Xunit;

namespace WinLevers.Core.Tests.SystemInfo;

/// <summary>The words the System page turns raw numbers into.</summary>
public class InfoFormatTests
{
    public InfoFormatTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(512, "512 bytes")]
    [InlineData(16L * 1024 * 1024 * 1024, "16 GB")]
    [InlineData(1.5 * 1024 * 1024, "1.5 MB")]
    [InlineData(476.9 * 1024 * 1024 * 1024, "477 GB")]
    public void BytesUseBinaryUnitsAndADecimalOnlyWhereItHelps(double bytes, string expected) =>
        Assert.Equal(expected, InfoFormat.Bytes(bytes));

    [Fact]
    public void DurationsNameTheTwoLargestUnits()
    {
        Assert.Equal("3 days, 1 hour", InfoFormat.Duration(new TimeSpan(3, 1, 20, 0)));
        Assert.Equal("2 hours, 5 minutes", InfoFormat.Duration(new TimeSpan(2, 5, 0)));
        Assert.Equal("1 minute", InfoFormat.Duration(TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void SpeedsAreInBitsPerSecond()
    {
        Assert.Equal("1 Gbps", InfoFormat.Speed(1_000_000_000));
        Assert.Equal("866.7 Mbps", InfoFormat.Speed(866_700_000));
        Assert.Equal("Unknown", InfoFormat.Speed(0));
    }

    [Fact]
    public void MacAddressesAreDashedHex() =>
        Assert.Equal("00-1A-7D-DA-71-13", InfoFormat.Mac([0x00, 0x1A, 0x7D, 0xDA, 0x71, 0x13]));

    [Fact]
    public void WmiDatesKeepTheirOffset()
    {
        var date = InfoFormat.WmiDate("20260803120000.000000+060");

        Assert.Equal(new DateTimeOffset(2026, 8, 3, 12, 0, 0, TimeSpan.FromHours(1)), date);
        Assert.Null(InfoFormat.WmiDate(""));
        Assert.Null(InfoFormat.WmiDate("not a date"));
    }
}
