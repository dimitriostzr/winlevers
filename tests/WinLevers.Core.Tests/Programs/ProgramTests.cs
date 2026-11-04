using WinLevers.Core.Inventory;
using WinLevers.Core.Programs;
using WinLevers.Core.Registry;
using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Programs;

/// <summary>Which programs are listed, how each is removed, and what the administrator helper accepts.</summary>
public class ProgramTests
{
    private const string Msi = "{ACBA503E-64A9-4A8A-A6CC-63656F395618}";

    private readonly InMemoryRegistry _registry = new();

    [Fact]
    public void ListsWhatSettingsListsAndNothingElse()
    {
        Add(RegistryHive.LocalMachine, UninstallScan.MachineRoot, "VLC", ("DisplayName", "VLC media player"), ("UninstallString", @"C:\Program Files\VideoLAN\VLC\uninstall.exe"),
            ("DisplayVersion", "3.0.23"), ("InstallDate", "20260803"), ("EstimatedSize", 2048), ("Publisher", "VideoLAN"));
        Add(RegistryHive.LocalMachine, UninstallScan.MachineRoot32, Msi, ("DisplayName", "ODBC Driver"), ("WindowsInstaller", 1));
        Add(RegistryHive.CurrentUser, UninstallScan.UserRoot, "Code", ("DisplayName", "VS Code"), ("UninstallString", @"""C:\Users\me\Code\unins000.exe"""));
        Add(RegistryHive.LocalMachine, UninstallScan.MachineRoot, "Hidden", ("DisplayName", "Runtime part"), ("UninstallString", "x.exe"), ("SystemComponent", 1));
        Add(RegistryHive.LocalMachine, UninstallScan.MachineRoot, "KB1", ("DisplayName", "Hotfix"), ("UninstallString", "x.exe"), ("ParentKeyName", "Office"));
        Add(RegistryHive.LocalMachine, UninstallScan.MachineRoot, "Orphan", ("DisplayName", "No way out"));
        Add(RegistryHive.LocalMachine, UninstallScan.MachineRoot, "Nameless", ("UninstallString", "x.exe"));

        var programs = ProgramScan.Read(_registry).ToDictionary(p => p.Name);

        Assert.Equal(["ODBC Driver", "VLC media player", "VS Code"], programs.Keys.Order());

        var vlc = programs["VLC media player"];
        Assert.Equal("desktop:HKLM64:VLC", vlc.Key);
        Assert.Equal(new DateOnly(2026, 8, 3), vlc.InstalledOn);
        Assert.Equal(2048L * 1024, vlc.SizeBytes);
        Assert.True(vlc.NeedsAdministrator);

        Assert.Equal(Msi, programs["ODBC Driver"].MsiProductCode);
        Assert.Equal("desktop:HKLM32:" + Msi, programs["ODBC Driver"].Key);
        Assert.False(programs["VS Code"].NeedsAdministrator);
    }

    [Fact]
    public void WindowsInstallerProgramsGoQuietlyByProductCode()
    {
        var program = Desktop() with { MsiProductCode = Msi, UninstallCommand = $"MsiExec.exe /I{Msi}" };

        Assert.Equal(new UninstallPlan("msiexec.exe", $"/x {Msi} /qn /norestart", true), UninstallPlan.For(program));

        // An MsiExec command without the WindowsInstaller flag still names its product.
        Assert.Equal(new UninstallPlan("msiexec.exe", $"/x {Msi} /qn /norestart", true),
            UninstallPlan.For(Desktop() with { UninstallCommand = $"MsiExec.exe /X{Msi}" }));
    }

