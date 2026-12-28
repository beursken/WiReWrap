using System.Runtime.InteropServices;
using System.Text;

namespace WiReWrap.Core;

/// <summary>
/// Lets the program run only once for each place its settings lie in: two would write over each other's. A second start
/// makes the first show itself.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    // (two of them: the thread pool may hold on to the signal for a moment longer, but the place has to be free at once)
    private readonly EventWaitHandle? _place, _signal;
    private readonly RegisteredWaitHandle? _wait;

    private SingleInstance(EventWaitHandle? place, EventWaitHandle? signal, Action onSecond)
    {
        (_place, _signal) = (place, signal);
        if (signal is not null) _wait = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => onSecond(), null, Timeout.Infinite, false);
    }

    /// <summary>Null if the program is running already; that one has been told.</summary>
    public static SingleInstance? TryTake(AppPaths paths, Action onSecond)
    {
        try
        {
            var name = @"Local\WiReWrap-" + Installer.Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(paths.DataDir).ToUpperInvariant()))[..16];
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-signal");
            var place = new EventWaitHandle(false, EventResetMode.ManualReset, name, out var isFirst);
            if (isFirst) return new SingleInstance(place, signal, onSecond);
            // (only the program that was just started may let another one come to the front)
            AllowSetForegroundWindow(-1);
            signal.Set();
            signal.Dispose();
            place.Dispose();
            return null;
        }
        // (the other runs with administrator's rights and cannot be told: better twice than not at all)
        catch (UnauthorizedAccessException) { return new SingleInstance(null, null, onSecond); }
    }

    public void Dispose()
    {
        _place?.Dispose();
        _wait?.Unregister(null);
        _signal?.Dispose();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool AllowSetForegroundWindow(int process);
}
