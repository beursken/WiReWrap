using System.Diagnostics.Eventing.Reader;

namespace WiReWrap.Core;

/// <summary>What Windows has noted about a program that crashed.</summary>
/// <param name="Module">The file in whose code it happened.</param>
/// <param name="Code">Windows' number for the kind of crash, in hexadecimal.</param>
public sealed record Crash(string Program, string Module, string Code, DateTime When)
{
    public string Name => Path.GetFileName(Module);
    public bool IsInProgram => Module.Equals(Program, StringComparison.OrdinalIgnoreCase);
    public bool IsInDriver => Module.Contains(@"\DriverStore\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The last crash of a program in this folder, or null.</summary>
    public static Crash? Last(string folder, DateTime since)
    {
        var query = new EventLogQuery("Application", PathType.LogName,
            $"*[System[Provider[@Name='Application Error'] and EventID=1000 and TimeCreated[@SystemTime>='{since.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.fffZ}']]]") { ReverseDirection = true };
        try
        {
            using var log = new EventLogReader(query);
            while (log.ReadEvent() is { } e)
                using (e)
                    if (Of([.. e.Properties.Select(p => p.Value)], e.TimeCreated ?? since, folder) is { } crash) return crash;
        }
        // (without it, the rest of what is known about the last run is still worth showing)
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException) { ErrorLog.Note(e, "Reading the crashes"); }
        return null;
    }

    internal static Crash? Of(IReadOnlyList<object?> values, DateTime when, string folder)
    {
        const int Code = 6, Program = 10, Module = 11;
        return values.Count > Module && values[Program] is string program && values[Module] is string { Length: > 0 } module && GameScanner.IsIn(program, folder)
            ? new Crash(program, module, $"{values[Code]}", when) : null;
    }
}
