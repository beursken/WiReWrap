using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

public enum ComponentKind { Real, Dsoal, OpenAlSoft, DgVoodoo, DInputTo8, Xidi, DxWnd, DxWrapper, Dxvk, SpecialK, XLiveLessNess, DDrawCompat, Gd3d11, AltRenderer, UnrealRenderers, D2dx, D2gl }

public enum ExtraKind { D3drm, GlideSplash, OpenGlDrvUnreal, OpenGlDrvDeusEx, OpenGlDrvNerf, OpenGlDrvKlingon, OpenGlDrvEnforcer }

/// <summary>
/// Files that dgVoodoo's author offers beside it, and OpenGLDrv. They have no releases, so each is known by its checksum:
/// another file at that address is refused. The author of OpenGLDrv keeps the older versions where they are.
/// </summary>
public sealed record Extra(ExtraKind Kind, string Version, string Url, string Sha256, IReadOnlyList<string> Files)
{
    private static readonly Extra[] All =
    [
        new(ExtraKind.D3drm, "5.2.3790.0", "https://dege.fw.hu/dgVoodoo2/bin/D3DRM.zip", "28dd00f34d8d4d050a4e5888918742fc4b1c1b1387e038a51e9f08ccfb948b5c", ["d3drm.dll"]),
        new(ExtraKind.GlideSplash, "1.0.0.4", "https://dege.fw.hu/dgVoodoo2/bin/3DfxSplashDlls.zip", "547d66fbea212d66bdc76e4301138c48c3e02f94190d8a8ec7115eab324fc25a", ["3dfxspl2.dll", "3dfxspl3.dll"]),
        OpenGlDrv(ExtraKind.OpenGlDrvUnreal, "Unreal-Gold", "20260622", "b7575af40aa1ed7d4e62a9adfcb61b643d2724a880b046d700007eba3c35ab84"),
        OpenGlDrv(ExtraKind.OpenGlDrvDeusEx, "DeusEx-1112fm", "20261029", "d591d67b9d6e732459d179738f0ebf46bdfab101782728d5a758e4d07e714a3a"),
        OpenGlDrv(ExtraKind.OpenGlDrvNerf, "Nerf-1.2", "20260622", "a743a32c001d44a68b1a1d7da4e3970a275e06eee2e645592639cad1c3caf711"),
        OpenGlDrv(ExtraKind.OpenGlDrvKlingon, "Klingons-1.1", "20260629", "2ff2e67c8a992a0736933fc266feb346a0850d6058ee9c39076cd9de61a17c5e"),
        OpenGlDrv(ExtraKind.OpenGlDrvEnforcer, "Enforcer-1.0", "20260622", "26aff3792452542cebc36ca861d203acf2abf25b42e07e12621c4cff996a57da"),
    ];

    private static Extra OpenGlDrv(ExtraKind kind, string game, string version, string sha256) =>
        new(kind, version, $"{UnrealEngine.OpenGlDrvPage}release/OpenGLDrv-{game}-{version}.zip", sha256, [UnrealEngine.OpenGlDrv, "OpenGLDrv.int"]);

    public static Extra Of(ExtraKind kind) => All.First(e => e.Kind == kind);
    public static ExtraKind? WithChecksum(string sha256) => All.FirstOrDefault(e => e.Sha256.Equals(sha256, StringComparison.OrdinalIgnoreCase))?.Kind;
    public static bool IsPackageName(string name) => All.Any(e => e.PackageName.Equals(name, StringComparison.OrdinalIgnoreCase));
    public string PackageName => Path.GetFileName(Url);
}

public sealed record Release(string Version, string AssetName, string Url, string? Sha256, DateTimeOffset Published, string Notes, string Page)
{
    /// <summary>The user's own package or folder that it was taken from instead of being downloaded.</summary>
    public string? Source { get; init; }
    /// <summary>All packages, where the release has one for each game. The first is the one named above.</summary>
    public IReadOnlyList<ReleasePart>? Parts { get; init; }
}

public sealed record ReleasePart(string AssetName, string Url, string? Sha256);

/// <summary>Trouble the user can do something about: the text is shown as it is.</summary>
public sealed class UserException(string message, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>GitHub answers only 60 questions an hour, counted for everybody behind the same internet connection.</summary>
    public bool IsLimit { get; init; }
}

/// <summary>Fetches the projects from their releases on GitHub, GitLab or SourceForge, and keeps them, one folder per version.</summary>
public sealed partial class ComponentStore(AppPaths paths, HttpMessageHandler? handler = null)
{
    private readonly HttpClient _http = CreateClient(handler);

    /// <summary>How long a download may stand still before it is given up.</summary>
    internal TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(30);

    private sealed record Project(string Name, string Repository, string Folder, Func<string, bool> IsAsset, string[] Needed);

