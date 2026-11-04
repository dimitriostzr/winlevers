using WinLevers.Core.Updates;
using Xunit;

namespace WinLevers.Core.Tests.Updates;

/// <summary>Which processes an update started, and which of them are closed afterwards.</summary>
public class LaunchedProcessesTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Start.AddSeconds(20);

    private const int Winget = 100;

    [Fact]
    public void WhatTheInstallerStartsBelongsToTheUpdateEvenAfterTheInstallerIsGone()
    {
        var tree = Root();

        // The installer is seen while it runs.
        LaunchedProcesses.Grow(tree, [P(200, Winget, "npp.Installer.exe", Later)], Start);

        // It starts the app and exits; the app's parent id still names it.
        LaunchedProcesses.Grow(tree, [P(300, 200, "notepad++.exe", Later.AddSeconds(5))], Start);

        Assert.True(tree.ContainsKey(300));
    }

    [Fact]
    public void AnOldProcessWhoseParentIdWasReusedIsNotTheUpdates()
    {
        var tree = Root();

        LaunchedProcesses.Grow(tree, [P(400, Winget, "explorer.exe", Start.AddHours(-3))], Start);

        Assert.False(tree.ContainsKey(400));
    }

    [Fact]
    public void ChainsStartedBetweenTwoLooksAreFollowed()
    {
        var tree = Root();

        LaunchedProcesses.Grow(tree, [P(310, 300, "helper.exe", Later), P(300, 200, "app.exe", Later), P(200, Winget, "setup.exe", Later)], Start);

        Assert.Equal(4, tree.Count);
    }

    [Fact]
    public void OnlyNewSurvivorsAreClosedNotWingetPlumbingOrAppsOpenBefore()
    {
        var tree = Root();
        var app = P(300, 200, "notepad++.exe", Later);
        var restarted = P(301, 200, "Spotify.exe", Later);
        var console = P(302, Winget, "conhost.exe", Later);
        LaunchedProcesses.Grow(tree, [P(200, Winget, "setup.exe", Later), app, restarted, console], Start);

        var close = LaunchedProcesses.ToClose(tree, Winget, [app, restarted, console, P(Winget, 1, "winget.exe", Start)],
            new HashSet<string>(["spotify.exe"], StringComparer.OrdinalIgnoreCase));

        Assert.Equal(["notepad++.exe"], close.Select(p => p.Name));
    }

    [Fact]
    public void AProcessIdReusedAfterTheUpdatesProcessEndedIsLeftAlone()
    {
        var tree = Root();
        LaunchedProcesses.Grow(tree, [P(300, Winget, "app.exe", Later)], Start);

        var close = LaunchedProcesses.ToClose(tree, Winget, [P(300, 4, "app.exe", Later.AddMinutes(10))], new HashSet<string>());

        Assert.Empty(close);
    }

    private static Dictionary<int, ProcessSeen> Root() => new() { [Winget] = P(Winget, 1, "winget.exe", Start) };

    private static ProcessSeen P(int id, int parent, string name, DateTimeOffset started) => new(id, parent, name, started);
}
