using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>Says in the user's language what an error means. The texts of .NET are English and meant for programmers.</summary>
public static partial class Trouble
{
    /// <param name="log">Where the details stand, for trouble that is nobody's fault but the program's.</param>
    public static string TextOf(Exception e, string? log = null)
    {
        while (e is AggregateException { InnerException: { } inner }) e = inner;
        if (e is UserException) return e.Message;
        var text = CodeOf(e) switch
        {
            // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION, ERROR_USER_MAPPED_FILE
            32 or 33 or 1224 => Texts.T("Another program is using a file at the moment."),
            // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
            39 or 112 => Texts.T("There is no space left on the drive."),
            // ERROR_ACCESS_DENIED
            5 => Texts.T("Access was denied. Another program may be using the file, or antivirus software blocks it."),
            > 0 and var code => Texts.F("Windows reports: {0}", new Win32Exception(code).Message),
            _ when e is IOException => Texts.T("A file could not be read or written."),
            _ => log is null ? Texts.T("Something unexpected went wrong in WiReWrap.") : Texts.F("Something unexpected went wrong in WiReWrap. The details are in {0}.", log),
        };
        return FileIn().Match(e.Message) is { Success: true } m ? $"{text} ({m.Groups[1].Value})" : text;
    }

    /// <summary>What an elevated process hands back when it fails: never 0, and enough for the log.</summary>
    public static int ExitCodeOf(Exception e) => (e is UserException { InnerException: { } inner } ? inner : e).HResult is var code and not 0 ? code : 1;

    /// <summary>The other way round.</summary>
    internal static Exception? FromExitCode(int code) => Marshal.GetExceptionForHR(code);

    /// <summary>The number Windows has for it, or 0.</summary>
    private static int CodeOf(Exception e) => e switch
    {
        Win32Exception w => w.NativeErrorCode,
        UnauthorizedAccessException or SecurityException => 5,
        _ => (e.HResult & 0xFFFF0000) == 0x80070000 ? e.HResult & 0xFFFF : 0,
    };

    // (.NET puts the file it is about between single quotes; its name may have one as well: Baldur's Gate)
    [GeneratedRegex(@"'((?:[A-Za-z]:\\|\\\\).+)'")] private static partial Regex FileIn();
}
