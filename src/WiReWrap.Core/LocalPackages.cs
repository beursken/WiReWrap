using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>
/// Files of a project that the user already has. They lie unpacked in a folder of WiReWrap's own until they are kept or
/// this is disposed of.
/// </summary>
/// <param name="Source">The package, or the folder in which the files were found.</param>
/// <param name="Sha256">The checksum of the package; a folder has none.</param>
/// <param name="Version">What the files themselves say, or null.</param>
public sealed record LocalPackage(ComponentKind Kind, string Source, string? Sha256, string? Version, string Folder) : IDisposable
{
    public void Dispose() => ErrorLog.TryDelete(Folder);
}

/// <summary>What became of the look for a package in the project's releases.</summary>
/// <param name="Release">The release it belongs to, unchanged, or null.</param>
/// <param name="IsChanged">The project names another checksum for this version.</param>
public sealed record Origin(Release? Release, bool IsChanged = false);

public sealed partial class ComponentStore
{
    private const long MaxPackage = 256 << 20;

    [GeneratedRegex(@"\d+([._]\d+)+")] private static partial Regex VersionNumber();

    public static bool IsPackage(string file) => Path.GetExtension(file).ToLowerInvariant() is ".zip" or ".rar" or ".7z" || IsTar(file);

    /// <summary>
    /// Finds the projects in a package, or in a folder that holds packages or unpacked files. They are told by what is
    /// in them, so names do not matter. An addition is known by its checksum and is kept at once. A package in a folder
    /// that cannot be opened does not keep the others from being taken.
    /// </summary>
    public async Task<(IReadOnlyList<LocalPackage> Packages, IReadOnlyList<ExtraKind> Extras, IReadOnlyList<Exception> Failed)> OpenAsync(string path, CancellationToken stop = default)
    {
        var (packages, extras, failed) = (new List<LocalPackage>(), new List<ExtraKind>(), new List<Exception>());
        try
        {
            if (!Directory.Exists(path)) await OpenFileAsync(path);
            else
            {
                foreach (var file in Directory.EnumerateFiles(path).Where(f => IsPackage(f) && IsKnown(Path.GetFileName(f))))
                    try { await OpenFileAsync(file); }
                    catch (Exception e) when (e is UserException or IOException or UnauthorizedAccessException) { failed.Add(e); }
                // (not the whole disk: the unpacked files lie where the user points to, or a little below)
                var files = Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6 })
                    .Select(f => { stop.ThrowIfCancellationRequested(); return Path.GetRelativePath(path, f).Replace('\\', '/'); }).ToList();
                foreach (var (kind, top, found) in Find(files, stop))
                    Add(kind, Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(path, top))), null, temp => CopyAll(found, temp, (from, to) => Guard(Path.GetFileName(to), () => File.Copy(Path.Combine(path, from), to))));
            }
            return (packages, extras, failed);
        }
        catch
        {
            foreach (var p in packages) p.Dispose();
            throw;
        }

        async Task OpenFileAsync(string file)
        {
            var name = Path.GetFileName(file);
            if (new FileInfo(file).Length > MaxPackage) return;
            using var data = Stream(await File.ReadAllBytesAsync(file, stop));
            var sha = Installer.Hash(data);
            data.Position = 0;
            if (Extra.WithChecksum(sha) is { } extra)
            {
                Unpack(extra, data);
                extras.Add(extra);
            }
            else if (Path.GetExtension(name).Equals(".rar", StringComparison.OrdinalIgnoreCase)) Add(ComponentKind.DxWnd, file, sha, temp => UnpackWithTar(ComponentKind.DxWnd, data, temp, stop));
            else if (Path.GetExtension(name).Equals(".7z", StringComparison.OrdinalIgnoreCase)) Add(ComponentKind.SpecialK, file, sha, temp => UnpackWithTar(ComponentKind.SpecialK, data, temp, stop));
            else if (Of(ComponentKind.DInputTo8).IsAsset(name)) Add(ComponentKind.DInputTo8, file, sha, temp => Guard(name, () => File.WriteAllBytes(Path.Combine(temp, name), All(data))));
            else if (IsTar(name))
            {
                var entries = ReadTar(name, data, _ => true).GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.First().Content);
                foreach (var (kind, _, found) in Find([.. entries.Keys], stop))
                    Add(kind, file, sha, temp => CopyAll(found, temp, (from, to) => WriteTo(to, entries[from])));
            }
            else if (IsPackage(name))
            {
                try
                {
                    using var zip = OpenZip(data);
                    var entries = zip.Entries.GroupBy(e => e.FullName.Replace('\\', '/')).ToDictionary(g => g.Key, g => g.First());
                    foreach (var (kind, _, found) in Find([.. entries.Keys], stop))
                        if (found.Sum(f => entries[f.From].Length) <= MaxPackage) Add(kind, file, sha, temp => CopyAll(found, temp, (from, to) => Extract(entries[from], to)));
                }
                catch (InvalidDataException e) { throw new UserException(Texts.F("{0} is damaged or no ZIP file.", name), e); }
            }
        }

        void Add(ComponentKind kind, string source, string? sha, Action<string> unpack)
        {
            stop.ThrowIfCancellationRequested();
            var temp = NewFolder();
            var isTaken = false;
            try
            {
                unpack(temp);
                if (!Recognise(kind, temp, Path.GetFileName(source), out var version)) return;
                packages.Add(new LocalPackage(kind, source, sha, version, temp));
                isTaken = true;
            }
            finally { if (!isTaken) ErrorLog.TryDelete(temp); }
        }
    }

    private static MemoryStream Stream(byte[] data) => new(data, 0, data.Length, false, publiclyVisible: true);

    private static bool IsKnown(string name) => Extra.IsPackageName(name) || Enum.GetValues<ComponentKind>().Any(k => k != ComponentKind.UnrealRenderers && Of(k).IsAsset(name));

    private static void CopyAll(IEnumerable<(string From, string To)> files, string folder, Action<string, string> copy)
    {
        foreach (var (from, to) in files)
        {
            var target = Path.Combine(folder, to);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            copy(from, target);
        }
    }

    /// <summary>The projects among these files, with the folder each begins in and where its files go.</summary>
    internal static IEnumerable<(ComponentKind Kind, string Top, IReadOnlyList<(string From, string To)> Files)> Find(IReadOnlyList<string> entries, CancellationToken stop = default)
    {
        // (the renderers for Unreal come as one package for each game, which alone would not be complete)
        foreach (var kind in Enum.GetValues<ComponentKind>().Where(k => k != ComponentKind.UnrealRenderers))
        {
            var needed = Of(kind).Needed;
            var tops = new HashSet<string>();
            foreach (var e in entries.Where(e => e.EndsWith(Path.GetFileName(needed[0]), StringComparison.OrdinalIgnoreCase)))
            {
                stop.ThrowIfCancellationRequested();
                var at = 0;
                do
                {
                    if (needed[0].Equals(Place(kind, e[at..]), StringComparison.OrdinalIgnoreCase)) tops.Add(e[..at]);
                    at = e.IndexOf('/', at) + 1;
                } while (at > 0);
            }
            // (DSOAL's package has the same files twice, once with settings for headphones)
            // (the renderers for Gothic are found from the folder System as well as from the one around it)
            foreach (var top in tops.Where(t => !t.EndsWith("+HRTF/", StringComparison.Ordinal) && !(t.EndsWith("System/", StringComparison.Ordinal) && tops.Contains(t[..^"System/".Length]))))
            {
                stop.ThrowIfCancellationRequested();
                var files = entries.Where(e => e.StartsWith(top, StringComparison.Ordinal)).Select(e => (From: e, To: Place(kind, e[top.Length..])!)).Where(f => f.To is not null).DistinctBy(f => f.To, StringComparer.OrdinalIgnoreCase).ToList();
                if (needed.All(n => files.Any(f => f.To.Equals(n, StringComparison.OrdinalIgnoreCase)))) yield return (kind, top, files);
            }
        }
    }

    /// <summary>The same as <see cref="Wanted"/> for a path that begins inside the folder some packages have around their files.</summary>
    private static string? Place(ComponentKind kind, string path) =>
        Wanted(kind, kind is ComponentKind.Real or ComponentKind.Dsoal or ComponentKind.OpenAlSoft or ComponentKind.Xidi or ComponentKind.Dxvk or ComponentKind.XLiveLessNess ? "top/" + path : path);

    /// <summary>Whether the files are the project's by what they say about themselves. Many a DLL has the name of one of Windows.</summary>
    private static bool Recognise(ComponentKind kind, string folder, string name, out string? version)
    {
        var file = Path.Combine(folder, Of(kind).Needed[0]);
        var info = FileVersionInfo.GetVersionInfo(file);
        var text = kind switch
        {
            ComponentKind.Real => FileMarks.RealVersion(file),
            ComponentKind.OpenAlSoft => FileMarks.OpenAlSoftVersion(file),
            // (the version number is that of the file it was made from)
            ComponentKind.Dsoal when info.FileDescription == "Wine DirectSound" => Path.Combine(folder, "Documentation", DsoalVersion) is var about && File.Exists(about) ? File.ReadAllText(about) : name,
            // (its version number is that of the DirectX file it replaces)
            ComponentKind.DgVoodoo when info.ProductName == "dgVoodoo" => info.FileDescription,
            ComponentKind.DInputTo8 when info.ProductName?.StartsWith("DirectInput1-7 to 8", StringComparison.Ordinal) == true => info.FileVersion,
            ComponentKind.Xidi when info.ProductName == "Xidi" => info.FileVersion,
            ComponentKind.DxWrapper when info.FileDescription?.StartsWith("Wraps or hooks DirectX", StringComparison.Ordinal) == true => info.FileVersion,
            // (its version number is that of Windows' own file; the package bears the right one)
            ComponentKind.Dxvk when info.ProductName == "DXVK" => "",
            ComponentKind.SpecialK when info.ProductName == "Special K" => info.FileVersion,
            ComponentKind.XLiveLessNess when info.ProductName == "XLiveLessNess" => info.FileVersion,
            // (both say nothing about themselves, but nothing else comes with these files)
            ComponentKind.Gd3d11 or ComponentKind.AltRenderer => "",
            ComponentKind.D2dx when info.ProductName == "D2DX" => info.FileVersion,
            ComponentKind.D2gl when info.ProductName == "D2GL" => info.FileVersion,
            ComponentKind.DDrawCompat when info.ProductName == "DDrawCompat" => info.FileVersion,
            // (says nothing about itself, but nothing else comes with these files)
            ComponentKind.DxWnd => "",
            _ => null,
        };
        version = kind == ComponentKind.Dsoal ? DsoalBuild().Match(text ?? "") is { Success: true } build ? build.Value : null
            : VersionIn(text) ?? (DxWndRar().IsMatch(name) ? DxWndVersion(name) : VersionIn(name));
        return text is not null;
    }

    private static string? VersionIn(string? text) => VersionNumber().Match(text ?? "") is { Success: true } m ? m.Value.Replace('_', '.') : null;

    /// <summary>Looks for the package in the project's releases, older ones too. GitHub names checksums since mid-2025.</summary>
    public async Task<Origin> FindOriginAsync(LocalPackage package, CancellationToken stop = default)
    {
        if (package.Sha256 is not { } sha) return new(null);
        var releases = package.Kind == ComponentKind.DxWnd ? [await GetLatestAsync(package.Kind, stop)] : await OffersAsync(package.Kind, stop);
        // (more than a hundred versions for testing may have come since)
        if (package.Kind == ComponentKind.Gd3d11 && releases.Count == 0) releases = [await GetLatestAsync(package.Kind, stop)];
        return releases.Find(r => sha.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) is { } own ? new(own)
            : new(null, IsChanged: releases.Exists(r => r.Sha256 is not null && r.Version == package.Version));
    }

    /// <summary>Keeps the files as if they had been downloaded.</summary>
    /// <param name="release">The release they belong to, or null if that is not known.</param>
    public async Task KeepAsync(LocalPackage package, Release? release, CancellationToken stop = default)
    {
        release ??= new Release(package.Version ?? throw new UserException(Texts.F("It cannot be told which version of {0} this is.", NameOf(package.Kind))), Path.GetFileName(package.Source), "", package.Sha256, default, "", "");
        await File.WriteAllTextAsync(Path.Combine(package.Folder, "release.json"), JsonSerializer.Serialize(release with { Source = package.Source }), stop);
        await MoveAsync(package.Kind, package.Folder, Path.Combine(Root(package.Kind), release.Version), stop);
    }

    /// <summary>reAL's winmm.dll from where the user had the package, if it is still there.</summary>
    private static async Task<bool> TakeWinmmAsync(Release release, string to, CancellationToken stop)
    {
        if (release.Source is not { } source) return false;
        if (Path.Combine(source, "winmm.dll") is var unpacked && File.Exists(unpacked))
        {
            if (FileMarks.RealVersion(unpacked) is null) return false;
            Guard("winmm.dll", () => File.Copy(unpacked, to, true));
            return true;
        }
        if (!File.Exists(source)) return false;
        using var data = new MemoryStream(await File.ReadAllBytesAsync(source, stop));
        if (!Installer.Hash(data).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
        data.Position = 0;
        ExtractWinmm(data, to);
        return true;
    }
}
