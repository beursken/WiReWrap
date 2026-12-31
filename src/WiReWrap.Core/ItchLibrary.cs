using System.Runtime.InteropServices;

namespace WiReWrap.Core;

/// <summary>Reads the games of the itch app from its database, with the SQLite that Windows has itself.</summary>
internal static class ItchLibrary
{
    private const int ReadOnly = 1, Row = 100, Done = 101;

    // (what is installed is called a cave there; the verdict is what the app itself has found out about the programs)
    private const string Query = "SELECT g.title, c.custom_install_folder, l.path, c.install_folder_name, g.classification, c.verdict FROM caves c "
        + "LEFT JOIN install_locations l ON l.id = c.install_location_id LEFT JOIN games g ON g.id = c.game_id";

    internal static IReadOnlyList<Candidate> Read(string database)
    {
        var found = new List<Candidate>();
        if (!File.Exists(database)) return found;
        var error = sqlite3_open_v2(database, out var db, ReadOnly, 0);
        try
        {
            if (error != 0) throw new IOException($"The database of itch cannot be opened (SQLite {error}).");
            // (the app may be writing)
            _ = sqlite3_busy_timeout(db, 2000);
            if ((error = sqlite3_prepare_v2(db, Query, -1, out var rows, 0)) != 0) throw new IOException($"The database of itch cannot be read (SQLite {error}).");
            try
            {
                while ((error = sqlite3_step(rows)) == Row)
                {
                    string Text(int column) => Marshal.PtrToStringUTF8(sqlite3_column_text(rows, column)) ?? "";
                    if (Text(4) is "assets" or "game_mod" or "physical_game" or "soundtrack" or "book" or "comic") continue;
                    var folder = Text(1) is { Length: > 0 } own ? own : Text(2).Length > 0 && Text(3).Length > 0 ? Path.Combine(Text(2), Text(3)) : null;
                    if (folder is not null) found.Add(new(Text(0), folder, "itch.io", StartPrograms.OfItch(Text(5))));
                }
                if (error != Done) ErrorLog.Note(new IOException($"The database of itch cannot be read to its end (SQLite {error})."), "Looking for games");
            }
            finally { _ = sqlite3_finalize(rows); }
        }
        finally { _ = sqlite3_close(db); }
        return found;
    }

    private const string Dll = "winsqlite3.dll";
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out nint db, int flags, nint vfs);
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int sqlite3_busy_timeout(nint db, int milliseconds);
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int sqlite3_prepare_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out nint rows, nint rest);
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int sqlite3_step(nint rows);
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern nint sqlite3_column_text(nint rows, int column);
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int sqlite3_finalize(nint rows);
    [DllImport(Dll), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int sqlite3_close(nint db);
}
