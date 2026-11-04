using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Updates;

/// <summary>Reading winget's upgrade table, and what its exit codes mean.</summary>
public class WingetTests
{
    // Lines from a real `winget upgrade` on Windows 11, output redirected.
    private const string Real =
        "Name                                                            Id                                     Version        Available      Source\r\n" +
        "--------------------------------------------------------------------------------------------------------------------------------------------\r\n" +
        "Antigravity (User)                                              Google.AntigravityIDE                  1.16.5         2.5.5          winget\r\n" +
        "Microsoft Visual C++ 2022 Redistributable (Arm64) - 14.32.31332 Microsoft.VCRedist.2015+.arm64         14.32.31332.0  14.51.36247.0  winget\r\n" +
        "Notepad++ (64-bit x64)                                          Notepad++.Notepad++                    8.8.8          8.9.8.1        winget\r\n" +
        "PowerToys (Preview) ARM64                                       XP89DCGQ3K6VLD                         0.84.0         0.102.3001.0   msstore\r\n" +
        "Visual Studio Community 2026                                    Microsoft.VisualStudio.Community       18.11.2        18.11.3        winget\r\n" +
        "5 upgrades available.\r\n";

    [Fact]
    public void EveryRowOfARealTableIsRead()
    {
        var scan = Winget.ParseUpgrades(Real);

        Assert.Equal(5, scan.Updates.Count);
        Assert.Null(scan.Problem);

        var vc = scan.Updates[1];
        Assert.Equal("Microsoft Visual C++ 2022 Redistributable (Arm64) - 14.32.31332", vc.Name);
        Assert.Equal("Microsoft.VCRedist.2015+.arm64", vc.Id);
        Assert.Equal("14.32.31332.0", vc.InstalledVersion);
        Assert.Equal("14.51.36247.0", vc.AvailableVersion);
        Assert.Equal(UpdateKind.App, vc.Kind);
    }

    [Fact]
    public void AnMsstoreRowIsAStoreApp()
    {
        var powerToys = Winget.ParseUpgrades(Real).Updates.Single(u => u.Id == "XP89DCGQ3K6VLD");

        Assert.Equal(UpdateKind.Store, powerToys.Kind);
        Assert.Equal("msstore", powerToys.Source);
        Assert.Equal(UpdateJobKind.Winget, powerToys.ToJob().Kind);
        Assert.Equal("msstore", powerToys.ToJob().Source);
    }

    [Fact]
    public void SpinnerFramesBeforeTheTableAreIgnored()
    {
        var scan = Winget.ParseUpgrades("\r   - \r   \\ \r   | \r" + Real);

        Assert.Equal(5, scan.Updates.Count);
        Assert.Equal("Antigravity (User)", scan.Updates[0].Name);
    }

    [Fact]
    public void TheTableOfPackagesThatNeedExplicitTargetingIsReadToo()
    {
        var output = Real +
            "The following packages have an upgrade available, but require explicit targeting for upgrade:\r\n" +
            "Name     Id            Version Available Source\r\n" +
            "-----------------------------------------------\r\n" +
            "Discord  Discord.Disc  1.0.1   1.0.9     winget\r\n";

        var scan = Winget.ParseUpgrades(output);

        Assert.Equal(6, scan.Updates.Count);
        Assert.Equal("Discord.Disc", scan.Updates[^1].Id);
    }

    [Fact]
    public void ARowThatDoesNotLineUpIsReadFromTheRight()
    {
        // Wide characters are padded by display width, so this row's columns
        // sit one character to the left of the header's.
        var output =
            "Name                Id               Version  Available Source\n" +
            "--------------------------------------------------------------\n" +
            "Plain App           Vendor.Plain     1.0      1.1       winget\n" +
            "Another App         Vendor.Another   2.0      2.1       winget\n" +
            "微信 Chat         Tencent.WeChat   3.0      3.1       winget\n" +
            "Ranged App          Vendor.Ranged    < 4.0    4.2       winget\n";

        var scan = Winget.ParseUpgrades(output);

        var wechat = scan.Updates.Single(u => u.Id == "Tencent.WeChat");
        Assert.Equal("微信 Chat", wechat.Name);
        Assert.Equal("3.0", wechat.InstalledVersion);
        Assert.Equal("< 4.0", scan.Updates.Single(u => u.Id == "Vendor.Ranged").InstalledVersion);
    }

    [Fact]
    public void AppsWingetCannotVersionAreMentioned()
    {
        var scan = Winget.ParseUpgrades(Real + "3 package(s) have version numbers that cannot be determined. Use --include-unknown to see all results.\r\n");

        Assert.Equal(5, scan.Updates.Count);
        Assert.StartsWith("3 more installed apps", scan.Note);
    }

    [Fact]
    public void NothingToUpgradeIsAnEmptyList()
    {
        var scan = Winget.ParseUpgrades("No installed package found matching input criteria.\r\n");

        Assert.Empty(scan.Updates);
        Assert.Null(scan.Note);
    }

    [Fact]
    public void AnUpgradeNamesOnePackageExactlyAndNeverWaitsForAnswers()
    {
        var arguments = Winget.UpgradeArguments(new UpdateJob(UpdateJobKind.Winget, "Notepad++.Notepad++", "winget", "Notepad++"));

        Assert.Equal(["upgrade", "--id", "Notepad++.Notepad++", "--exact", "--source", "winget"], arguments.Take(6));
        Assert.Contains("--silent", arguments);
        Assert.Contains("--disable-interactivity", arguments);
        Assert.DoesNotContain("--all", arguments);
    }

    [Theory]
    [InlineData("Downloading https://github.com/notepad-plus-plus/npp.8.9.8.1.Installer.arm64.exe", "Downloading…")]
    [InlineData("Successfully verified installer hash", "Download checked")]
    [InlineData("Starting package install...", "Installing…")]
    [InlineData("Successfully installed", "Installed, finishing…")]
    [InlineData("Found Notepad++ [Notepad++.Notepad++] Version 8.9.8.1", null)]
    [InlineData("This application is licensed to you by its owner.", null)]
    public void WingetsStepLinesBecomePhases(string line, string? phase)
    {
        Assert.Equal(phase, Winget.PhaseOf(line));
    }

    [Theory]
    [InlineData(0, UpdateStatus.Updated)]
    [InlineData(unchecked((int)0x8A150109), UpdateStatus.RestartNeeded)]
    [InlineData(unchecked((int)0x8A15002B), UpdateStatus.Skipped)]
    [InlineData(unchecked((int)0x8A150068), UpdateStatus.Skipped)]
    [InlineData(unchecked((int)0x8A150101), UpdateStatus.Failed)]
    [InlineData(unchecked((int)0x8A150107), UpdateStatus.Failed)]
    public void ExitCodesBecomeOutcomes(int exitCode, UpdateStatus status)
    {
        Assert.Equal(status, Winget.Describe("x", exitCode).Status);
    }

    [Fact]
    public void ARunningAppIsExplainedAndAnUnknownCodeIsShownInHex()
    {
        Assert.Contains("Close it", Winget.Describe("x", unchecked((int)0x8A150101)).Message);
        Assert.Equal("winget failed (0x80070005): Access is denied.", Winget.Describe("x", unchecked((int)0x80070005), "Access is denied.").Message);
    }
}
