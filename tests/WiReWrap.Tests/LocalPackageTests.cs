using System.Security.Cryptography;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>Packages and folders that the user already has.</summary>
public class LocalPackageTests
{
    private static readonly byte[] Real = Fake.Zip("reAL_winmm_bind reAL-version:9.0\0"u8, "reAL-9.0/dsound.dll", "reAL-9.0/winmm.dll", "reAL-9.0/LICENSE", "reAL-9.0/../evil.dll");

    private static ComponentStore Store(TempDir t, Func<string, byte[]?>? net = null) => new(new AppPaths(t[@"home\data"], t["home"]), new Fake(net ?? (_ => throw new InvalidOperationException("Nothing is to be downloaded"))));

    private static byte[] Releases(string version, byte[] package) => Encoding.UTF8.GetBytes($$"""
        [{"tag_name":"99.0","prerelease":true,"assets":[{"name":"reAL-99.0.zip","browser_download_url":"https://github.com/PlayNeth/reAL/n","digest":"sha256:{{Convert.ToHexString(SHA256.HashData(package))}}"}]},
         {"tag_name":"8.0","assets":[{"name":"source.txt","browser_download_url":"https://github.com/PlayNeth/reAL/s"}]},
         {"tag_name":"{{version}}","html_url":"https://github.com/PlayNeth/reAL/p","assets":[{"name":"reAL-{{version}}.zip","browser_download_url":"https://github.com/PlayNeth/reAL/x","digest":"sha256:{{Convert.ToHexString(SHA256.HashData(package))}}"}]}]
        """);

    [Fact]
    public async Task APackageOfAnyNameIsTakenAndServesWinmmLater()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t["old download (1).zip"], Real);
        var store = Store(t, url => url.Contains("api.github.com") ? Releases("9.0", Real) : null);
        var package = Assert.Single((await store.OpenAsync(t["old download (1).zip"])).Packages);
        Assert.Equal((ComponentKind.Real, "9.0"), (package.Kind, package.Version));
        var origin = await store.FindOriginAsync(package);
        Assert.Equal("9.0", origin.Release?.Version);
        await store.KeepAsync(package, origin.Release);
        package.Dispose();
        Assert.Equal("9.0", store.InstalledVersion(ComponentKind.Real));
        Assert.False(File.Exists(store.RealWinmm));
        Assert.Empty(Directory.GetFiles(t["home"], "evil.dll", SearchOption.AllDirectories));
        await store.EnsureWinmmAsync();
        Assert.True(File.Exists(store.RealWinmm));
    }

    [Fact]
    public async Task APackageWithAnotherChecksumIsTold()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t["reAL-9.0.zip"], Real);
        using var package = (await Store(t).OpenAsync(t["reAL-9.0.zip"])).Packages.Single();
        Assert.Equal(new Origin(null, IsChanged: true), await Store(t, _ => Releases("9.0", [1])).FindOriginAsync(package));
        Assert.Equal(new Origin(null), await Store(t, _ => Releases("9.1", [1])).FindOriginAsync(package));
        Assert.Null((await Store(t, _ => "[]"u8.ToArray()).FindOriginAsync(package)).Release);
    }

    [Theory]
    [InlineData("")]
    [InlineData("reAL-9.0")]
    [InlineData(@"wrappers\sound\reAL-9.0")]
    public async Task AnUnpackedFolderIsFoundFromAbove(string top)
    {
        using var t = new TempDir();
        var folder = Directory.CreateDirectory(Path.Combine(t["mine"], top)).FullName;
        foreach (var f in new[] { "dsound.dll", "winmm.dll", "notes.txt" }) File.WriteAllText(Path.Combine(folder, f), "reAL_winmm_bind reAL-version:9.0\0");
        var store = Store(t);
        var package = Assert.Single((await store.OpenAsync(t["mine"])).Packages);
        Assert.Equal((folder, null), (package.Source.TrimEnd('\\'), package.Sha256));
        Assert.Equal(new Origin(null), await store.FindOriginAsync(package));
        await store.KeepAsync(package, null);
        Assert.Equal(["dsound.dll", "release.json"], Directory.GetFiles(store.Folder(ComponentKind.Real)!).Select(Path.GetFileName));
        File.Move(Path.Combine(folder, "winmm.dll"), t["away.dll"]);
        await Assert.ThrowsAsync<UserException>(() => store.EnsureWinmmAsync());
        File.Move(t["away.dll"], Path.Combine(folder, "winmm.dll"));
        await store.EnsureWinmmAsync();
        Assert.True(File.Exists(store.RealWinmm));
    }

    [Fact]
    public async Task AFolderMayHoldPackages()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(t["mine"]);
        File.WriteAllBytes(t[@"mine\reAL-9.0.zip"], Real);
        // (is no package of a project by its name, so it is not even opened)
        File.WriteAllText(t[@"mine\holidays.zip"], "x");
        using var package = Assert.Single((await Store(t).OpenAsync(t["mine"])).Packages);
        Assert.NotNull(package.Sha256);
    }

    [Fact]
    public async Task WhatOnlyHasTheNameIsLeft()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(t["mine"]);
        foreach (var f in new[] { "dinput.dll", "dsound.dll", "winmm.dll" }) File.WriteAllText(t[@"mine\" + f], "a mod");
        File.WriteAllBytes(t["dg.zip"], Fake.Zip("x"u8, "MS/x86/DDraw.dll", "MS/x86/D3D9.dll", "MS/x64/D3D9.dll", "3Dfx/x86/Glide2x.dll", "dgVoodoo.conf"));
        File.WriteAllText(t["broken.zip"], "x");
        var store = Store(t);
        foreach (var p in new[] { "mine", @"mine\dinput.dll", "dg.zip" }) Assert.Empty((await store.OpenAsync(t[p])).Packages);
        await Assert.ThrowsAsync<UserException>(() => store.OpenAsync(t["broken.zip"]));
        Assert.Empty(Directory.GetDirectories(t[@"home\data\components\.new"]));
    }

    [Fact]
    public void FindsEachProjectWhereverItBegins()
    {
        string[] xidi = ["Win32/Xidi.32.dll", "x64/Xidi.64.dll", "Win32/Xidi.HookModule.32.dll"], openAl = ["bin/Win32/soft_oal.dll", "bin/Win64/soft_oal.dll", "include/al.h"];
        var found = ComponentStore.Find([.. xidi.Select(f => "a/Xidi-v1/" + f), .. openAl, .. xidi.Take(1).Select(f => "half/" + f)]).ToList();
        Assert.Equal([(ComponentKind.OpenAlSoft, "", 2), (ComponentKind.Xidi, "a/Xidi-v1/", 2)], found.Select(f => (f.Kind, f.Top, f.Files.Count)));
    }
}
