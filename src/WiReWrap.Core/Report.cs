using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>
/// A text file for bug reports. It is only written, never sent. It is in English, whatever the language of the
/// program, and names no folders, no user and no computer.
/// </summary>
public static partial class Report
{
    /// <summary>The game the report is about.</summary>
    public sealed record Game(string Title, string Exe, GameAnalysis Analysis)
    {
        public IReadOnlyList<AppliedFix> Fixes { get; init; } = [];
        /// <summary>The line of Windows with its compatibility settings for the user.</summary>
        public string? Compatibility { get; init; }
    }

    private static readonly string[] SoundFiles = ["dsound.dll", "winmm.dll", "OpenAL32.dll", "DefOpenAL32.dll", "soft_oal.dll"];

    public static string Create(AppPaths paths, ComponentStore store, string version, Game? game)
    {
        var t = new StringBuilder();
        void Head(string s) => t.Append("\n## ").AppendLine(s);
        void Line(string name, object? value) => t.AppendLine($"{name}: {(value is null or "" ? "-" : value)}");

        t.AppendLine("# WiReWrap report");
        Line("WiReWrap", version);
        Line("Windows", $"{Environment.OSVersion.Version} {RuntimeInformation.OSArchitecture}");
        Line(".NET", Environment.Version);
        Line("Visual C++ runtime", $"x86 {VcRuntime.Version(Bits.X86) ?? "missing"}, x64 {VcRuntime.Version(Bits.X64) ?? "missing"}");

        // (without the names of the devices: many bear that of their owner)
        var pc = Computer.Read();
        Line("Graphics", string.Join(", ", pc.Cards.Select(c => $"{c.Name} ({c.Driver})")));
        Line("Direct3D", pc.Direct3D);
        Line("Vulkan", $"x86 {pc.Vulkan(Bits.X86)?.ToString() ?? "-"}, x64 {pc.Vulkan(Bits.X64)?.ToString() ?? "-"}");
        Line("Screens", string.Join(", ", pc.Screens.Select(s => FormattableString.Invariant($"{s.Width}x{s.Height} {s.Hertz:0} Hz{(s.HdrOn ? " HDR" : s.CanHdr ? " HDR off" : "")}"))));
        Line("Sound", pc.Sound is { } o ? $"{o.Channels} channels, {o.Rate} Hz{(o.IsHeadphones ? ", headphones" : "")}{(o.Encoding is { } e ? $", {e}" : "")}" : null);

        Head("Downloaded");
        foreach (var k in Enum.GetValues<ComponentKind>()) Line(ComponentStore.NameOf(k), store.InstalledVersion(k));

        foreach (var k in OptionFile.Kinds.Where(OptionFile.HasGlobal)) Options(() => OptionFile.Global(k, paths), $"{ComponentStore.NameOf(k)}, all games");

        if (game is not null)
        {
            var (exe, a) = (game.Exe, game.Analysis);
            var dir = Path.GetDirectoryName(exe)!;
            var s = Installer.GetState(exe);
            Head("Game");
            Line("Title", game.Title);
            Line("Program", Path.GetFileName(exe));
            Line("Architecture", a.Bits);
            Line("Recognised", $"graphics {a.Graphics}, input {a.Input}, OpenGL {a.OpenGl}, newer {a.Newer}, DirectSound {a.DirectSound}, OpenAL {a.OpenAl}, EAX {a.Eax}, 4 GB {a.LargeAddress}, one core {a.OneCore}, protection {a.Protection ?? "-"}, emulator {a.Emulator ?? "-"}");
            Line("Recommended", a.Recommended);
            Line("Set up", s.Engines);
            Line("Last crash", Crash.Last(dir, DateTime.Now.AddDays(-7)) is { } c ? $"{c.Name}, {c.Code}, {c.When:yyyy-MM-dd HH:mm}" : null);
            if (s.Lost != Engines.None) Line("Gone or replaced", $"{s.Lost} ({s.LostFiles})");
            Line("Compatibility settings", game.Compatibility);
            Line("Folder can be written to", Installer.CanWrite(dir));

            if (game.Fixes.Count > 0) Head("Changed in the game's own settings");
            foreach (var f in game.Fixes) Line($"{f.Fix.Place} [{f.Fix.Section}] {f.Fix.Key}", $"{f.Before ?? "(not there)"} -> {f.Fix.Value}");

            Head("DLLs in the game's folder");
            foreach (var n in SoundFiles.Concat(Wrappers.FileNames).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (var f in new[] { n, n + ".reAL-backup", n + ".WiReWrap-backup" }.Select(x => Path.Combine(dir, x)).Where(File.Exists))
                    Line(Path.GetFileName(f), $"{VersionOf(f)}, {new FileInfo(f).Length} bytes, SHA-256 {(FileMarks.ReadAll(f) is { } b ? Installer.Hash(b)[..16] : "?")}");

            foreach (var k in OptionFile.Kinds.Where(k => File.Exists(OptionFile.PathOf(k, exe))))
                Options(() => OptionFile.ForGame(k, exe), $"{ComponentStore.NameOf(k)}, this game");

            // (of each project the newest; the game's own logs are its own business)
            foreach (var l in GameLogs.Find(paths, exe).Where(l => l.Source is not null).GroupBy(l => (l.Source, l.IsMusic)).Select(g => g.MaxBy(l => l.When)!))
                Log("Log of " + (l.IsMusic ? "reDM" : ComponentStore.NameOf(l.Source!.Value)), l.File, isReal: l.Source == ComponentKind.Real);
        }
        Log("Errors of WiReWrap", ErrorLog.FileOf(paths), first: 0);
        return Anonymize(t.ToString());

        void Options(Func<OptionFile> open, string title)
        {
            Head("Changed settings: " + title);
            OptionFile file;
            try { file = open(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                t.AppendLine("(cannot be read at the moment)");
                return;
            }
            foreach (var o in OptionFile.OptionsOf(file.Kind))
                if (file.Get(o) is { } v) Line(o.Key, v);
        }

        void Log(string title, string? file, int first = 200, bool isReal = false)
        {
            if (file is null || GameLogs.Lines(file) is not { } lines) return;
            if (isReal) lines = SoundLog.LastRun(string.Join('\n', lines)).Split('\n');
            Head($"{title} ({File.GetLastWriteTime(file):yyyy-MM-dd HH:mm})");
            foreach (var l in lines.Length <= first + 50 ? lines : [.. lines[..first], $"… {lines.Length - first - 50} lines left out …", .. lines[^50..]]) t.AppendLine(l);
        }
    }

    private static string VersionOf(string file)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(file);
            return $"{v.ProductName} {v.FileVersion}".Trim() is { Length: > 0 } s ? s : "no version";
        }
        catch (IOException) { return "no version"; }
    }

    private static string Anonymize(string text) => Anonymize(text,
        [Environment.UserName, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))], [Environment.MachineName, Environment.UserDomainName]);

    /// <summary>Leaves only the last part of every path, and puts a stand-in for names.</summary>
    internal static string Anonymize(string text, IEnumerable<string> users, IEnumerable<string> computers)
    {
        text = Network().Replace(Drive().Replace(text, @"…\"), @"…\");
        foreach (var (names, to) in new[] { (users, "<user>"), (computers, "<computer>") })
            foreach (var n in names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
                text = Regex.Replace(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(n)}(?![\p{{L}}\p{{N}}])", to, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return text;
    }

    [GeneratedRegex(@"(?<![A-Za-z])[A-Za-z]:[\\/]+(?:[^\\/:*?""<>|\r\n]+[\\/]+)*")] private static partial Regex Drive();
    [GeneratedRegex(@"(?<![\\/:…])\\\\[^\\/\s""]+[\\/]+(?:[^\\/:*?""<>|\r\n]+[\\/]+)*")] private static partial Regex Network();
}
