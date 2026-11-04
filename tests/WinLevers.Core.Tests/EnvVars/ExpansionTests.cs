using Xunit;
using System.Collections;
using WinLevers.Core.EnvVars;

namespace WinLevers.Core.Tests.EnvVars;

public class ExpansionTests
{
    private static readonly Dictionary<string, string> s_vars = new(EnvNames.Comparer)
    {
        ["SystemRoot"] = @"C:\Windows",
        ["A"] = "%B%",
    };

    [Fact]
    public void Expands_known_variables_case_insensitively()
    {
        var result = EnvExpander.Expand(@"%systemroot%\System32", s_vars);

        Assert.Equal(@"C:\Windows\System32", result.Value);
        Assert.Empty(result.Unresolved);
    }

    [Fact]
    public void Leaves_unknown_references_as_is_and_reports_them()
    {
        var result = EnvExpander.Expand(@"%NOPE%\bin", s_vars);

        Assert.Equal(@"%NOPE%\bin", result.Value);
        Assert.Equal(["NOPE"], result.Unresolved);
    }

    [Fact]
    public void Does_not_expand_values_again()
    {
        Assert.Equal("%B%", EnvExpander.Expand("%A%", s_vars).Value);
    }

    [Fact]
    public void Does_not_report_percent_signs_that_are_not_references()
    {
        var result = EnvExpander.Expand(@"C:\100%\x%", s_vars);

        Assert.Equal(@"C:\100%\x%", result.Value);
        Assert.Empty(result.Unresolved);
    }

    /// <summary>Compares with the real ExpandEnvironmentStrings, using this process's environment.</summary>
    [Theory]
    [InlineData(@"%SystemRoot%\System32")]
    [InlineData(@"%NOPE_PD%\bin")]
    [InlineData("%NOPE_PD%SystemRoot%")]
    [InlineData("%%")]
    [InlineData("100%")]
    [InlineData("%SystemRoot%%SystemDrive%")]
    [InlineData("a%NOPE_PD%%SystemDrive%b")]
    [InlineData("%")]
    public void Matches_Windows(string input)
    {
        var process = new Dictionary<string, string>(EnvNames.Comparer);
        foreach (DictionaryEntry e in Environment.GetEnvironmentVariables())
        {
            process[(string)e.Key] = (string?)e.Value ?? "";
        }

        Assert.Equal(Environment.ExpandEnvironmentVariables(input), EnvExpander.Expand(input, process).Value);
    }

    [Fact]
    public void User_path_is_appended_to_machine_path()
    {
        var env = ExpandedEnvironment.Build(TestEnv.State(machinePath: @"%SystemRoot%\system32;", userPath: @"C:\Tools"));

        Assert.Equal(@"C:\Windows\system32;C:\Tools", env.EffectivePath);
        Assert.Equal(@"C:\Windows\system32;", env.MachinePath);
    }

    [Fact]
    public void User_variables_override_machine_variables()
    {
        var env = ExpandedEnvironment.Build(TestEnv.State(
            machine: [TestEnv.Machine("TEMP", @"C:\Temp")],
            user: [TestEnv.User("TEMP", @"%USERPROFILE%\Temp")]));

        Assert.Equal(@"C:\Users\me\Temp", env.Variables["temp"]);
    }

    [Fact]
    public void Machine_values_cannot_see_user_variables()
    {
        var env = ExpandedEnvironment.Build(TestEnv.State(
            machine: [TestEnv.Machine("TOOLS_BIN", @"%MYTOOLS%\bin")],
            user: [TestEnv.User("MYTOOLS", @"D:\tools")]));

        Assert.Equal(@"%MYTOOLS%\bin", env.Variables["TOOLS_BIN"]);
    }

    [Fact]
    public void RegSz_values_are_not_expanded()
    {
        var env = ExpandedEnvironment.Build(TestEnv.State(
            machine: [TestEnv.Machine("X", @"%SystemRoot%\x", EnvValueKind.String)]));

        Assert.Equal(@"%SystemRoot%\x", env.Variables["X"]);
    }
}