    [Fact]
    public void AQuietCommandWinsOverTheInteractiveOne()
    {
        var program = Desktop() with { UninstallCommand = @"""C:\App\setup.exe"" /uninstall", QuietUninstallCommand = @"""C:\App\setup.exe"" /uninstall /quiet" };

        Assert.Equal(new UninstallPlan(@"C:\App\setup.exe", "/uninstall /quiet", true), UninstallPlan.For(program));
    }

    [Fact]
    public void InnoSetupUninstallersAreAskedToBeSilent()
    {
        var plan = UninstallPlan.For(Desktop() with { UninstallCommand = @"""C:\Program Files\WinSCP\unins000.exe""" });

        Assert.Equal(new UninstallPlan(@"C:\Program Files\WinSCP\unins000.exe", "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART", true), plan);
    }

    [Fact]
    public void OtherUninstallersOpenTheirOwnWindow()
    {
        var plan = UninstallPlan.For(Desktop() with { UninstallCommand = @"C:\Program Files\Mozilla Firefox\uninstall\helper.exe" });

        Assert.Equal(new UninstallPlan(@"C:\Program Files\Mozilla Firefox\uninstall\helper.exe", string.Empty, false), plan);
    }

    [Theory]
    [InlineData(@"""C:\A B\u.exe"" /x", @"C:\A B\u.exe", "/x")]
    [InlineData(@"C:\Program Files\A\uninstall.exe /S", @"C:\Program Files\A\uninstall.exe", "/S")]
    [InlineData(@"C:\A\u.exe", @"C:\A\u.exe", "")]
    [InlineData("rundll32 shell32.dll,Control_RunDLL", "rundll32", "shell32.dll,Control_RunDLL")]
    public void CommandsSplitIntoProgramAndArguments(string command, string file, string arguments) =>
        Assert.Equal((file, arguments), UninstallPlan.Split(command));

    [Theory]
    [InlineData(0, true, false, false)]
    [InlineData(1605, true, false, false)]
    [InlineData(3010, true, true, false)]
    [InlineData(1602, false, false, true)]
    [InlineData(1603, false, false, false)]
    public void WindowsInstallerExitCodes(int code, bool removed, bool restart, bool cancelled) =>
        Assert.Equal((removed, restart, cancelled), UninstallPlan.MsiResult(code));

    [Fact]
    public void WhatCannotBeRemovedSaysSo()
    {
        Assert.False((Desktop() with { NoRemove = true }).CanRemove);
        Assert.False(new InstalledProgram("store:x", "Shell", ProgramSource.Store) { PackageFullName = "x", IsWindowsPart = true }.CanRemove);
        Assert.True(new InstalledProgram("store:x", "Calculator", ProgramSource.Store) { PackageFullName = "x" }.CanRemove);
        Assert.False(new InstalledProgram("desktop:HKLM64:x", "Bare", ProgramSource.Desktop).CanRemove);
    }

    [Theory]
    [InlineData("desktop:HKLM64:VLC", null)]
    [InlineData("desktop:HKLM32:{ACBA503E-64A9-4A8A-A6CC-63656F395618}", null)]
    [InlineData("desktop:HKCU:Code", "not a program installed for every user")]
    [InlineData("store:Microsoft.WindowsCalculator_1.0_x64__8wekyb3d8bbwe", "not a program installed for every user")]
    [InlineData(@"desktop:HKLM64:..\..\Run", "not a program installed for every user")]
    public void TheAdministratorHelperTakesOnlyMachineWidePrograms(string id, string? refusal)
    {
        var reason = UpdateRun.Refusal(new UpdateJob(UpdateJobKind.Uninstall, id, null, "x"));

        if (refusal is null)
        {
            Assert.Null(reason);
        }
        else
        {
            Assert.Contains(refusal, reason);
        }
    }

    private static InstalledProgram Desktop() => new("desktop:HKLM64:x", "X", ProgramSource.Desktop) { ForAllUsers = true };

    private void Add(RegistryHive hive, string root, string key, params (string Name, object Value)[] values)
    {
        foreach (var (name, value) in values)
        {
            _registry.SetValue(hive, $@"{root}\{key}", name, value is int number ? RegistryValue.DWord(number) : RegistryValue.String((string)value));
        }
    }
}

/// <summary>Which apps are flagged before removal, and why.</summary>
public class ProgramCautionTests
{
    [Theory]
    [InlineData("Microsoft Edge WebView2 Runtime", null, CautionLevel.Essential)]
    [InlineData("Parallels Tools", null, CautionLevel.Essential)]
    [InlineData("App Installer", "Microsoft.DesktopAppInstaller_1.29.380.0_arm64__8wekyb3d8bbwe", CautionLevel.Essential)]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.42.34433", null, CautionLevel.Caution)]
    [InlineData("Microsoft Windows Desktop Runtime - 9.0.13 (x64)", null, CautionLevel.Caution)]
    [InlineData("VLC media player", null, CautionLevel.None)]
    [InlineData("Notepad++ (ARM 64-bit)", null, CautionLevel.None)]
    public void RuntimesDriversAndWindowsToolsAreFlagged(string name, string? package, CautionLevel level)
    {
        var program = new InstalledProgram("k", name, package is null ? ProgramSource.Desktop : ProgramSource.Store) { PackageFullName = package };

        var (found, reason) = ProgramCaution.Assess(program);

        Assert.Equal(level, found);
        Assert.Equal(level == CautionLevel.None, reason.Length == 0);
    }
}
