using WinLevers.Core.EnvVars;
using Xunit;

namespace WinLevers.Core.Tests.EnvVars;

/// <summary>Windows path rules hold on any host, including the development Mac.</summary>
public class WindowsPathsTests
{
    [Theory]
    [InlineData(@"C:\Tools", true)]
    [InlineData("c:/tools", true)]
    [InlineData(@"\\server\share\bin", true)]
    [InlineData(@"C:Tools", false)]
    [InlineData(@"Tools\bin", false)]
    [InlineData(@"\Tools", false)]
    [InlineData("", false)]
    public void FullyQualifiedMeansADriveOrAShare(string path, bool expected) =>
        Assert.Equal(expected, WindowsPaths.IsFullyQualified(path));

    [Theory]
    [InlineData(@"d:\Tools\bin", @"D:\")]
    [InlineData("E:", "E:")]
    [InlineData(@"\\server\share\bin", @"\\server\share\")]
    [InlineData(@"\\server", null)]
    [InlineData(@"Tools\bin", null)]
    public void TheRootIsTheDriveOrTheShare(string path, string? expected) =>
        Assert.Equal(expected, WindowsPaths.Root(path));
}
