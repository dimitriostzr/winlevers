using System.Net;
using WinLevers.Core.Network;
using WinLevers.Presentation.Lock;
using WinLevers.Presentation.Network;
using WinLevers.Presentation.ViewModels;
using Xunit;

namespace WinLevers.Presentation.Tests;

/// <summary>The app lock, the search buttons' addresses, and the connections sampler.</summary>
public class LockAndSearchTests
{
    private readonly LockSettings _settings = new();
    private readonly Clock _clock = new(new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero));
    private int _saves;

    [Fact]
    public void WithoutAPasscodeTheAppNeverLocks()
    {
        var appLock = Lock();

        appLock.OnStart();
        appLock.Lock();

        Assert.False(appLock.IsLocked);
        Assert.False(appLock.HasPasscode);
    }

    [Fact]
    public void APasscodeIsKeptOnlyAsASaltedHash()
    {
        var appLock = Lock();

        Assert.Null(appLock.SetPasscode(null, "1234"));

        Assert.True(appLock.HasPasscode);
        Assert.DoesNotContain("1234", _settings.Hash);
        Assert.NotNull(_settings.Salt);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void TheRightPasscodeUnlocksAndAWrongOneDoesNot()
    {
        var appLock = Lock();
        appLock.SetPasscode(null, "secret");
        appLock.OnStart();

        Assert.True(appLock.IsLocked);
        Assert.False(appLock.TryUnlock("guess"));
        Assert.Equal("Wrong passcode.", appLock.Message);
        Assert.True(appLock.TryUnlock("secret"));
        Assert.False(appLock.IsLocked);
        Assert.True(appLock.WhenUnlockedAsync().IsCompleted);
    }

    [Fact]
    public void AfterFiveWrongTriesTheNextHasToWait()
    {
        var appLock = Lock();
        appLock.SetPasscode(null, "secret");
        appLock.Lock();

        for (var i = 0; i < 5; i++)
        {
            appLock.TryUnlock("guess");
        }

        Assert.StartsWith("Wrong passcode. Try again in 30 seconds", appLock.Message);
        Assert.False(appLock.TryUnlock("secret"));
        Assert.StartsWith("Too many wrong tries", appLock.Message);

        _clock.Now = _clock.Now.AddSeconds(31);
        Assert.True(appLock.TryUnlock("secret"));
    }

    [Fact]
    public void ItLocksItselfAfterTheChosenTimeWithoutInput()
    {
        var appLock = Lock();
        appLock.SetPasscode(null, "secret");
        _settings.AutoLockMinutes = 5;

        _clock.Now = _clock.Now.AddMinutes(4);
        appLock.Tick();
        Assert.False(appLock.IsLocked);

        appLock.Touch();
        _clock.Now = _clock.Now.AddMinutes(4);
        appLock.Tick();
        Assert.False(appLock.IsLocked);

        _clock.Now = _clock.Now.AddMinutes(2);
        appLock.Tick();
        Assert.True(appLock.IsLocked);
    }

    [Fact]
    public void ChangingOrRemovingThePasscodeNeedsTheCurrentOne()
    {
        var appLock = Lock();
        appLock.SetPasscode(null, "secret");

        Assert.NotNull(appLock.SetPasscode("wrong", "newcode"));
        Assert.NotNull(appLock.SetPasscode("secret", "abc"));
        Assert.Null(appLock.SetPasscode("secret", "newcode"));
        Assert.NotNull(appLock.RemovePasscode("secret"));
        Assert.Null(appLock.RemovePasscode("newcode"));
        Assert.False(appLock.HasPasscode);
    }

    [Theory]
    [InlineData(SearchEngine.Google, "https://www.google.com/search?q=sshd.exe%20port%2022")]
    [InlineData(SearchEngine.Bing, "https://www.bing.com/search?q=sshd.exe%20port%2022")]
    [InlineData(SearchEngine.DuckDuckGo, "https://duckduckgo.com/?q=sshd.exe%20port%2022")]
    [InlineData(SearchEngine.Startpage, "https://www.startpage.com/do/search?q=sshd.exe%20port%2022")]
    public void ASearchIsTheEnginesSearchPageForTheTerms(SearchEngine engine, string url)
    {
        Assert.Equal(url, WebSearch.For(engine, "  sshd.exe   port 22 ").AbsoluteUri);
    }

    [Fact]
    public async Task TheSamplerKeepsOneRowPerConnectionAndGreysClosedOnes()
    {
        var reader = new Reader();
        var page = new ConnectionsViewModel(reader, new NoNames(), _clock);
        var browser = new NetProcess(500, "msedge.exe", @"C:\Edge\msedge.exe", []);
        var server = new NetProcess(600, "sshd.exe", null, []);

        reader.Next = Snap([
            (Out("142.250.1.1", 443, 51000), browser),
            (Out("127.0.0.1", 5000, 51001), browser),
            (new NetEndpoint(NetProtocol.Tcp, IPAddress.Parse("0.0.0.0"), 22, null, 0, TcpState.Listen, 600), server),
            (new NetEndpoint(NetProtocol.Tcp, IPAddress.Parse("192.168.1.10"), 22, IPAddress.Parse("192.168.1.20"), 50000, TcpState.Established, 600), server),
        ]);
        await page.SampleAsync();

        Assert.Equal(2, page.Rows.Count);
        Assert.Equal("In", page.Rows.Single(r => r.Process.Id == 600).DirectionText);
        Assert.Equal("Internet", page.Rows.Single(r => r.Process.Id == 500).NetworkText);

        _clock.Now = _clock.Now.AddSeconds(2);
        reader.Next = Snap([(Out("142.250.1.1", 443, 51000), browser)]);
        await page.SampleAsync();

        var closed = page.Rows.Single(r => r.Process.Id == 600);
        Assert.False(closed.IsOpen);
        Assert.Equal("Closed", closed.StateText);
        Assert.Equal(StateTone.Muted, closed.RowTone);
        Assert.Equal(1, page.OpenCount);

        page.KeepClosed = false;
        Assert.Single(page.Rows);

        page.HideLoopback = false;
        Assert.Single(page.Rows);

        page.OnlyInternet = true;
        page.Search = "edge";
        Assert.Equal("msedge.exe", Assert.Single(page.Rows).ProgramText);
    }

    private AppLock Lock() => new(() => _settings, () => _saves++, _clock);

    private static NetEndpoint Out(string remote, int remotePort, int localPort) =>
        new(NetProtocol.Tcp, IPAddress.Parse("192.168.1.10"), localPort, IPAddress.Parse(remote), remotePort, TcpState.Established, 500);

    private static NetworkSnapshot Snap(IReadOnlyList<(NetEndpoint Endpoint, NetProcess Process)> items) =>
        new([.. items.Select(i => i.Endpoint)], items.Select(i => i.Process).DistinctBy(p => p.Id).ToDictionary(p => p.Id), DateTimeOffset.UtcNow);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Reader : INetworkReader
    {
        public NetworkSnapshot Next { get; set; } = new([], new Dictionary<int, NetProcess>(), DateTimeOffset.UtcNow);

        public NetworkSnapshot Read() => Next;
    }

    private sealed class NoNames : IHostNames
    {
        public Task<string?> NameOfAsync(IPAddress address) => Task.FromResult<string?>(null);
    }
}
