using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class DxvkTests
{
    private static readonly byte[] Package = Tar("dxvk-3.2.1/x32/d3d8.dll", "dxvk-3.2.1/x32/d3d9.dll", "dxvk-3.2.1/x32/dxgi.dll", "dxvk-3.2.1/x64/d3d8.dll", "dxvk-3.2.1/x64/d3d9.dll", "dxvk-3.2.1/x64/../../evil.dll");

    private static byte[] Tar(params string[] names)
    {
        var data = new MemoryStream();
        using (var tar = new TarWriter(new GZipStream(data, CompressionMode.Compress, leaveOpen: true)))
            foreach (var n in names) tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, n) { DataStream = new MemoryStream(Encoding.ASCII.GetBytes(n)) });
        return data.ToArray();
    }

    private static GameAnalysis Game(Engines graphics, Bits bits = Bits.X86) => new(bits, false, false, Engines.None, "") { Graphics = graphics };

    [Fact]
    public async Task ItsPackageIsUnpackedWithoutWhatIsNotNeeded()
    {
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t[@"home\data"], t["home"]), new Fake(_ => Package));
        var release = new Release("3.2.1", "dxvk-3.2.1.tar.gz", "https://github.com/doitsujin/dxvk/releases/download/v3.2.1/dxvk-3.2.1.tar.gz", Convert.ToHexString(SHA256.HashData(Package)), default, "", "");
        await store.DownloadAsync(ComponentKind.Dxvk, release);
        var dir = store.Folder(ComponentKind.Dxvk)!;
        Assert.Equal(["release.json", @"x32\d3d8.dll", @"x32\d3d9.dll", @"x64\d3d8.dll", @"x64\d3d9.dll"], Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f)).Order(StringComparer.Ordinal));
        Assert.Empty(Directory.GetFiles(t.Path, "evil.dll", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AnOwnPackageIsRecognisedAndADamagedOneIsTold()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t["dxvk-3.2.1.tar.gz"], Package);
        File.WriteAllBytes(t["broken.tar.gz"], [1, 2, 3, .. Package]);
        File.WriteAllBytes(t["cut.tar.gz"], Package[..60]);
        var store = new ComponentStore(new AppPaths(t[@"home\data"], t["home"]), new Fake(_ => null));
        // (the DLLs in it do not say that they are DXVK)
        Assert.Empty((await store.OpenAsync(t["dxvk-3.2.1.tar.gz"])).Packages);
        foreach (var f in new[] { "broken.tar.gz", "cut.tar.gz" }) await Assert.ThrowsAsync<UserException>(() => store.OpenAsync(t[f]));
    }

    [Theory]
    [InlineData(Engines.None, Bits.X86, "D3D8.dll D3D9.dll")]
    [InlineData(Engines.DgDirect3D8, Bits.X86, "D3D8.dll D3D9.dll")]
    [InlineData(Engines.DgDirect3D8 | Engines.DgDirect3D9, Bits.X86, "D3D8.dll D3D9.dll")]
    [InlineData(Engines.DgDirect3D9, Bits.X86, "D3D9.dll")]
    [InlineData(Engines.DgDirect3D9, Bits.X64, "D3D9.dll")]
    public void TakesWhatTheGameKnows(Engines graphics, Bits bits, string expected) =>
        Assert.Equal(expected, string.Join(' ', Wrappers.Names(Engines.Dxvk, Game(graphics, bits))));

    [Fact]
    public void GoesAloneAndIsNeverRecommended()
    {
        Assert.Equal(Engines.Real | Engines.Dxvk, Wrappers.Adjust(Engines.Real | Engines.DgDirect3D9 | Engines.Dxvk, Engines.Dxvk));
        Assert.Equal(Engines.DgDirect3D9, Wrappers.Adjust(Engines.DgDirect3D9 | Engines.Dxvk, Engines.DgDirect3D9));
        Assert.Equal((ComponentKind.Dxvk, "d3d9.maxFrameRate"), Wrappers.FrameLimitOf(Engines.Dxvk) is { } l ? (l.Kind, l.Option.Key) : default);
        Assert.DoesNotContain(Recommendation.All, r => r.Engines.HasFlag(Engines.Dxvk));
        Assert.True(Wrappers.CanUseDxvk(Game(Engines.None)));
        Assert.False(Wrappers.CanUseDxvk(Game(Engines.DgDirectDraw)));
        Assert.False(Wrappers.CanUseDxvk(Game(Engines.None) with { Newer = NewDirect3D.Direct3D11 }));
        Assert.True(Wrappers.CanUseDxvk(Game(Engines.DgDirect3D9, Bits.X64) with { Newer = NewDirect3D.Direct3D10 }));
    }

    [Fact]
    public void ItsSettingsStandAboveAnySection()
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        var limit = DxvkOptions.FrameLimit;
        void Set(string? value)
        {
            var f = OptionFile.ForGame(ComponentKind.Dxvk, exe);
            f.Set(limit, value);
            f.Save();
        }
        Set("60");
        Assert.Equal("d3d9.maxFrameRate=60", File.ReadAllText(t["dxvk.conf"]).Trim());
        File.WriteAllText(t["dxvk.conf"], "# mine\r\ndxvk.hud = fps\r\n\r\n[other.exe]\r\nd3d9.maxFrameRate = 30\r\n");
        Set("120");
        Assert.Equal("# mine\r\ndxvk.hud = fps\r\nd3d9.maxFrameRate=120\r\n\r\n[other.exe]\r\nd3d9.maxFrameRate = 30\r\n", File.ReadAllText(t["dxvk.conf"]));
        Assert.Equal("120", OptionFile.ForGame(ComponentKind.Dxvk, exe).Get(limit));
        Set(null);
        Assert.Equal("# mine\r\ndxvk.hud = fps\r\n\r\n[other.exe]\r\nd3d9.maxFrameRate = 30\r\n", File.ReadAllText(t["dxvk.conf"]));
        File.WriteAllText(t["dxvk.conf"], "[other.exe]\r\nd3d9.maxFrameRate = 30\r\n");
        Assert.Null(OptionFile.ForGame(ComponentKind.Dxvk, exe).Get(limit));
        Set("60");
        Assert.StartsWith("d3d9.maxFrameRate=60\r\n", File.ReadAllText(t["dxvk.conf"]));
    }

    [Fact]
    public void ItsLogsAreFound()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        foreach (var n in new[] { "game_d3d8.log", "game_d3d9.log", "other_d3d9.log" }) File.WriteAllText(t[@"g\" + n], "info:  Game: game.exe");
        Assert.Equal(["game_d3d8.log", "game_d3d9.log"], GameLogs.Find(new AppPaths(t["data"], t["home"]), exe).Where(l => l.Source == ComponentKind.Dxvk).Select(l => Path.GetFileName(l.File)).Order());
    }

    [Theory]
    [InlineData("d3d11.dll d3d9.dll", NewDirect3D.Direct3D11)]
    [InlineData("D3D10_1.DLL", NewDirect3D.Direct3D10)]
    [InlineData("d3d12.dll d3d10.dll", NewDirect3D.Direct3D10 | NewDirect3D.Direct3D12)]
    [InlineData("d3d9.dll", NewDirect3D.None)]
    public void NewerInterfacesAreRecognised(string text, NewDirect3D expected)
    {
        using var t = new TempDir();
        Assert.Equal(expected, GameAnalyzer.Analyze(t.Pe("game.exe", text: text), null).Newer);
    }

    [Theory]
    [InlineData("4a4e6fc1-c341-11d1-b73a-444553540000", "dsound.dll", 1)]
    [InlineData("0306a6a8-b224-11d2-99e5-0000e8d8c722", "dsound.dll", 2)]
    [InlineData("a8fa6882-b476-11d3-bdb9-00c0f02ddf87", "OpenAL32.dll EAX2.0", 3)]
    [InlineData("00000000-0000-0000-0000-000000000000", "OpenAL32.dll EAX5.0", 5)]
    [InlineData("00000000-0000-0000-0000-000000000000", "dsound.dll", 0)]
    public void EaxIsRecognisedByItsIdentifiers(string id, string text, int expected)
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe", text: text);
        File.WriteAllBytes(exe, [.. File.ReadAllBytes(exe), .. new Guid(id).ToByteArray()]);
        Assert.Equal(expected, GameAnalyzer.Analyze(exe, null).Eax);
    }
}
