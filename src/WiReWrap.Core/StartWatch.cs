using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WiReWrap.Core;

/// <summary>Notices a game that ends right after its start.</summary>
public static class StartWatch
{
    public static readonly TimeSpan Early = TimeSpan.FromSeconds(15), Grace = TimeSpan.FromSeconds(8);

    /// <summary>
    /// How long the program ran if it ended early, or null if it went on. A launcher ends too, but then something else
    /// runs from the game's folder, at the latest after <paramref name="grace"/>.
    /// </summary>
    public static async Task<TimeSpan?> EndedEarlyAsync(Process program, string folder, TimeSpan early, TimeSpan grace)
    {
        var clock = Stopwatch.StartNew();
        using var limit = new CancellationTokenSource(early);
        try { await program.WaitForExitAsync(limit.Token); }
        catch (Exception e) when (e is OperationCanceledException or Win32Exception or InvalidOperationException) { return null; }
        var lasted = clock.Elapsed;
        for (var wait = Stopwatch.StartNew(); ; await Task.Delay(500))
        {
            if (await Task.Run(() => RunsFrom(folder))) return null;
            if (wait.Elapsed >= grace) return lasted;
        }
    }

    internal static bool RunsFrom(string folder)
    {
        folder = Path.GetFullPath(folder);
        // (a game may lie on a drive itself: what else runs from that drive is not the game)
        var isDrive = Path.GetDirectoryName(folder) is null;
        foreach (var p in Process.GetProcesses())
            using (p)
                if (FileOf(p.Id) is { } file && (isDrive ? folder.Equals(Path.GetDirectoryName(file), StringComparison.OrdinalIgnoreCase) : GameScanner.IsIn(file, folder))) return true;
        return false;
    }

    // (unlike Process.MainModule this also works for a game with administrator's rights)
    private static string? FileOf(int id)
    {
        var h = OpenProcess(0x1000, false, id);
        if (h == 0) return null;
        try
        {
            var name = new char[1024];
            var size = name.Length;
            return QueryFullProcessImageNameW(h, 0, name, ref size) ? new string(name, 0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref int size);
}
