namespace WiReWrap.Core;

/// <summary>What one listens with, as the settings both projects need for it.</summary>
public sealed record Profile(string Id, string Title, string Help, IReadOnlyDictionary<string, string> Real, IReadOnlyDictionary<string, string> Alsoft)
{
    private static readonly ComponentKind[] Kinds = [ComponentKind.Real, ComponentKind.OpenAlSoft];
    private static readonly string[] RealKeys = ["speakers", "hrtf"], AlsoftKeys = ["channels", "stereo-mode", "stereo-encoding", "cf_level"];

    public static IReadOnlyList<Profile> All { get; } =
    [
        new("auto", "Automatic", "Follows the speaker setup in Windows. The standard of both projects.", new Dictionary<string, string>(), new Dictionary<string, string>()),
        new("headphones", "Headphones", "3D sound with directions all around, also above and below (HRTF).",
            new Dictionary<string, string> { ["speakers"] = "headphones", ["hrtf"] = "builtin" },
            new Dictionary<string, string> { ["channels"] = "stereo", ["stereo-mode"] = "headphones", ["stereo-encoding"] = "hrtf" }),
        new("stereo", "Two speakers", "Plain stereo without HRTF.",
            new Dictionary<string, string> { ["speakers"] = "stereo", ["hrtf"] = "off" },
            new Dictionary<string, string> { ["channels"] = "stereo", ["stereo-mode"] = "speakers", ["stereo-encoding"] = "basic" }),
        new("5.1", "5.1 surround", "Six channels, for speakers set up like that in Windows.",
            new Dictionary<string, string> { ["speakers"] = "5.1", ["hrtf"] = "off" }, new Dictionary<string, string> { ["channels"] = "surround51" }),
        new("7.1", "7.1 surround", "Eight channels, for speakers set up like that in Windows.",
            new Dictionary<string, string> { ["speakers"] = "7.1", ["hrtf"] = "off" }, new Dictionary<string, string> { ["channels"] = "surround71" }),
    ];

    private static IEnumerable<Option> Options(ComponentKind kind) => kind == ComponentKind.Real
        ? RealOptions.All.Where(o => RealKeys.Contains(o.Key)) : AlsoftOptions.All.Where(o => o.Section == "general" && AlsoftKeys.Contains(o.Key));

    private IReadOnlyDictionary<string, string> Values(ComponentKind kind) => kind == ComponentKind.Real ? Real : Alsoft;

    /// <summary>Sets the profile for all games. Other settings, and those of single games, stay.</summary>
    public void Apply(AppPaths paths)
    {
        // (both are read before one is written, and what is written goes back if the other cannot be)
        var files = Kinds.Select(k => OptionFile.Global(k, paths)).ToList();
        foreach (var file in files)
            foreach (var o in Options(file.Kind)) file.Set(o, Values(file.Kind).GetValueOrDefault(o.Key));
        Rollback.Guard(files.Select(f => f.Path), [], () => files.ForEach(f => f.Save()));
    }

    /// <summary>The profile the settings for all games amount to, or null for a mixture of one's own.</summary>
    public static Profile? Detect(AppPaths paths)
    {
        var files = Kinds.Select(k => OptionFile.Global(k, paths)).ToList();
        return All.FirstOrDefault(p => files.All(f => Options(f.Kind).All(o =>
            (f.Get(o) ?? o.Default).Equals(p.Values(f.Kind).GetValueOrDefault(o.Key, o.Default), StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>Whether a game has a value of its own for something the profiles set. What cannot be read at the moment says nothing.</summary>
    public static bool IsOverridden(string exe)
    {
        try { return Kinds.Any(k => OptionFile.ForGame(k, exe) is var f && Options(k).Any(o => f.Get(o) is not null)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Note(e, "Reading the settings of a game");
            return false;
        }
    }
}
