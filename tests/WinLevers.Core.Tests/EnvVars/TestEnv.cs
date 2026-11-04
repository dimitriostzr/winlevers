using Xunit;
using WinLevers.Core.EnvVars.Analysis;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Tests.EnvVars;

internal static class TestEnv
{
    public static readonly IReadOnlyDictionary<string, string> Session = new Dictionary<string, string>(EnvNames.Comparer)
    {
        ["SystemRoot"] = @"C:\Windows",
        ["SystemDrive"] = "C:",
        ["USERPROFILE"] = @"C:\Users\me",
        ["LOCALAPPDATA"] = @"C:\Users\me\AppData\Local",
        ["ProgramFiles"] = @"C:\Program Files",
    };

    public static EnvVariable Machine(string name, string value, EnvValueKind kind = EnvValueKind.ExpandString) =>
        new(EnvScope.Machine, name, value, kind);

    public static EnvVariable User(string name, string value, EnvValueKind kind = EnvValueKind.ExpandString) =>
        new(EnvScope.User, name, value, kind);

    public static EnvironmentState State(
        string? machinePath = null,
        string? userPath = null,
        EnvValueKind machineKind = EnvValueKind.ExpandString,
        EnvValueKind userKind = EnvValueKind.ExpandString,
        IEnumerable<EnvVariable>? machine = null,
        IEnumerable<EnvVariable>? user = null)
    {
        var machineVars = (machine ?? []).ToList();
        if (machinePath is not null)
        {
            machineVars.Add(Machine("Path", machinePath, machineKind));
        }

        var userVars = (user ?? []).ToList();
        if (userPath is not null)
        {
            userVars.Add(User("Path", userPath, userKind));
        }

        return new EnvironmentState { Machine = machineVars, User = userVars, Session = Session };
    }

    public static PathAnalysis Analyze(EnvironmentState state, FakeFileSystem? fs = null) =>
        new PathAnalyzer(fs ?? new FakeFileSystem()).Analyze(state);
}
