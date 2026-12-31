using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class RollbackTests
{
    private const string Real = "reAL_winmm_bind reAL-version:3.2.2\0", Al = "OpenAL Soft 1.1 ALSOFT 1.25.2\0";

    /// <summary>All that is in a folder: names, contents, dates and marks.</summary>
    private static string[] Look(string dir) => [.. Directory.GetFileSystemEntries(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f =>
        Directory.Exists(f) ? f : $"{f} {Installer.Hash(File.ReadAllBytes(f))} {File.GetLastWriteTimeUtc(f):O} {File.GetAttributes(f).ToString().Replace(" ", "")}")];

    private static (string Exe, InstallRequest Full, InstallRequest Other, InstallRequest Nothing) Game(TempDir t)
    {
        var exe = t.Pe(@"g\game.exe");
        // (Gothic with Union, so that the folder Autorun is made as well)
        t.Pe(@"g\vdfs32g.dll");
        File.WriteAllText(t[@"g\Union.patch"], "");
        t.Pe(@"g\OpenAL32.dll", text: "own OpenAL");
        t.Pe(@"g\dsound.dll", text: "own sound");
        t.Pe(@"g\dinput.dll", text: "a mod");
        File.SetAttributes(t[@"g\dsound.dll"], FileAttributes.ReadOnly);
        File.SetLastWriteTimeUtc(t[@"g\OpenAL32.dll"], new DateTime(2003, 4, 5, 6, 7, 8, DateTimeKind.Utc));
        SourceFile ds = SourceFile.Of(t.Pe("dsound.dll", text: Real)), al = SourceFile.Of(t.Pe("soft_oal.dll", text: Al));
        WrapperFile Wrapper(string name, Engines e) => new(name, SourceFile.Of(t.Pe("w-" + name, text: "wrapper " + name)), e, "1");
        return (exe, new InstallRequest(exe, ds, null, al) { Wrappers = [Wrapper("dinput.dll", Engines.DInputTo8)], Marks = Engines.OneCore },
            new InstallRequest(exe, null, null, al) { Wrappers = [Wrapper("ddraw.dll", Engines.DgDirectDraw)] }, new InstallRequest(exe, null, null, null));
    }

    [Fact]
    public void WhateverFileIsInTheWayAGameIsChangedAsAWholeOrNotAtAll()
    {
        using var t = new TempDir();
        var (_, full, other, nothing) = Game(t);
        var original = Look(t["g"]);
        var last = nothing;
        foreach (var step in new[] { full, other, full, nothing })
        {
            var (before, failed) = (Look(t["g"]), 0);
            foreach (var file in Directory.GetFiles(t["g"], "*", SearchOption.AllDirectories))
            {
                var done = true;
                using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                    try { Elevation.Install(step); }
                    catch (UserException) { done = false; }
                if (done)
                {
                    // (that one was not in the way)
                    Elevation.Install(last);
                    before = Look(t["g"]);
                    continue;
                }
                failed++;
                var now = Look(t["g"]);
                Assert.True(before.SequenceEqual(now), $"{Path.GetFileName(file)} in use:\n{string.Join('\n', before.Except(now))}\nnow\n{string.Join('\n', now.Except(before))}");
            }
            Assert.True(failed > 1);
            Elevation.Install(step);
            last = step;
        }
        Assert.Equal(original.Select(Name), Look(t["g"]).Select(Name));
        Assert.True(new FileInfo(t[@"g\dsound.dll"]).IsReadOnly);
        File.SetAttributes(t[@"g\dsound.dll"], FileAttributes.Normal);

        // (Windows marks what has been moved for the next backup, and a changed program has another date)
        static string Name(string line) => string.Join(' ', line.Split(' ')[..^2].DefaultIfEmpty(line));
    }

    [Fact]
    public void AFileThatIsTakenForAMomentIsWaitedFor()
    {
        using var t = new TempDir();
        var (_, full, _, _) = Game(t);
        Elevation.Install(full);
        for (var tries = 1; ; tries++)
        {
            // (as a virus scanner does; a thread of its own, since those of the pool may all be busy with other tests)
            var scanner = new FileStream(t[@"g\WiReWrap.json"], FileMode.Open, FileAccess.Read, FileShare.Read);
            var held = System.Diagnostics.Stopwatch.StartNew();
            var end = new Thread(() =>
            {
                Thread.Sleep(40);
                scanner.Dispose();
                held.Stop();
            });
            end.Start();
            Exception? trouble = null;
            try { Elevation.Install(full with { Marks = 0 }); }
            catch (Exception e) { trouble = e; }
            end.Join();
            if (trouble is null) break;
            // (on a busy computer it can take longer than anybody waits: that says nothing)
            Assert.True(held.ElapsedMilliseconds > 100 && tries < 10, $"{held.ElapsedMilliseconds} ms: {trouble}");
        }
        Assert.Equal(Engines.None, Installer.GetState(full.Exe).Engines & Engines.Marks);
    }

    [Fact]
    public void WhatWasSetAsideEarlierSurvivesAFailure()
    {
        using var t = new TempDir();
        var (_, full, _, _) = Game(t);
        Elevation.Install(full);
        // an update has put a DLL of the game in the place of ours
        t.Pe(@"g\dinput.dll", text: "newer mod");
        var before = Look(t["g"]);
        using (new FileStream(full.Exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<UserException>(() => Elevation.Install(full with { Marks = Engines.LargeAddress }));
        Assert.Equal(before, Look(t["g"]));
    }

    [Fact]
    public void SettingsGoBackWithTheFiles()
    {
        using var t = new TempDir();
        var (exe, full, _, _) = Game(t);
        File.WriteAllText(t[@"g\game.ini"], "[A]\r\nx=1\r\n");
        File.WriteAllText(t[@"g\reAL.ini"], "[a]\r\n");
        var before = Look(t["g"]);
        FixEdit[] edits = [new(FixStyle.Ini, t[@"g\game.ini"], "A", "x", "2"), new(FixStyle.Ini, t[@"g\game.ini"], "A", "new", "3")];
        using (new FileStream(t[@"g\reAL.ini"], FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<UserException>(() => Elevation.Install(full, [OptionFile.ForGame(ComponentKind.Real, exe)], null, edits));
        Assert.Equal(before, Look(t["g"]));
        File.SetAttributes(t[@"g\dsound.dll"], FileAttributes.Normal);
    }
}
