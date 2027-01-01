using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>What the last log of a wrapper for graphics or controllers shows. Nothing is made of lines that are not known for certain.</summary>
/// <param name="LacksVulkan">DXVK has found no graphics card or driver that it can use.</param>
public sealed partial record WrapperCheck(ComponentKind Kind, DateTime When, bool LacksVulkan)
{
    /// <summary>These write a log at every start without being asked to, so that one may be waited for.</summary>
    private static readonly ComponentKind[] Always = [ComponentKind.Dxvk, ComponentKind.DDrawCompat, ComponentKind.SpecialK, ComponentKind.Gd3d11];
    private static readonly ComponentKind[] Others = [ComponentKind.DxWrapper, ComponentKind.DInputTo8, ComponentKind.Xidi, ComponentKind.DxWnd];

    public static Engines AlwaysLogged { get; } = Always.Aggregate(Engines.None, (all, k) => all | Wrappers.EnginesOf(k));

    /// <summary>The wrappers of a game that can be told about, each with what its newest log shows, or null where there is none.</summary>
    public static IEnumerable<(ComponentKind Kind, WrapperCheck? Check)> All(string exe, Engines engines, IReadOnlyList<GameLog> logs) =>
        from kind in Always.Concat(Others)
        where (engines & Wrappers.EnginesOf(kind)) != 0
        let log = logs.Where(l => l.Source == kind).MaxBy(l => l.When)
        where log is not null || Always.Contains(kind) && !IsTurnedOff(kind, exe)
        select (kind, log is null ? null : new WrapperCheck(kind, log.When, kind == ComponentKind.Dxvk && GameLogs.Lines(log.File)?.Any(NoVulkan().IsMatch) == true));

    private static bool IsTurnedOff(ComponentKind kind, string exe)
    {
        try { return kind == ComponentKind.DDrawCompat && OptionFile.ForGame(kind, exe).Get(DDrawCompatOptions.LogLevel) == "none"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    [GeneratedRegex("^(err|warn): .*(No adapters found|Failed to load vulkan-1 library)", RegexOptions.CultureInvariant)]
    private static partial Regex NoVulkan();
}