    private static Project Of(ComponentKind kind) => kind switch
    {
        ComponentKind.Real => new("reAL", "PlayNeth/reAL", "reAL", a => a.StartsWith("reAL", StringComparison.OrdinalIgnoreCase) && a.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), ["dsound.dll"]),
        ComponentKind.OpenAlSoft => new("OpenAL Soft", "kcat/openal-soft", "openal-soft", a => a.EndsWith("-bin.zip", StringComparison.OrdinalIgnoreCase), [@"Win32\soft_oal.dll", @"Win64\soft_oal.dll"]),
        // (one release collects all builds; "DSOAL.zip" is the newest of them)
        ComponentKind.Dsoal => new("DSOAL", "kcat/dsoal", "dsoal", a => DsoalZip().IsMatch(a), [@"Win32\dsound.dll", @"Win32\dsoal-aldrv.dll", @"Win64\dsound.dll", @"Win64\dsoal-aldrv.dll"]),
        // (not the packages "_dbg" and "_dev64")
        ComponentKind.DgVoodoo => new("dgVoodoo 2", "dege-diosg/dgVoodoo2", "dgVoodoo2", a => DgVoodooZip().IsMatch(a), [@"MS\x86\DDraw.dll", @"MS\x86\D3D9.dll", @"MS\x64\D3D9.dll", @"3Dfx\x86\Glide2x.dll", "dgVoodoo.conf"]),
        ComponentKind.DInputTo8 => new("dinputto8", "elishacloud/dinputto8", "dinputto8", a => a.Equals("dinput.dll", StringComparison.OrdinalIgnoreCase), ["dinput.dll"]),
        ComponentKind.Xidi => new("Xidi", "samuelgr/Xidi", "Xidi", a => a.StartsWith("Xidi-v", StringComparison.OrdinalIgnoreCase) && a.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), [@"Win32\Xidi.32.dll", @"x64\Xidi.64.dll"]),
        // (without dxwnd.exe, which is not needed here and which some virus scanners report, and without the codecs and tools)
        ComponentKind.DxWnd => new("DxWnd", "dxwnd", "DxWnd", a => DxWndRar().IsMatch(a), ["dxwnd.dll", @"proxy\ddraw.dll", @"proxy\d3d8.dll", @"proxy\d3d9.dll", @"proxy\opengl32.dll", "gpl-3.0.txt"]),
        // (not the packages for single DirectX versions, Windows XP and debugging)
        ComponentKind.DxWrapper => new("dxwrapper", "elishacloud/dxwrapper", "dxwrapper", a => a.Equals("dxwrapper.zip", StringComparison.OrdinalIgnoreCase), ["dxwrapper.dll", "dxwrapper.ini", @"Stub\ddraw.dll", @"Stub\d3d8.dll", @"Stub\d3d9.dll", "License.txt"]),
        // (not "dxvk-native", which is for Linux; of the DLLs only those for Direct3D 8 and 9)
        ComponentKind.Dxvk => new("DXVK", "doitsujin/dxvk", "dxvk", a => DxvkTar().IsMatch(a), [@"x32\d3d9.dll", @"x32\d3d8.dll", @"x64\d3d9.dll"]),
        ComponentKind.SpecialK => new("Special K", "SpecialKO/SpecialK", "SpecialK", a => a.Equals("SpecialK.7z", StringComparison.OrdinalIgnoreCase), ["SpecialK32.dll", "SpecialK64.dll"]),
        ComponentKind.XLiveLessNess => new("XLiveLessNess", "GlitchyScripts/xlivelessness", "XLiveLessNess", a => XllnZip().IsMatch(a), ["xlive.dll", LiveGames.Defaults + @"\10040002.dat"]),
        // (not the packages for debugging and those for early builds of Windows 11 24H2)
        ComponentKind.DDrawCompat => new("DDrawCompat", "narzoul/DDrawCompat", "DDrawCompat", a => DDrawCompatZip().IsMatch(a), ["ddraw.dll"]),
        // (not the packages for debugging)
        ComponentKind.Gd3d11 => new("GD3D11", "kirides/GD3D11", "GD3D11", a => Gd3d11Zip().IsMatch(a), ["ddraw.dll", @"GD3D11\Bin\g1.dll", @"GD3D11\Bin\g2a.dll"]),
        ComponentKind.AltRenderer => new("LegacyAltRenderer", "SaiyansKing/Gothic-LegacyAltRenderer", "LegacyAltRenderer", a => a.Equals("LegacyAltRenderer.zip", StringComparison.OrdinalIgnoreCase), ["ddraw.dll", "dxvk2.dll", "wined3d.dll"]),
        ComponentKind.UnrealRenderers => new("Unreal Engine 1 Renderers", "theastropath/UnrealEngine1Renderers", "UnrealEngine1Renderers", a => UnrealEngine.Packages.Any(p => a.Equals(p + ".zip", StringComparison.OrdinalIgnoreCase)),
            [.. UnrealEngine.Packages.SelectMany(p => UnrealEngine.Names.Select(n => $@"{p}\{n}"))]),
        // (not the package whose pictures lie in files of their own)
        ComponentKind.D2dx => new("D2DX", "Jarcho/d2dx", "d2dx", a => D2dxZip().IsMatch(a), ["glide3x.dll", "d2fps.dll"]),
        ComponentKind.D2gl => new("D2GL", "bayaraa/d2gl", "d2gl", a => D2glZip().IsMatch(a), ["glide3x.dll", "d2gl.mpq"]),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    [GeneratedRegex(@"^d2dx-\d{4}-\d\d-\d\d\.zip$", RegexOptions.IgnoreCase)] private static partial Regex D2dxZip();
    [GeneratedRegex(@"^D2GL\.v\d+(\.\d+)+\.zip$", RegexOptions.IgnoreCase)] private static partial Regex D2glZip();
    [GeneratedRegex(@"^GD3D11-v\d+(\.\d+)+\.zip$", RegexOptions.IgnoreCase)] private static partial Regex Gd3d11Zip();
    [GeneratedRegex(@"^DDrawCompat-v\d+(\.\d+)+\.zip$", RegexOptions.IgnoreCase)] private static partial Regex DDrawCompatZip();
    [GeneratedRegex(@"^v(\d+)_(\d+)_(\d+)(_fx\d+)?_build\.rar$", RegexOptions.IgnoreCase)] private static partial Regex DxWndRar();
    [GeneratedRegex(@"^XLiveLessNess-v\d+(\.\d+)+-Release\.zip$", RegexOptions.IgnoreCase)] private static partial Regex XllnZip();
    // (the package lies on a server of the author's, and the text of the release on GitLab names it with its checksum)
    [GeneratedRegex(@"(https://dl\.glitchyscripts\.com/xlln/(XLiveLessNess-v(\d+(?:\.\d+)+)-Release\.zip))\s*(?:<br>\s*)+SHA-256:\s*`?([0-9a-f]{64})\b", RegexOptions.IgnoreCase)] private static partial Regex XllnPackage();
    [GeneratedRegex(@"^dxvk-\d+(\.\d+)*\.tar\.gz$", RegexOptions.IgnoreCase)] private static partial Regex DxvkTar();
    [GeneratedRegex(@"^DSOAL(_r\d+)?\.zip$", RegexOptions.IgnoreCase)] private static partial Regex DsoalZip();
    [GeneratedRegex(@"(?<![A-Za-z0-9])r\d+(?![A-Za-z0-9])")] private static partial Regex DsoalBuild();
    [GeneratedRegex(@"^dgVoodoo\d+(_\d+)*\.zip$", RegexOptions.IgnoreCase)] private static partial Regex DgVoodooZip();

    /// <summary>Packages from before GitHub named checksums, as they were there on 1 January 2027: another file at that address is refused.</summary>
    private static readonly Dictionary<string, string> KnownSums = new()
    {
        ["https://github.com/Jarcho/d2dx/releases/download/v0.103.4/d2dx-2024-02-25.zip"] = "1a7804721a2b0ce681436aad779296ab6ec8e0e61416b0361e452729bfc01f3b",
        ["https://github.com/bayaraa/d2gl/releases/download/v1.3.3/D2GL.v1.3.3.zip"] = "33862ab74f314f9e72f992dd8850f8bfd0d6533ef0e4a0015867fc6524125ea2",
    };

    public static string NameOf(ComponentKind kind) => Of(kind).Name;
    public static string Repository(ComponentKind kind) => Of(kind).Repository;
    /// <summary>The project's page, without "https://".</summary>
    public static string Site(ComponentKind kind) => (kind switch { ComponentKind.DxWnd => "sourceforge.net/projects/", ComponentKind.XLiveLessNess => "gitlab.com/", _ => "github.com/" }) + Repository(kind);

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var c = handler is null ? new HttpClient() : new HttpClient(handler);
        c.Timeout = TimeSpan.FromMinutes(1);
        // (packages are read piece by piece; what is taken as a whole are lists of releases)
        c.MaxResponseContentBufferSize = 16 << 20;
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WiReWrap", "1.0"));
        return c;
    }

    // ---------------------------------------------------------------- what is here

    private string Root(ComponentKind kind) => Path.Combine(paths.ComponentsDir, Of(kind).Folder);

    /// <summary>The newest version kept here, or null. One that a virus scanner has taken files from is no longer there: it is fetched anew.</summary>
    public string? InstalledVersion(ComponentKind kind) =>
        !Directory.Exists(Root(kind)) ? null
            : Directory.GetDirectories(Root(kind)).Where(d => IsComplete(kind, d))
                .Select(d => Path.GetFileName(d)).OrderByDescending(v => v, VersionComparer.Instance).FirstOrDefault();

    private static bool IsComplete(ComponentKind kind, string folder) => Of(kind).Needed.Append("release.json").All(f => File.Exists(Path.Combine(folder, f)));

    public string? Folder(ComponentKind kind) => InstalledVersion(kind) is { } v ? Path.Combine(Root(kind), v) : null;

    public string RealDsound => Path.Combine(Need(ComponentKind.Real), "dsound.dll");
    public string RealWinmm => Path.Combine(Need(ComponentKind.Real), "winmm.dll");
    /// <summary>Whether it is kept here already, for the version in use.</summary>
    public bool HasRealWinmm => Folder(ComponentKind.Real) is { } dir && IsWinmm(Path.Combine(dir, "winmm.dll"));
    private static bool IsWinmm(string file) => File.Exists(file) && FileMarks.RealVersion(file) is not null;
    public string OpenAlSoft(Bits bits) => Path.Combine(Need(ComponentKind.OpenAlSoft), bits == Bits.X64 ? "Win64" : "Win32", "soft_oal.dll");

    /// <summary>A project's own settings file with its explanations, where a game's begins. Not every project has one.</summary>
    public string? Template(ComponentKind kind) => Folder(kind) is not { } folder ? null : kind switch
    {
        ComponentKind.DgVoodoo => Path.Combine(folder, "dgVoodoo.conf"),
        ComponentKind.DxWrapper => Path.Combine(folder, "dxwrapper.ini"),
        _ => null,
    };

    public IEnumerable<string> ExtraFiles(ExtraKind kind) => Extra.Of(kind).Files.Select(f => Path.Combine(ExtraDir(kind), f));
    private string ExtraDir(ExtraKind kind) => Path.Combine(paths.ComponentsDir, "extras", Extra.Of(kind).Sha256[..12]);

    internal string Need(ComponentKind kind) => Folder(kind) ?? throw new UserException(
        Texts.F("{0} has not been downloaded yet. Please fetch it under “Updates” first.", NameOf(kind)));

    // ---------------------------------------------------------------- what the projects offer

    public async Task<Release> GetLatestAsync(ComponentKind kind, CancellationToken stop = default)
    {
        if (kind == ComponentKind.DxWnd) return PickDxWnd(await AskAsync<SfAnswer>($"https://sourceforge.net/projects/{Repository(kind)}/best_release.json", stop));
        // (all versions of DDrawCompat are marked as prereleases, so there is no "latest" one)
        if (kind is ComponentKind.Dsoal or ComponentKind.XLiveLessNess or ComponentKind.DDrawCompat)
            return (await OffersAsync(kind, stop)).MaxBy(r => r.Version, VersionComparer.Instance)
                ?? throw new UserException(kind == ComponentKind.XLiveLessNess ? Texts.T("GitLab offers no suitable package of XLiveLessNess at the moment.") : Texts.T("GitHub gave an empty answer."));
        // (GitHub leaves drafts and prereleases out here, so OpenAL Soft's nightly builds are never offered)
        return Pick(kind, await AskGitHubAsync(Repository(kind), stop));
    }

    private Task<List<Release>> OffersAsync(ComponentKind kind, CancellationToken stop) => kind switch
    {
        ComponentKind.Dsoal => DsoalBuildsAsync(stop), ComponentKind.XLiveLessNess => XllnReleasesAsync(stop), _ => ReleasesAsync(kind, stop),
    };

    /// <summary>The releases of a project on GitHub that have a package for here, the newest hundred.</summary>
    private async Task<List<Release>> ReleasesAsync(ComponentKind kind, CancellationToken stop) =>
        [.. (await AskAsync<GhRelease[]>($"https://api.github.com/repos/{Repository(kind)}/releases?per_page=100", stop) ?? [])
            .Where(r => r is { Tag: not null, Assets: not null } && (!r.IsPrerelease || kind == ComponentKind.DDrawCompat) && r.Assets.Any(a => Of(kind).IsAsset(a.Name))).Select(r => Pick(kind, r))];

    /// <summary>DSOAL has no releases but this one, to which each build is added under its number.</summary>
    private async Task<List<Release>> DsoalBuildsAsync(CancellationToken stop)
    {
        var all = await AskGitHubAsync(Repository(ComponentKind.Dsoal), stop, "tags/archive");
        return [.. from a in all.Assets
                   let build = DsoalBuild().Match(a.Name)
                   where build.Success && DsoalZip().IsMatch(a.Name)
                   select Pick(ComponentKind.Dsoal, all with { Tag = build.Value, Published = a.Created, Body = "", Assets = [a] })];
    }

    private async Task<List<Release>> XllnReleasesAsync(CancellationToken stop) =>
        [.. (await AskAsync<GlRelease[]>($"https://gitlab.com/api/v4/projects/{Uri.EscapeDataString(Repository(ComponentKind.XLiveLessNess))}/releases?per_page=100", stop) ?? []).Select(PickXlln).OfType<Release>()];

    /// <summary>The package a release names, or null if there is none with a checksum.</summary>
    internal static Release? PickXlln(GlRelease r) => XllnPackage().Match(r.Text ?? "") is { Success: true } m && r.Tag == "v" + m.Groups[3].Value
        ? new Release(m.Groups[3].Value, m.Groups[2].Value, m.Groups[1].Value, m.Groups[4].Value, r.Published, "", $"https://{Site(ComponentKind.XLiveLessNess)}/-/releases/{r.Tag}") : null;

    private async Task<GhRelease> AskGitHubAsync(string repository, CancellationToken stop, string which = "latest") =>
        await AskAsync<GhRelease>($"https://api.github.com/repos/{repository}/releases/{which}", stop) is { Tag: not null, Assets: not null } answer
            ? answer : throw new UserException(Texts.T("GitHub gave an empty answer."));

    private async Task<T?> AskAsync<T>(string url, CancellationToken stop)
    {
        using var r = await SendAsync(url, stop, whole: true);
        try { return await JsonSerializer.DeserializeAsync<T>(await r.Content.ReadAsStreamAsync(stop), cancellationToken: stop); }
        // (the sign-in page of a hotel, say, answers for everybody)
        catch (JsonException e) { throw new UserException(Texts.F("{0} gave an answer that cannot be read. Does this network ask you to sign in first?", HostOf(url)), e); }
    }

    /// <summary>The newest version of WiReWrap itself, in the variant that is running. A beta version learns of other beta versions too.</summary>
    /// <returns>Null as long as no version is published.</returns>
    public async Task<Release?> GetLatestAsync(AppBuild app, CancellationToken stop = default)
    {
        GhRelease? gh;
        try
        {
            gh = !app.IsBeta ? await AskGitHubAsync(app.Repository, stop)
                : (await AskAsync<GhRelease[]>($"https://api.github.com/repos/{app.Repository}/releases?per_page=100", stop) ?? []).Where(r => r is { Tag: not null, Assets: not null }).MaxBy(r => r.Tag, VersionComparer.Instance);
        }
        catch (UserException e) when (e.InnerException is HttpRequestException { StatusCode: HttpStatusCode.NotFound }) { return null; }
        return gh is null ? null : Pick(app.Repository, a => a.Equals(app.AssetOf(gh.Tag.TrimStart('v')), StringComparison.OrdinalIgnoreCase), gh);
    }

    /// <summary>The program file out of a release of WiReWrap. Without a checksum it is not taken.</summary>
    public async Task<byte[]> FetchAppAsync(Release release, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        if (release.Sha256 is null) throw Unverified(release);
        using var zip = new ZipArchive(await FetchAsync(release.Url, release.AssetName, release.Sha256, progress, stop), ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.Equals("WiReWrap.exe", StringComparison.OrdinalIgnoreCase))
                    ?? throw new UserException(Texts.F("The package {0} lacks {1}.", release.AssetName, "WiReWrap.exe"));
        var data = new MemoryStream((int)Math.Min(entry.Length, MaxPackage));
        await using (var s = entry.Open()) await Task.Run(() => CopyLimited(s, data, release.AssetName), stop);
        return data.ToArray();
    }

    internal static Release PickDxWnd(SfAnswer? answer)
    {
        if (answer?.Release is not { File: not null, Url: not null } r || r.File.Split('/')[^1] is var name && !DxWndRar().IsMatch(name) || !(r.Sha256 is { Length: 64 } sha && sha.All(char.IsAsciiHexDigit))
            || !r.Url.StartsWith("https://sourceforge.net/projects/dxwnd/files/", StringComparison.Ordinal))
            throw new UserException(Texts.T("SourceForge offers no suitable package of DxWnd at the moment."));
        return new Release(DxWndVersion(name), name, r.Url, sha, DateTimeOffset.TryParse(r.Date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : default, "", "https://" + Site(ComponentKind.DxWnd));
    }

    private static string DxWndVersion(string package)
    {
        var m = DxWndRar().Match(package);
        return $"{m.Groups[1].Value}.{m.Groups[2].Value}.{m.Groups[3].Value}{m.Groups[4].Value.Replace("_fx", ".")}";
    }

    internal static Release Pick(ComponentKind kind, GhRelease gh) => Pick(Repository(kind), Of(kind).IsAsset,
        // (its versions are called SK_26_10_10 there, and 26.10.10 in the files)
        kind == ComponentKind.SpecialK && gh.Tag.StartsWith("SK_", StringComparison.Ordinal) ? gh with { Tag = gh.Tag[3..].Replace('_', '.') } : gh) is var release && kind == ComponentKind.UnrealRenderers
            ? release with { Parts = [.. gh.Assets.Where(a => Of(kind).IsAsset(a.Name)).Select(a => Pick(Repository(kind), n => n == a.Name, gh)).Select(r => new ReleasePart(r.AssetName, r.Url, r.Sha256))] } : release;

    private static Release Pick(string repository, Func<string, bool> isAsset, GhRelease gh)
    {
        var asset = gh.Assets.FirstOrDefault(a => isAsset(a.Name))
            ?? throw new UserException(Texts.F("Version {0} of {1} contains no suitable Windows package.", gh.Tag, repository));
        if (!asset.Url.StartsWith("https://github.com/" + repository + "/", StringComparison.OrdinalIgnoreCase))
            throw new UserException(Texts.T("The download address does not belong to the project on GitHub."));
        var version = gh.Tag.TrimStart('v');
        if (version.Length == 0 || version.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-')) || version.Contains(".."))
            throw new UserException(Texts.T("The version number on GitHub is not readable."));
        var sha = asset.Digest is { } d && d.StartsWith("sha256:") ? d[7..] : KnownSums.GetValueOrDefault(asset.Url);
        // (it is opened on a click)
        var page = gh.Page?.StartsWith($"https://github.com/{repository}/", StringComparison.OrdinalIgnoreCase) == true ? gh.Page : "https://github.com/" + repository;
        return new Release(version, asset.Name, asset.Url, sha, gh.Published, gh.Body ?? "", page);
    }

    private static UserException Unverified(Release release) => new(Texts.F("GitHub names no checksum for {0}, so it is not installed.", release.AssetName));

    /// <param name="unverified">The user has agreed to take a package for which there is no checksum.</param>
    public async Task DownloadAsync(ComponentKind kind, Release release, IProgress<double>? progress = null, bool unverified = false, CancellationToken stop = default)
    {
        if (!unverified && (release.Sha256 is null || release.Parts?.Any(p => p.Sha256 is null) == true)) throw Unverified(release);
        var packages = new List<(string Name, MemoryStream Data)>();
        foreach (var part in release.Parts ?? [new ReleasePart(release.AssetName, release.Url, release.Sha256)])
        {
            packages.Add((part.AssetName, await FetchAsync(part.Url, part.AssetName, part.Sha256, release.Parts is null ? progress : null, stop)));
            if (release.Parts is { Count: var count }) progress?.Report((double)packages.Count / count);
        }
        // (what is fetched from the same package later on must at least be the same package)
        release = release with { Sha256 = release.Sha256 ?? Installer.Hash(All(packages[0].Data)) };
        var target = Path.Combine(Root(kind), release.Version);
        var temp = NewFolder();
        try
        {
            await Task.Run(() => Unpack(kind, release, packages, temp, stop), stop);
            await MoveAsync(kind, temp, target, stop);
        }
        finally { ErrorLog.TryDelete(temp); }
    }

    /// <summary>A folder of its own for what is not complete yet: WiReWrap may be open twice, and both fetch the same.</summary>
    private string NewFolder() => Directory.CreateDirectory(Path.Combine(paths.ComponentsDir, ".new", Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>
    /// Deletes all versions but the newest, and what an interrupted download has left. What is in use stays for the
    /// next time. Not to be run while files are copied from here.
    /// </summary>
    public void RemoveOld()
    {
        var temp = new DirectoryInfo(Path.Combine(paths.ComponentsDir, ".new"));
        var old = temp.Exists ? temp.EnumerateDirectories().Where(d => d.CreationTimeUtc < DateTime.UtcNow.AddDays(-1)).ToList() : [];
        foreach (var kind in Enum.GetValues<ComponentKind>())
            if (InstalledVersion(kind) is { } newest) old.AddRange(new DirectoryInfo(Root(kind)).EnumerateDirectories().Where(d => d.Name != newest));
        foreach (var d in old) ErrorLog.TryDelete(d.FullName);
    }

    /// <summary>
    /// DxWnd comes as RAR and Special K as 7z, which .NET cannot read but Windows' own tar can. Only the named files are taken out.
    /// </summary>
    private static void UnpackWithTar(ComponentKind kind, MemoryStream data, string temp, CancellationToken stop)
    {
        const string Name = "package.bin";
        var package = Path.Combine(temp, Name);
        Guard(Name, () => File.WriteAllBytes(package, All(data)));
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe")) { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = temp, RedirectStandardError = true };
        // (from within the folder: tar does not understand every letter in a path)
        foreach (var a in (string[])["-x", "-f", Name, "--", .. Of(kind).Needed.Select(f => f.Replace('\\', '/'))]) start.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(start)!;
            var said = new StringBuilder();
            p.ErrorDataReceived += (_, e) => { lock (said) if (said.Length < 2000) said.AppendLine(e.Data); };
            p.BeginErrorReadLine();
            var end = Environment.TickCount64 + 120_000;
            while (!p.WaitForExit(200))
            {
                // (a small package may unpack to a huge one)
                var isTooLarge = new DirectoryInfo(temp).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) > 2 * MaxPackage;
                if (!isTooLarge && Environment.TickCount64 < end && !stop.IsCancellationRequested) continue;
                p.Kill();
                // (until then it keeps the package open)
                p.WaitForExit();
                stop.ThrowIfCancellationRequested();
                throw new UserException(isTooLarge ? TooLarge(NameOf(kind)) : Texts.F("{0} could not be unpacked in time.", NameOf(kind)));
            }
            p.WaitForExit();
            // (it also ends so after a mere warning: whether all is there is looked at below)
            if (p.ExitCode != 0) ErrorLog.Note(new IOException($"tar {p.ExitCode}: {said}"), "Unpacking " + NameOf(kind));
        }
        catch (System.ComponentModel.Win32Exception e) { throw new UserException(Texts.T("Windows cannot unpack this package (tar.exe is missing)."), e); }
        File.Delete(package);
        // (tar says little about why; a file that a virus scanner took away is missing just the same)
        if (Of(kind).Needed.Any(f => !File.Exists(Path.Combine(temp, f))))
            throw new UserException(Texts.F("{0} could not be unpacked completely. Either antivirus software has blocked a file, or this version of Windows cannot read the archive.", NameOf(kind)));
    }

    private static string TooLarge(string name) => Texts.F("{0} is far larger than expected. The download was thrown away.", name);

    /// <summary>What is in there, without another copy of it.</summary>
    private static ReadOnlySpan<byte> All(MemoryStream data) => data.GetBuffer().AsSpan(0, (int)data.Length);

    /// <summary>What a package says about its size need not be true.</summary>
    private static void CopyLimited(Stream from, Stream to, string name)
    {
        var buffer = new byte[81920];
        for (var all = 0L; from.Read(buffer) is > 0 and var n;)
        {
            if ((all += n) > MaxPackage) throw new UserException(TooLarge(name));
            to.Write(buffer, 0, n);
        }
    }

    private static void Unpack(ComponentKind kind, Release release, IReadOnlyList<(string Name, MemoryStream Data)> packages, string temp, CancellationToken stop)
    {
        foreach (var (name, data) in packages) Unpack(kind, name, data, release.Parts is null ? "" : Path.GetFileNameWithoutExtension(name) + "/", temp, stop);
        if (Of(kind).Needed.FirstOrDefault(m => !File.Exists(Path.Combine(temp, m))) is { } missing)
            throw new UserException(Texts.F("The package {0} lacks {1}.", release.AssetName, missing));
        File.WriteAllText(Path.Combine(temp, "release.json"), JsonSerializer.Serialize(release));
    }

    /// <param name="folder">Goes before the names in the package, where several have the same.</param>
    private static void Unpack(ComponentKind kind, string package, MemoryStream data, string folder, string temp, CancellationToken stop)
    {
        if (kind is ComponentKind.DxWnd or ComponentKind.SpecialK) UnpackWithTar(kind, data, temp, stop);
        else if (IsTar(package))
        {
            foreach (var (name, content) in ReadTar(package, data, n => Wanted(kind, n) is not null))
                if (Wanted(kind, name) is { } to) WriteTo(Path.Combine(temp, to), content);
        }
        else if (!package.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) Guard(package, () => File.WriteAllBytes(Path.Combine(temp, Of(kind).Needed[0]), All(data)));
        else
        {
            using var zip = OpenZip(data);
            foreach (var e in zip.Entries)
            {
                if (Wanted(kind, folder + e.FullName) is not { } rel) continue;
                var to = Path.Combine(temp, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                Extract(e, to);
            }
        }
    }

    private static bool IsTar(string name) => name.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);

    /// <summary>The files in a .tar.gz package, which is how DXVK comes.</summary>
    private static List<(string Name, byte[] Content)> ReadTar(string package, MemoryStream data, Func<string, bool> wanted)
    {
        var files = new List<(string, byte[])>();
        try
        {
            using var tar = new TarReader(new GZipStream(data, CompressionMode.Decompress, leaveOpen: true));
            for (var all = 0L; tar.GetNextEntry() is { } e;)
            {
                if (e.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
                // (a small package may unpack to a huge one)
                if ((all += e.Length) > MaxPackage) throw new InvalidDataException(package);
                if (!wanted(e.Name)) continue;
                var content = new MemoryStream();
                e.DataStream?.CopyTo(content);
                files.Add((e.Name, content.ToArray()));
            }
        }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException or FormatException) { throw new UserException(Texts.F("{0} is damaged.", package), e); }
        return files;
    }

    private static void WriteTo(string file, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Guard(Path.GetFileName(file), () => File.WriteAllBytes(file, content));
    }

    /// <summary>DSOAL's package holds nothing but another one, with the files in it.</summary>
    private static ZipArchive OpenZip(MemoryStream data)
    {
        var zip = new ZipArchive(data, ZipArchiveMode.Read);
        if (zip.Entries is not [var only] || !IsPackage(only.Name) || only.Length > MaxPackage) return zip;
        var inner = new MemoryStream();
        using (zip)
        using (var s = only.Open()) CopyLimited(s, inner, only.Name);
        return new ZipArchive(inner, ZipArchiveMode.Read);
    }

    /// <summary>Puts the folder in its place. A virus scanner often still reads new files, so this is patient.</summary>
    private static async Task MoveAsync(ComponentKind kind, string temp, string target, CancellationToken stop)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        for (var tries = 1; ; tries++)
        {
            // (somebody else was faster)
            if (IsComplete(kind, target)) return;
            try
            {
                if (Directory.Exists(target)) Directory.Delete(target, true);
                Directory.Move(temp, target);
                return;
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && tries < 20) { await Task.Delay(250, stop); }
        }
    }

    /// <summary>
    /// reAL's winmm.dll is fetched only when a game is to have it. Few games need it, and Microsoft Defender has
    /// reported this file as malware for a while (3.2.2: "Wacatac.H!ml", a guess by its machine learning), so it is not
    /// put on a disk unasked. Where the virus scanner takes it away, it stays away.
    /// </summary>
    public async Task EnsureWinmmAsync(CancellationToken stop = default)
    {
        var dir = Need(ComponentKind.Real);
        var file = Path.Combine(dir, "winmm.dll");
        if (IsWinmm(file)) return;
        var release = JsonSerializer.Deserialize<Release>(await File.ReadAllTextAsync(Path.Combine(dir, "release.json"), stop))!;
        if (!await TakeWinmmAsync(release, file, stop))
        {
            if (release.Url.Length == 0) throw new UserException(Texts.F("reAL was taken from {0}, and its winmm.dll is not there (any more). Please take reAL over again, or download it.", release.Source!));
            if (release.Sha256 is null) throw Unverified(release);
            using var data = await FetchAsync(release.Url, release.AssetName, release.Sha256, null, stop);
            ExtractWinmm(data, file);
        }
        if (FileMarks.RealVersion(file) is null) throw Blocked("winmm.dll", null);
    }

    private static void ExtractWinmm(MemoryStream package, string to)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read);
        Extract(zip.Entries.FirstOrDefault(e => e.Name.Equals("winmm.dll", StringComparison.OrdinalIgnoreCase)) ?? throw new UserException(Texts.T("This reAL package contains no winmm.dll.")), to);
    }

    public async Task EnsureExtraAsync(ExtraKind kind, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        if (ExtraFiles(kind).All(File.Exists)) return;
        var x = Extra.Of(kind);
        using var data = await FetchAsync(x.Url, x.PackageName, x.Sha256, progress, stop);
        Unpack(kind, data);
    }

    private void Unpack(ExtraKind kind, MemoryStream data)
    {
        using var zip = new ZipArchive(data, ZipArchiveMode.Read);
        Directory.CreateDirectory(ExtraDir(kind));
        foreach (var f in ExtraFiles(kind))
            Extract(zip.Entries.First(e => e.Name.Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase)), f);
    }

    private static UserException Blocked(string file, Exception? inner) => new(
        Texts.F("Antivirus software has blocked {0}. WiReWrap does not work around that: without this file, what it is for cannot be set up.", file), inner);

    /// <summary>Whole or not at all: what is there counts as complete.</summary>
    private static void Extract(ZipArchiveEntry e, string to) => Guard(e.Name, () =>
    {
        try
        {
            Installer.WriteWhole(to, s =>
            {
                using var from = e.Open();
                CopyLimited(from, s, e.Name);
            });
        }
        // (antivirus software may take the file away before it has its name)
        catch (FileNotFoundException x) { throw Blocked(e.Name, x); }
    });

    internal static void Guard(string name, Action write)
    {
        try
        {
            write();
        }
        // ERROR_VIRUS_INFECTED, ERROR_VIRUS_DELETED
        catch (IOException x) when ((x.HResult & 0xFFFF) is 225 or 226)
        {
            throw Blocked(name, x);
        }
    }

    private const string DsoalVersion = "DSOAL-Version.txt";

    /// <summary>Where a file of the package goes, or null if it is not needed.</summary>
    internal static string? Wanted(ComponentKind kind, string entry)
    {
        var parts = entry.Split('/', '\\');
        // (nothing that would lead out of the folder: "..", or a drive)
        if (parts[^1].Length == 0 || parts.Any(p => p == ".." || p.Contains(':'))) return null;
        // (the control panel stays out: virus scanners take it for malware time and again, and the settings are shown here)
        if (kind == ComponentKind.DgVoodoo)
            return parts is ["MS", "x86" or "x64", _] or ["3Dfx", "x86", _] or ["dgVoodoo.conf"] ? Path.Combine(parts) : null;
        if (kind == ComponentKind.DxWrapper)
            return parts is ["Stub", "ddraw.dll" or "d3d8.dll" or "d3d9.dll"] or ["dxwrapper.dll" or "dxwrapper.ini" or "License.txt"] ? Path.Combine(parts) : null;
        if (kind is ComponentKind.DxWnd or ComponentKind.DInputTo8 or ComponentKind.SpecialK or ComponentKind.DDrawCompat)
            return Of(kind).Needed.FirstOrDefault(n => n.Equals(string.Join('\\', parts), StringComparison.OrdinalIgnoreCase));
        // (some packages of GD3D11 begin in the folder System, with Data beside it; its tools for making pictures are not needed to play)
        if (kind == ComponentKind.Gd3d11)
            return Path.GetExtension(parts[^1]).ToLowerInvariant() is ".exe" or ".bat" or ".cmd" or ".ps1" ? null : parts is ["System", ..] ? Path.Combine([.. parts.Skip(1)]) : parts is ["Data", _] or ["GD3D11", _, ..] or [_] ? Path.Combine(parts) : null;
        if (kind == ComponentKind.AltRenderer) return parts is ["System", _] or [_] ? parts[^1] : null;
        if (kind == ComponentKind.UnrealRenderers)
            return parts is [_, _] && Path.GetExtension(parts[1]).ToLowerInvariant() is ".dll" or ".int" || parts.Length == 3 && parts[1].Equals("d3d10drv", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(parts[2]).ToLowerInvariant() is ".fx" or ".fxh" ? Path.Combine(parts) : null;
        // (D2GL's ddraw.dll is for a game started without the switch for Glide, and does harm to version 1.14d)
        if (kind is ComponentKind.D2dx or ComponentKind.D2gl)
            return parts is [_] && parts[0].ToLowerInvariant() is "glide3x.dll" or "d2fps.dll" or "d2fps.ini" or "d2gl.mpq" || parts[^1].Contains("LICENSE", StringComparison.OrdinalIgnoreCase) || parts is ["licenses" or "docs", ..] ? Path.Combine(parts) : null;
        if (parts.Length < 2) return null;
        // (not the modules for single games: some take away protection, one opens ports in the router; nor the settings, which name the author's server)
        if (kind == ComponentKind.XLiveLessNess)
            return parts is [_, "xlive.dll" or "LICENSE.md"] or [_, "XLiveLessNess", "profile", "defaults", _] ? Path.Combine([.. parts.Skip(1)]) : null;
        var rel = string.Join('/', parts.Skip(1));
        if (kind == ComponentKind.Real)
            return rel is "dsound.dll" or "LICENSE" or "LICENSE-HRTF" or "LICENSE-libmysofa" or "README.md" or "reAL.ini.example" ? rel
                : rel == "tools/listen.exe" ? "listen.exe" : null;
        if (kind == ComponentKind.Dsoal)
            return parts is [_, "Win32" or "Win64", "dsound.dll" or "dsoal-aldrv.dll"] || parts is [_, "Documentation", var doc] && (doc.Contains("License") || doc == DsoalVersion) ? Path.Combine([.. parts.Skip(1)]) : null;
        if (kind == ComponentKind.Xidi)
            return parts is [_, "Win32" or "x64", _] or [_, "LICENSE"] && !parts[^1].Contains("HookModule") ? Path.Combine([.. parts.Skip(1)]) : null;
        if (kind == ComponentKind.Dxvk) return parts is [_, "x32" or "x64", "d3d8.dll" or "d3d9.dll"] ? Path.Combine([.. parts.Skip(1)]) : null;
        return rel switch
        {
            "bin/Win32/soft_oal.dll" => @"Win32\soft_oal.dll",
            "bin/Win64/soft_oal.dll" => @"Win64\soft_oal.dll",
            "COPYING" or "LICENSE-pffft" or "readme.txt" => rel,
            _ => rel.StartsWith("presets/") && parts.Length == 3 ? Path.Combine("presets", parts[^1]) : null,
        };
    }

    /// <summary>Microsoft's setup of a part. Its signature is checked before it is run.</summary>
    /// <returns>Null for what needs none.</returns>
    public async Task<byte[]?> FetchSetupAsync(OldPart part, Bits bits, IProgress<double>? progress = null, CancellationToken stop = default) =>
        OldParts.Url(part, bits) is { } url ? (await FetchAsync(url, OldParts.NameOf(part), null, progress, stop)).ToArray() : null;

    private async Task<MemoryStream> FetchAsync(string url, string name, string? sha256, IProgress<double>? progress, CancellationToken stop)
    {
        using var r = await SendAsync(url, stop);
        var size = r.Content.Headers.ContentLength ?? 0;
        var data = new MemoryStream((int)Math.Clamp(size, 0, MaxPackage));
        // (the client's own time limit ends with the first answer)
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        try
        {
            await using var s = await r.Content.ReadAsStreamAsync(stop);
            var buffer = new byte[81920];
            while (true)
            {
                limit.CancelAfter(Patience);
                var n = await s.ReadAsync(buffer, limit.Token);
                if (n == 0) break;
                if (data.Length + n > MaxPackage) throw new UserException(TooLarge(name));
                data.Write(buffer, 0, n);
                if (size > 0) progress?.Report((double)data.Length / size);
            }
        }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested) { throw NoAnswer(HostOf(url), e); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw NotReached(HostOf(url), e); }
        data.Position = 0;
        if (sha256 is { } want && !Installer.Hash(data).Equals(want, StringComparison.OrdinalIgnoreCase))
            throw new UserException(Texts.F("The checksum of {0} is wrong. The download was thrown away.", name));
        data.Position = 0;
        return data;
    }

    private static string HostOf(string url) => new Uri(url).Host is var h && h.EndsWith("github.com", StringComparison.OrdinalIgnoreCase) ? "GitHub" : h;
    private static UserException NotReached(string host, Exception e) => new(Texts.F("{0} cannot be reached. Please check the internet connection.", host), e);
    private static UserException NoAnswer(string host, Exception e) => new(Texts.F("{0} does not answer.", host), e);

    /// <param name="whole">Waits for the whole answer, not only for its beginning.</param>
    private async Task<HttpResponseMessage> SendAsync(string url, CancellationToken stop, bool whole = false)
    {
        HttpResponseMessage r;
        var host = HostOf(url);
        try { r = await _http.GetAsync(url, whole ? HttpCompletionOption.ResponseContentRead : HttpCompletionOption.ResponseHeadersRead, stop); }
        catch (HttpRequestException e) { throw NotReached(host, e); }
        catch (TaskCanceledException e) when (!stop.IsCancellationRequested) { throw NoAnswer(host, e); }
        if (r.IsSuccessStatusCode) return r;
        r.Dispose();
        var isLimit = host == "GitHub" && r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests;
        throw new UserException(isLimit
            ? Texts.T("GitHub takes no more requests at the moment. Please try again in an hour.")
            : Texts.F("{0} reports an error ({1}).", host, (int)r.StatusCode), new HttpRequestException($"Status {(int)r.StatusCode}", null, r.StatusCode)) { IsLimit = isLimit };
    }

    internal sealed record SfAnswer([property: JsonPropertyName("release")] SfRelease? Release);

    internal sealed record SfRelease(
        [property: JsonPropertyName("filename")] string File, [property: JsonPropertyName("url")] string Url,
        [property: JsonPropertyName("sha256sum")] string? Sha256, [property: JsonPropertyName("date")] string? Date);

    internal sealed record GlRelease(
        [property: JsonPropertyName("tag_name")] string? Tag, [property: JsonPropertyName("released_at")] DateTimeOffset Published, [property: JsonPropertyName("description")] string? Text);

    internal sealed record GhRelease(
        [property: JsonPropertyName("tag_name")] string Tag, [property: JsonPropertyName("html_url")] string Page,
        [property: JsonPropertyName("published_at")] DateTimeOffset Published, [property: JsonPropertyName("body")] string? Body,
        [property: JsonPropertyName("assets")] GhAsset[] Assets)
    {
        [JsonPropertyName("prerelease")] public bool IsPrerelease { get; init; }
    }

    internal sealed record GhAsset(
        [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("browser_download_url")] string Url,
        [property: JsonPropertyName("digest")] string? Digest)
    {
        [JsonPropertyName("created_at")] public DateTimeOffset Created { get; init; }
    }
}

/// <summary>Compares "1.25.2" and "1.9" by their numbers, and DSOAL's "r699" by its one.</summary>
public sealed class VersionComparer : IComparer<string?>
{
    public static readonly VersionComparer Instance = new();

    /// <summary>A beta version comes before the finished one of the same number.</summary>
    public int Compare(string? a, string? b)
    {
        string[] x = (a ?? "").Split("-beta"), y = (b ?? "").Split("-beta");
        return CompareNumbers(x[0], y[0]) is not 0 and var c ? c
            : x.Length != y.Length ? y.Length.CompareTo(x.Length)
            : x.Length > 1 ? CompareNumbers(x[1], y[1]) : 0;
    }

    private static int CompareNumbers(string a, string b)
    {
        int[] x = Numbers(a), y = Numbers(b);
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            var c = (i < x.Length ? x[i] : 0).CompareTo(i < y.Length ? y[i] : 0);
            if (c != 0) return c;
        }
        return 0;
    }

    private static int[] Numbers(string v) =>
        [.. v.Split('.', '-').Select(p => int.TryParse(p.TrimStart('r', 'v'), out var n) ? n : 0)];
}
