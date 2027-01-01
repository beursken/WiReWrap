using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using WiReWrap.Core;
using WiReWrap.ViewModels;
using Xunit;
using Page = WiReWrap.ViewModels.Page;

namespace WiReWrap.Tests;

[Collection(UiCollection.Name)]
public class UiTests(Ui ui)
{
    private const string Before = "[A]\r\nx=1\r\ny=2\r\n";

    private static GameFix Ini(string key, string value) => new(FixStyle.Ini, @"{exe}\game.ini", "A", key, value);

    private static async Task<(GameViewModel Game, string File)> AddGameAsync(MainViewModel main, TempDir t)
    {
        var file = t[@"Game\game.ini"];
        var exe = t.Pe(@"Game\game.exe");
        File.WriteAllText(file, Before);
        await main.Games.AddAsync(exe);
        // (recommended for it, but nothing can be downloaded here)
        main.Games.Selected!.UseReal = false;
        return (main.Games.Selected, file);
    }

    private static async Task DoAsync(GameViewModel game, ICommand command)
    {
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        while (game.Job.IsRunning) await Task.Delay(10);
        await Ui.ShownAsync();
    }

    private static async Task SetAsync(GameViewModel game, GameFix fix, bool on)
    {
        if (on) await game.Fixes.PutAsync(null, fix);
        else game.Fixes.Rows.Single(r => r.Fix == fix).IsOn = false;
        await DoAsync(game, game.Apply);
        Assert.Equal(on, game.Fixes.Applied.Any(a => a.Fix == fix));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    public Task EveryPageShowsAndEverythingOnItHasAName(string language) => ui.RunAsync(async (main, window, t) =>
    {
        main.Language = main.Languages.First(l => l.Code == language);
        var (game, _) = await AddGameAsync(main, t);
        await game.Fixes.PutAsync(null, Ini("x", "5"));
        File.WriteAllText(t[@"Game\game.log"], "a line");
        await game.LookAsync();
        game.ShowLog.Execute(game.Logs[0]);
        foreach (var page in Enum.GetValues<Page>())
        {
            main.ShownPage = page;
            foreach (var part in page == Page.Games ? Enum.GetValues<GamePart>() : [default])
            {
                main.Games.Part = part;
                await Ui.ShownAsync();
                foreach (var x in Ui.All<Expander>(window)) x.IsExpanded = true;
                await Ui.ShownAsync();
                var controls = Ui.All<Control>(window).Where(c => c.IsVisible && c is ButtonBase or TextBox or ComboBox or ListBox or TabItem && (c.TemplatedParent is null or ContentPresenter)).ToList();
                Assert.NotEmpty(controls);
                // (the sign on a button is no name)
                Assert.All(controls, c => Assert.True(UIElementAutomationPeer.CreatePeerForElement(c).GetName().Any(char.IsLetterOrDigit), $"{page}, {part}: {c}"));
            }
        }
    });

    [Fact]
    public Task WhatDoesNotSuitIsHiddenAndWhatThisComputerLacksSaysWhy() => ui.RunAsync(async (main, window, t) =>
    {
        File.WriteAllBytes(t["old.exe"], TempDir.PeThatAsksFor("d3d9.dll", "dinput8.dll"));
        await main.Games.AddAsync(t["old.exe"]);
        var game = main.Games.Selected!;
        Assert.True(game.Offers["Dxvk"] is { IsShown: true, IsEnabled: true, HasWhy: false });
        Assert.False(game.Offers["DInputTo8"].IsShown);

        main.Computer.Use(SuitabilityTests.Modern with { Cards = [new("Old", "1", 0, null, null)], Sound = new("Two", 2, 48000, false), Screens = [new("", 1, 1, 60, false, false)] });
        Assert.True(game.Offers["Dxvk"] is { IsShown: true, IsEnabled: false, HasWhy: true });
        // (who cannot see the reason below the box hears it with the box)
        main.Games.Part = GamePart.SetUp;
        game.ShowWrappers = true;
        await Ui.ShownAsync();
        var dxvk = Ui.All<CheckBox>(window).Single(b => b.IsVisible && b.Content is string s && s.StartsWith("DXVK"));
        Assert.Equal((false, game.Offers["Dxvk"].Why), (dxvk.IsEnabled, AutomationProperties.GetHelpText(dxvk)));
        game.ShowAll = true;
        Assert.True(game.Offers["DInputTo8"] is { IsShown: true, IsEnabled: true, HasWhy: true });
        // (what is ticked can be unticked, whatever speaks against it)
        game.UseDInputTo8 = true;
        game.ShowAll = false;
        Assert.True(game.Offers["DInputTo8"] is { IsShown: true, IsEnabled: true });
        game.UseDInputTo8 = false;
        Assert.False(game.Offers["DInputTo8"].IsShown);

        var speakers = main.Real.Options.Single(o => o.Option.Key == "speakers");
        Assert.True(speakers is { IsPossible: true, HasLimit: true });
        Assert.DoesNotContain(speakers.Choices, c => c.Value == "7.1");
        speakers.Value = "7.1";
        Assert.Contains(speakers.Choices, c => c.Value == "7.1");
        Assert.Equal([true, true, true, false, false], main.Profiles.Profiles.Select(p => p.IsPossible));
        var hdr = main.SpecialK.Options.Single(o => o.Option == SpecialKOptions.Hdr);
        Assert.True(hdr is { IsPossible: false, HasLimit: true });
        main.Computer.Use(SuitabilityTests.Modern);
        Assert.True(hdr is { IsPossible: true, HasLimit: false });
        Assert.True(game.Offers["Dxvk"].IsEnabled);
    });

    [Fact]
    public Task ANoteStaysWhileItIsBeingWritten() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        await game.Fixes.PutAsync(null, Ini("x", "5"));
        main.Games.Part = GamePart.Settings;
        await Ui.ShownAsync();
        var note = Ui.All<TextBox>(window).Single(b => b.IsVisible && b.AcceptsReturn && !b.IsReadOnly);
        note.Text = "half a no";

        // (the program looks at the game after its start and when the user comes back)
        var row = game.Fixes.Rows[0];
        await game.LookAsync();
        Assert.Same(row, game.Fixes.Rows[0]);
        File.WriteAllText(file, Before.Replace("x=1", "x=3"));
        await game.LookAsync();
        await Ui.ShownAsync();
        Assert.Contains("3 → 5", game.Fixes.Rows[0].Details);
        Assert.Equal("half a no", note.Text);
        // (and when its window comes to the front)
        await game.RefreshAsync();
        await Ui.ShownAsync();
        Assert.Equal("half a no", note.Text);

        note.GetBindingExpression(TextBox.TextProperty).UpdateSource();
        Assert.Equal("half a no", game.Fixes.Note);
    });

    [Fact]
    public Task ANoteIsKeptWhenAnotherPartIsShown() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        main.Games.Part = GamePart.Settings;
        await Ui.ShownAsync();
        var note = Ui.All<TextBox>(window).Single(b => b.IsVisible && b.AcceptsReturn);
        note.Focus();
        note.Text = "a note";
        // (as with Ctrl+Tab: the field goes without having been left)
        main.Games.Part = GamePart.Logs;
        await Ui.ShownAsync();
        Assert.Equal("a note", game.Fixes.Note);
    });

    [Fact]
    public Task TheLastChangeCanBeUndone() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        var (five, six) = (Ini("x", "5"), Ini("x", "6"));
        game.UseOneCore = true;
        await DoAsync(game, game.Apply);
        await SetAsync(game, five, true);
        Assert.Contains("x=5", File.ReadAllText(file));

        // another value took its place: the one from before that comes back
        await SetAsync(game, six, true);
        Assert.Contains("x=6", File.ReadAllText(file));
        await DoAsync(game, game.Undo);
        Assert.Contains("x=5", File.ReadAllText(file));
        Assert.False(game.CanUndo);

        // a value was only put back: it is set again, and what stood there first is still known
        await SetAsync(game, five, false);
        Assert.Equal(Before, File.ReadAllText(file));
        await DoAsync(game, game.Undo);
        Assert.Contains("x=5", File.ReadAllText(file));
        Assert.True(game.State.Engines.HasFlag(Engines.OneCore));

        // a value together with something else; setting up once more and an attempt that fails change nothing about that
        game.UseOneCore = false;
        await SetAsync(game, five, false);
        Assert.False(game.IsInstalled);
        (game.UseReal, game.UseOneCore) = (false, true);
        await SetAsync(game, five, true);
        await game.ApplyAsync(game.State.Wanted);
        game.UseReal = true;
        await DoAsync(game, game.Apply);
        Assert.True(main.IsError);
        main.CloseMessage.Execute(null);
        await DoAsync(game, game.Undo);
        Assert.Equal(Before, File.ReadAllText(file));
        Assert.False(game.IsInstalled);
    });

    [Fact]
    public Task RestoringBringsBackFileAndProgram() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        var program = File.ReadAllBytes(game.Exe);
        game.UseOneCore = true;
        await SetAsync(game, Ini("new", "1"), true);
        Assert.NotEqual(program, File.ReadAllBytes(game.Exe));
        Assert.NotEqual(Before, File.ReadAllText(file));
        await DoAsync(game, game.Remove);
        Assert.Equal(Before, File.ReadAllText(file));
        Assert.Equal(program, File.ReadAllBytes(game.Exe));
        Assert.False(game.IsInstalled);
        Assert.Equal(["game.exe", "game.ini"], t.Names("Game"));
    });

    [Fact]
    public Task WhatIsTickedStaysAfterAFailedAttempt() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        await game.Fixes.PutAsync(null, Ini("x", "5"));
        (game.UseOneCore, game.UseLargeAddress) = (true, true);
        using (new FileStream(game.Exe, FileMode.Open, FileAccess.Read, FileShare.Read)) await DoAsync(game, game.Apply);
        Assert.True(main.IsError);
        main.CloseMessage.Execute(null);
        Assert.Equal((false, true, true, false), (game.IsInstalled, game.UseOneCore, game.UseLargeAddress, game.UseReal));
        Assert.True(game.Fixes.Rows.Single().IsOn);
        Assert.Equal(Before, File.ReadAllText(file));

        await DoAsync(game, game.Apply);
        Assert.True(game.IsInstalled);
        Assert.Contains("x=5", File.ReadAllText(file));
    });

    [Fact]
    public Task TheFilterHidesTheSelectedGameOnlyForAWhile() => ui.RunAsync(async (main, window, t) =>
    {
        var games = main.Games;
        await games.AddAsync(t.Pe(@"One\one.exe"));
        await games.AddAsync(t.Pe(@"Two\two.exe"));
        var two = games.Selected;
        bool SaysSo() => Ui.All<TextBlock>(window).Any(b => b.IsVisible && b.Text == "No game matches the filter.");
        async Task FilterAsync(string text)
        {
            games.Filter = text;
            await Ui.ShownAsync();
        }

        await FilterAsync("one");
        Assert.Null(games.Selected);
        Assert.False(SaysSo());
        await FilterAsync("none like it");
        Assert.True(SaysSo());
        await FilterAsync("");
        Assert.Same(two, games.Selected);
        Assert.False(SaysSo());

        // a game that is added is shown, whatever the filter says
        await FilterAsync("one");
        await games.AddAsync(t.Pe(@"Three\three.exe"));
        await Ui.ShownAsync();
        Assert.Equal(("", "three"), (games.Filter, games.Selected?.Title));
    });

    [Fact]
    public Task ANoteIsKeptWhenAGameComesIn() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        main.Games.Part = GamePart.Settings;
        await Ui.ShownAsync();
        Ui.All<TextBox>(window).Single(b => b.IsVisible && b.AcceptsReturn).Text = "a note";
        await main.Games.AddAsync(t.Pe(@"Other\other.exe"));
        await Ui.ShownAsync();
        Assert.Equal(("a note", ""), (game.Fixes.Note, main.Games.Selected!.Fixes.Note));
        Assert.NotSame(game, main.Games.Selected);
    });

    [Fact]
    public Task AProgramThatIsNoneIsNamed() => ui.RunAsync(async (main, window, t) =>
    {
        // (only its header is there)
        var (game, _) = await AddGameAsync(main, t);
        await DoAsync(game, game.Start);
        Assert.Contains("game.exe", main.Message);
        Assert.DoesNotContain("%1", main.Message);
        main.CloseMessage.Execute(null);
    });

    [Fact]
    public Task AGameThatIsStillBeingInstalledHasToWait() => ui.RunAsync(async (main, window, t) =>
    {
        // (without the mark of the store, such a file is the game's own affair)
        File.WriteAllText(t.Pe(@"Game\base\pak001.exe.download"), "");
        var (game, _) = await AddGameAsync(main, t);
        Assert.False(game.IsInstalling);
        var mark = t[@"Game\goggame-1.info"];
        File.WriteAllText(mark, "");
        await game.RefreshAsync();
        Assert.True(game.IsInstalling);
        foreach (var command in new[] { game.Start, game.Apply })
        {
            game.UseOneCore = true;
            await DoAsync(game, command);
            Assert.Contains("GOG Galaxy", main.Message);
            Assert.False(game.IsInstalled);
            main.CloseMessage.Execute(null);
        }
        t.Pe(@"Game\mss32.dll", text: "openal32.dll");
        File.Delete(t[@"Game\base\pak001.exe.download"]);
        await game.RefreshAsync();
        Assert.Equal((false, true), (game.IsInstalling, game.Analysis.OpenAl));
        await DoAsync(game, game.Apply);
        Assert.True(game.IsInstalled);
        // (a store may start on an update later on: the way back stays open)
        File.WriteAllText(mark + ".download", "");
        await DoAsync(game, game.Remove);
        Assert.False(game.IsInstalled);
    });

    [Fact]
    public Task TheWindowComesBackWhereItWas() => ui.RunAsync(async (main, window, t) =>
    {
        (window.Width, window.Height) = (1000, 640);
        await Ui.ShownAsync();
        // (it goes only once its place is written, and sets that anew then)
        var closed = new TaskCompletionSource();
        window.Closed += (_, _) => closed.SetResult();
        window.Close();
        await closed.Task;
        await main.WriteAsync(() => { });
        var place = AppSettings.Load(main.Paths).Window;
        Assert.NotNull(place);
        Assert.Equal(main.Settings.Window, place);

        // (Windows makes a window no larger than the screen, and that of a test machine may be small)
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(window).DpiScaleX;
        main.Settings.Window = new WindowPlace(40, 30, 40 + (int)((window.MinWidth + 20) * scale), 30 + (int)((window.MinHeight + 20) * scale), false);
        var again = new MainWindow { DataContext = main };
        try
        {
            new System.Windows.Interop.WindowInteropHelper(again).EnsureHandle();
            Assert.Equal(main.Settings.Window, Placement.Of(again));
            // no screen is there
            Placement.Set(again, new WindowPlace(90000, 90000, 91000, 90700, false));
            Assert.True(Placement.Of(again)!.Left < 90000);
        }
        finally { again.Close(); }
    });

    [Fact]
    public Task OneRemedyAfterTheOther() => ui.RunAsync(async (main, window, t) =>
    {
        var dir = Path.Combine(main.Paths.ComponentsDir, "dgVoodoo2", "2.0");
        foreach (var n in new[] { @"MS\x86\DDraw.dll", @"MS\x86\D3DImm.dll", @"MS\x86\D3D8.dll", @"MS\x86\D3D9.dll", @"MS\x64\D3D9.dll", @"3Dfx\x86\Glide2x.dll" }) t.Pe(Path.Combine(dir, n), text: "dgVoodoo");
        File.WriteAllText(Path.Combine(dir, "dgVoodoo.conf"), "[GeneralExt]\r\nFPSLimit = 0\r\n");
        File.WriteAllText(Path.Combine(dir, "release.json"), System.Text.Json.JsonSerializer.Serialize(new Release("2.0", "a.zip", "", null, default, "", "")));
        var exe = t.Pe(@"Fast\fast.exe", text: "d3d8.dll Direct3DCreate8");
        await main.Games.AddAsync(exe);
        var (game, original) = (main.Games.Selected!, File.ReadAllBytes(exe));
        while (game.Job.IsRunning) await Task.Delay(10);
        var problems = game.Problems;
        Assert.False(problems.IsShown);
        problems.Chosen = Problem.TooFast;
        await Ui.ShownAsync();
        Assert.True(problems is { CanTry: true, IsTrying: false });

        // the frame rate, with the wrapper that it needs and nothing that was only ticked
        await DoAsync(game, problems.Try);
        Assert.Equal(Engines.DgDirect3D8, game.State.Wanted);
        var conf = OptionFile.PathOf(ComponentKind.DgVoodoo, exe);
        Assert.Equal("60", OptionFile.ForGame(ComponentKind.DgVoodoo, exe).Get(DgVoodooOptions.FrameLimit));
        Assert.True(problems is { IsTrying: true, CanChoose: false, CanTry: false });
        // (the next start of WiReWrap still knows)
        await main.WriteAsync(() => { });
        Assert.Equal(Remedy.FrameLimit, AppSettings.Load(main.Paths).Searches[exe].Trial!.Remedy);

        await DoAsync(game, problems.HelpedNot);
        Assert.Equal(Engines.None, game.State.Wanted);
        Assert.False(File.Exists(conf));
        Assert.Equal([Remedy.FrameLimit], main.Settings.Searches[exe].Tried);

        await DoAsync(game, problems.Try);
        Assert.Equal(Engines.OneCore, game.State.Wanted);
        await DoAsync(game, problems.HelpedNot);
        Assert.Equal(original, File.ReadAllBytes(exe));
        Assert.True(problems is { IsAtEnd: true, CanTry: false });

        // a setting of Windows, kept this time
        problems.Chosen = Problem.SmallOrBlurred;
        problems.Try.Execute(null);
        while (!problems.HelpedNot.CanExecute(null)) await Task.Delay(10);
        Assert.Equal("~ HIGHDPIAWARE", main.CompatibilityStore.Read(exe));
        problems.HelpedNot.Execute(null);
        // (not before it is noted that this one did not help)
        Assert.False(problems.Try.CanExecute(null));
        while (!problems.Try.CanExecute(null)) await Task.Delay(10);
        Assert.Equal([Remedy.OwnPixels], main.Settings.Searches[exe].Tried);
        Assert.Null(main.CompatibilityStore.Read(exe));
        Assert.True(problems.CanTry);
        await DoAsync(game, problems.Try);
        problems.Helped.Execute(null);
        Assert.False(problems.IsShown);
        Assert.Equal(Engines.DgDirect3D8, game.State.Wanted);
        Assert.Empty(main.Settings.Searches);

        // once the user sets up something else, it is no longer being tried
        problems.Chosen = Problem.Crashes;
        await DoAsync(game, problems.Try);
        Assert.Equal(Engines.None, game.State.Wanted);
        Assert.True(problems.IsTrying);
        Assert.False(game.HasChanges);
        game.UseOneCore = true;
        await DoAsync(game, game.Apply);
        Assert.Equal(Engines.OneCore, game.State.Wanted);
        Assert.False(problems.IsTrying);
        Assert.True(problems.CanTry);
    });

    [Fact]
    public Task ACrashInAWrapperNamesIt() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t.Pe(@"Two\two.exe", text: "d3d9.dll");
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [new WrapperFile("d3d9.dll", SourceFile.Of(t.Pe(@"src\d3d9.dll", text: "dxvk")), Engines.Dxvk, "3.2.1")] });
        Crash? crash = null;
        var since = DateTime.MinValue;
        main.CrashIn = (_, s) => { since = s; return crash; };
        var game = new GameViewModel(main, new FoundGame("Two", t["Two"], exe, [exe], "Steam", null), null);
        main.Games.Games.Add(game);
        main.Games.Selected = game;
        await game.LookAsync();
        Assert.False(game.HasFailed);
        Assert.Equal(File.GetLastWriteTime(t[@"Two\WiReWrap.json"]), since);

        // in Windows' own code: told, but no wrapper is accused
        crash = new Crash(exe, @"C:\Windows\System32\x.dll", "c0000005", DateTime.Now);
        await game.LookAsync();
        Assert.False(game.HasFailed);
        Assert.Contains(game.Checks, c => c.IsWarning && c.Text.Contains("x.dll"));

        crash = crash with { Module = t[@"Two\d3d9.dll"] };
        await game.LookAsync();
        Assert.True(game is { HasFailed: true, CanTryWithout: true, OffersUndo: false, UseDxvk: true });
        Assert.Contains("DXVK", game.FailedText);
        main.Games.Part = GamePart.Logs;
        game.TryWithout.Execute(null);
        Assert.True(game is { UseDxvk: false, CanTryWithout: false, HasChanges: true });
        Assert.Equal(GamePart.SetUp, main.Games.Part);
        await DoAsync(game, game.Apply);
        Assert.False(game.HasFailed);
        Assert.False(File.Exists(t[@"Two\d3d9.dll"]));
    });

    [Fact]
    public Task ShortcutsOfItsOwn() => ui.RunAsync(async (main, window, t) =>
    {
        // the offer comes once, and never over the warning of a beta version
        var beta = new AppBuild("a/b", false, "1.0.0-beta.9", "");
        main.TellOfBeta(beta);
        Assert.False(main.OffersStartMenu);
        main.CloseMessage.Execute(null);
        main.TellOfBeta(beta);
        Assert.True(main.OffersStartMenu);
        main.AddToStartMenu.Execute(null);
        Assert.True(main.About.IsInStartMenu);
        Assert.False(main.OffersStartMenu);
        main.PageIndex = (int)Page.About;
        await Ui.ShownAsync();
        Ui.All<ToggleSwitch>(window).Single().IsChecked = false;
        Assert.False(main.About.IsInStartMenu);
        main.CloseMessage.Execute(null);
        main.TellOfBeta(beta);
        Assert.False(main.HasMessage);

        // a game that the list hides is shown before it is started
        var exe = t.Pe(@"One\one.exe");
        var game = new GameViewModel(main, new FoundGame("One", t["One"], exe, [exe], "Steam", null), null);
        main.Games.Games.Add(game);
        main.Games.Filter = "other";
        game.MakeShortcut.Execute(null);
        while (game.Job.IsRunning) await Task.Delay(10);
        Assert.Contains("One (WiReWrap)", main.Message);
        game.Exe = t.Pe(@"One\gone.exe");
        File.Delete(game.Exe);
        await main.Games.PlayAsync(exe);
        Assert.Same(game, main.Games.Selected);
        Assert.Equal(Page.Games, main.ShownPage);
        // (there is nothing to start here; the trouble is told a moment after the job has ended)
        while (!main.IsError) await Task.Delay(10);
        main.CloseMessage.Execute(null);
        await main.Games.PlayAsync(t["nowhere.exe"]);
        Assert.Contains("nowhere.exe", main.Message);
        main.CloseMessage.Execute(null);
    });

    [Fact]
    public Task AManyTimesLongerListOnlyMakesTheRowsInView() => ui.RunAsync(async (main, window, t) =>
    {
        for (var i = 0; i < 200; i++)
        {
            var exe = t[$@"G\{i:000}.exe"];
            main.Games.Games.Add(new GameViewModel(main, new FoundGame($"Game {i:000}", t["G"], exe, [exe], "Steam", null), null));
        }
        main.Games.Update();
        await Ui.ShownAsync();
        var list = Ui.All<ListBox>(window).Single(l => l.ItemsSource == main.Games.View);
        Assert.InRange(Ui.All<ListBoxItem>(list).Count(), 3, 60);
        // the game far below is shown, and stays chosen when the list is made anew
        var last = main.Games.Selected = main.Games.Games[150];
        list.ScrollIntoView(last);
        await Ui.ShownAsync();
        Assert.Contains(Ui.All<ListBoxItem>(list), i => i.Content == last);
        main.Games.Update();
        await Ui.ShownAsync();
        Assert.Same(last, main.Games.Selected);
        Assert.Contains(Ui.All<ListBoxItem>(list), i => i.Content == last);
    });

    [Fact]
    public Task WhatTheUserDecidesMeanwhileStays() => ui.RunAsync(async (main, window, t) =>
    {
        foreach (var n in new[] { "a", "b" })
        {
            await main.Games.AddAsync(t.Pe($@"{n}\{n}.exe"));
            while (main.Games.Selected!.Job.IsRunning) await Task.Delay(10);
        }
        var (a, b) = (main.Games.Games[0], main.Games.Games[1]);
        foreach (var g in new[] { a, b }) await g.ApplyAsync(Engines.OneCore);
        var all = main.Games.ApplyManyAsync([(a, Engines.LargeAddress), (b, Engines.LargeAddress)], new Job(main), n => $"{n} done");
        await Task.WhenAll(all, b.ApplyAsync(Engines.None));
        Assert.Equal((Engines.LargeAddress, Engines.None), (a.State.Wanted, b.State.Wanted));
        Assert.Contains("1 done", main.Message);
    });

    [Fact]
    public Task AGameStaysInTheListWithAnotherProgram() => ui.RunAsync(async (main, window, t) =>
    {
        var games = main.Games;
        string draw = t.Pe(@"Many\draw.exe", text: "ddraw.dll"), plain = t.Pe(@"Many\plain.exe"), sound = t.Pe(@"Many\sound.exe", text: "dsound.dll");
        var found = new FoundGame("Many", t["Many"], draw, [draw, plain, sound], "Steam", null) { Starter = plain };
        var game = new GameViewModel(main, found, null);
        games.Games.Add(game);
        games.Show = games.Choices.Single(c => c.Kind == GameFilter.Graphics);
        games.Selected = game;
        await Ui.ShownAsync();
        Assert.Contains("plain.exe", game.ProgramNote);
        var group = game.Group;
        async Task Choose(string exe)
        {
            game.Exe = exe;
            await Ui.ShownAsync();
            while (game.Job.IsRunning) await Task.Delay(10);
            await Ui.ShownAsync();
            Assert.Equal((exe, group), (game.Exe, game.Group));
            Assert.Same(game, games.Selected);
            Assert.True(games.View.Contains(game));
        }
        await Choose(plain);
        Assert.DoesNotContain("plain.exe", game.ProgramNote);
        await Choose(sound);
        await Choose(draw);

        // also after the next start of WiReWrap, and the other way round: what suits only the chosen program counts as well
        Assert.True(new GameViewModel(main, found, plain).IsShownFor(GameFilter.Graphics));
        Assert.True(new GameViewModel(main, found with { Exe = plain }, draw).IsShownFor(GameFilter.Graphics));
        // what no longer belongs to the kind goes with the next choice of a kind
        var other = new GameViewModel(main, found with { Exe = plain }, null);
        games.Games.Add(other);
        games.KeepInView(other);
        games.Update();
        Assert.True(games.View.Contains(other));
        games.Show = games.Choices.Single(c => c.Kind == GameFilter.SetUp);
        Assert.False(games.View.Contains(other));
    });

    [Fact]
    public Task TheListCanBeLimitedToAKindOfWrapper() => ui.RunAsync(async (main, window, t) =>
    {
        var games = main.Games;
        await games.AddAsync(t.Pe(@"Sound\sound.exe", text: "dsound.dll"));
        await games.AddAsync(t.Pe(@"Draw\draw.exe", text: "ddraw.dll"));
        var draw = games.Selected;
        void Limit(GameFilter kind) => games.Show = games.Choices.Single(c => c.Kind == kind);
        string[] Shown() => [.. games.View.Cast<GameViewModel>().Select(g => g.Title)];
        Assert.Equal([2, 0, 1, 1, 0, 0], games.Choices.Select(c => c.Count));

        Limit(GameFilter.Sound);
        await Ui.ShownAsync();
        Assert.Equal(["sound"], Shown());
        Assert.Null(games.Selected);
        Assert.Equal(GameFilter.Sound, main.Settings.Show);
        Limit(GameFilter.Graphics);
        await Ui.ShownAsync();
        Assert.Equal(["draw"], Shown());
        Assert.Same(draw, games.Selected);
        Assert.Contains("DDrawCompat", draw!.Caption);
        games.Filter = "sound";
        Assert.True(games.HasNoMatch);

        // a game that is added is shown, whatever is chosen
        await games.AddAsync(t.Pe(@"New\new.exe"));
        await Ui.ShownAsync();
        Assert.Equal((GameFilter.All, "", "new"), (games.Show.Kind, games.Filter, games.Selected?.Title));
        var box = Ui.All<ComboBox>(window).Single(b => b.ItemsSource == games.Choices);
        Assert.Equal(0, box.SelectedIndex);
        // (the texts of the lines change with the language, the choice stays)
        games.RefreshTexts();
        Assert.Equal(0, box.SelectedIndex);
    });

    [Fact]
    public Task KeysLeadToTheFilterAndOutOfIt() => ui.RunAsync(async (main, window, t) =>
    {
        await AddGameAsync(main, t);
        main.Games.Filter = "game";
        await Ui.ShownAsync();
        var box = Ui.All<TextBox>(window).Single(b => b.Name == "FilterBox");
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.Equal("", main.Games.Filter);
        await Ui.KeysFreeAsync();
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.F5) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.True(main.Games.Job.IsRunning);
        main.Games.Job.Cancel();
        while (main.Games.Job.IsRunning) await Task.Delay(10);
    });

    [Fact]
    public Task TroubleStaysInViewUntilItIsClosed() => ui.RunAsync((main, window, t) =>
    {
        main.Tell("done");
        main.Tell("broken", true);
        main.Tell("done as well");
        main.PageIndex = 1;
        Assert.Equal((true, "broken\ndone as well"), (main.IsError, main.Message));
        main.CloseMessage.Execute(null);
        Assert.False(main.HasMessage);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EaxIsTurnedOnTogetherWithTheFilesOrNothingIs() => ui.RunAsync(async (main, window, t) =>
    {
        var dir = Path.Combine(main.Paths.ComponentsDir, "reAL", "3.2.2");
        t.Pe("r.dll", text: "reAL_winmm_bind reAL-version:3.2.2\0");
        Directory.CreateDirectory(dir);
        File.Copy(t["r.dll"], Path.Combine(dir, "dsound.dll"));
        File.WriteAllText(Path.Combine(dir, "release.json"), System.Text.Json.JsonSerializer.Serialize(new Release("3.2.2", "a.zip", "", null, default, "", "")));
        const string Off = "[ALAudio.ALAudioSubsystem]\r\nUseEAX=False\r\nUse3DSound=False\r\n";
        var (game, file) = await AddGameAsync(main, t);
        File.WriteAllText(file, Off);
        (game.UseOpenAl, game.UseReal) = (false, true);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) await DoAsync(game, game.Apply);
        Assert.True(main.IsError);
        main.CloseMessage.Execute(null);
        Assert.Equal(["game.exe", "game.ini"], t.Names("Game"));
        Assert.Empty(main.Settings.EaxBefore);
        Assert.True(game.UseReal);

        await DoAsync(game, game.Apply);
        Assert.Equal(Off.Replace("False", "True"), File.ReadAllText(file));
        await DoAsync(game, game.Remove);
        Assert.Equal(Off, File.ReadAllText(file));
        Assert.Empty(main.Settings.EaxBefore);
    });

    [Fact]
    public Task SettingsThatAreNotSavedAreAskedForAtTheEnd() => ui.RunAsync(async (main, window, t) =>
    {
        await main.Real.Loading;
        var option = main.Real.Options.First(o => o.Option.Type == OptionType.Bool);
        option.IsOn = !option.IsOn;
        var asked = 0;
        bool? answer = null;
        main.AskOrBack = _ =>
        {
            asked++;
            return answer;
        };
        window.Close();
        await Ui.ShownAsync();
        Assert.Equal((1, true, true), (asked, window.IsVisible, main.Real.IsDirty));

        answer = true;
        window.Close();
        for (var i = 0; window.IsVisible && i < 200; i++) await Task.Delay(10);
        Assert.Equal((2, false, false), (asked, window.IsVisible, main.Real.IsDirty));
        Assert.True(File.Exists(main.Real.FilePath));
    });

    [Fact]
    public Task ANoteBeingWrittenIsKeptAtTheEnd() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        main.Games.Part = GamePart.Settings;
        await Ui.ShownAsync();
        var box = Ui.All<TextBox>(window).Single(b => b.Name == "Note");
        FocusManager.SetFocusedElement(window, box);
        box.Text = "half a sentence";
        Assert.Equal("", game.Fixes.Note);
        window.Close();
        Assert.Equal("half a sentence", game.Fixes.Note);
    });

    [Theory]
    [InlineData(null, 1, true)]
    [InlineData(false, 0, true)]
    [InlineData(true, 0, false)]
    public Task AGameThatIsSetUpDoesNotLeaveTheListUnasked(bool? answer, int games, bool isSetUp) => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        game.UseOneCore = true;
        await DoAsync(game, game.Apply);
        main.AskOrBack = _ => answer;
        await DoAsync(game, game.Forget);
        Assert.Equal((games, isSetUp), (main.Games.Games.Count, File.Exists(t[@"Game\WiReWrap.json"])));
    });

    [Fact]
    public Task AGameIsLookedAtWhenItsPageComesBack() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        await game.LookAsync();
        Assert.False(game.HasEaxSwitch);
        File.WriteAllText(file, "[ALAudio.ALAudioSubsystem]\r\nUseEAX=True\r\n");
        // (the timer comes every two seconds)
        await Task.Delay(2500);
        Assert.False(game.HasEaxSwitch);
        main.ShownPage = Page.Real;
        main.ShownPage = Page.Games;
        for (var i = 0; !game.HasEaxSwitch && i < 200; i++) await Task.Delay(10);
        Assert.True(game.EaxOn);
    });

    [Fact]
    public Task AGameIsLookedAtAgainAfterItsStart() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        // (a program that ends at once)
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), game.Exe, true);
        await DoAsync(game, game.Start);
        File.WriteAllText(file, "[ALAudio.ALAudioSubsystem]\r\nUseEAX=True\r\n");
        for (var i = 0; !game.HasEaxSwitch && i < 500; i++) await Task.Delay(10);
        Assert.True(game.HasEaxSwitch);
        // (its file cannot be deleted before the program has ended)
        for (var i = 0; StartWatch.RunsFrom(game.Folder) && i < 500; i++) await Task.Delay(10);
    });

    [Fact]
    public Task SettingsThatCannotBeSavedStayInView() => ui.RunAsync(async (main, window, t) =>
    {
        await AddGameAsync(main, t);
        main.ShownPage = Page.Real;
        await main.Real.Loading;
        await Ui.ShownAsync();
        var box = Ui.All<ComboBox>(window).Single(b => b.ItemsSource == main.Real.Scopes);
        var (all, one) = (main.Real.Scopes[0], main.Real.Scopes[1]);
        var flag = main.Real.Options.First(o => o.Option.Type == OptionType.Bool);
        var number = main.Real.Options.First(o => o.Option.Type == OptionType.Number);
        flag.IsOn = !flag.IsOn;
        number.Text = "abc";
        box.SelectedItem = one;
        await Ui.ShownAsync();
        Assert.Equal((all, all, true, true), (main.Real.Scope, box.SelectedItem, flag.IsSet, main.IsError));
        Assert.Contains(number.Title, main.Message);
        main.CloseMessage.Execute(null);

        number.Reset.Execute(null);
        box.SelectedItem = one;
        for (var i = 0; main.Real.Scope != one && i < 200; i++) await Task.Delay(10);
        await main.Real.Loading;
        Assert.Equal((one, false), (box.SelectedItem, main.Real.IsDirty));
        Assert.NotNull(OptionFile.Global(ComponentKind.Real, main.Paths).Get(flag.Option));
    });

    [Theory]
    [InlineData(new int[0], 2, new int[0])]
    [InlineData(new[] { 5 }, 3, new[] { 0 })]
    [InlineData(new[] { 3, 3 }, 2, new[] { 0, 1 })]
    [InlineData(new[] { 2, 2, 2, 9 }, 2, new[] { 0, 0, 0, 1 })]
    [InlineData(new[] { 20, 16, 17, 6, 4 }, 2, new[] { 0, 0, 1, 1, 1 })]
    [InlineData(new[] { 20, 16, 17, 6, 4 }, 3, new[] { 0, 1, 2, 2, 2 })]
    [InlineData(new[] { 1, 1, 1 }, 1, new[] { 0, 0, 0 })]
    public void TheColumnsAreAboutEquallyLong(int[] weights, int columns, int[] places)
    {
        var found = Columns.PlacesOf(weights, columns);
        int Longest(int[] p) => p.Zip(weights).GroupBy(x => x.First, x => x.Second).Select(g => g.Sum()).DefaultIfEmpty().Max();
        Assert.Equal(Longest(places), Longest(found));
        // (in their order, and none is skipped)
        Assert.True(found.Zip(found.Skip(1)).All(x => x.Second - x.First is 0 or 1) && found.FirstOrDefault() == 0);
    }

    [Fact]
    public Task OptionsStandInAsManyColumnsAsThereIsRoomFor() => ui.RunAsync(async (main, window, t) =>
    {
        window.Width = 1300;
        main.ShownPage = Page.Real;
        await main.Real.Loading;
        await Ui.ShownAsync();
        int Sides() => Ui.All<Columns>(window).First().Children.Cast<FrameworkElement>().Select(c => c.TranslatePoint(new Point(), window).X).Distinct().Count();
        Assert.Equal(2, Sides());
        window.Width = 800;
        await Ui.ShownAsync();
        Assert.Equal(1, Sides());
        // (Windows makes no window much wider than the screen, so what is in it is made smaller instead)
        window.Width = 900;
        ((FrameworkElement)window.Content).LayoutTransform = new System.Windows.Media.ScaleTransform(0.35, 0.35);
        await Ui.ShownAsync();
        Assert.Equal(3, Sides());
    });

    [Fact]
    public Task TheNamesOfThePagesGiveWayInANarrowWindow() => ui.RunAsync(async (main, window, t) =>
    {
        Assert.Equal((false, true), (window.IsNarrow, window.HasNames));
        window.Width = 860;
        await Ui.ShownAsync();
        Assert.Equal((true, true, false), (window.IsNarrow, window.IsCompact, window.HasNames));
        var button = Ui.All<Button>(window).First(b => b.IsVisible);
        Assert.Equal("Open navigation", System.Windows.Automation.AutomationProperties.GetName(button));
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal((false, true), (window.IsCompact, window.HasNames));
        // (once a page is chosen, its content needs the room again)
        main.ShownPage = Page.About;
        await Ui.ShownAsync();
        Assert.True(window.IsCompact);
        window.Width = 1200;
        await Ui.ShownAsync();
        Assert.Equal((false, false), (window.IsNarrow, window.IsCompact));
    });

    [Fact]
    public Task RareOptionsAreFoldedUpUnlessTheyAreSet() => ui.RunAsync(async (main, window, t) =>
    {
        await main.Real.Loading;
        var rare = main.Real.Options.First(o => o.Option.Advanced && o.Option.Type == OptionType.Bool);
        var group = main.Real.Groups.Single(g => g.Name == rare.Group);
        Assert.Contains(rare, group.More);
        rare.IsOn = !rare.IsOn;
        // (it does not move while it is being set)
        Assert.Equal((true, true), (group.More.Contains(rare), main.Real.CanShowOnlyChanged));
        main.Real.Save.Execute(null);
        for (var i = 0; main.Real.IsDirty && i < 200; i++) await Task.Delay(10);
        await main.Real.Loading;
        Assert.Equal((true, false), (group.Main.Contains(rare), group.More.Contains(rare)));

        // (some mean something for a single game only)
        Assert.DoesNotContain(main.Alsoft.Groups, g => g.Main.Concat(g.More).Any(o => o.Option.PerGameOnly));
        await AddGameAsync(main, t);
        main.Alsoft.Show(main.Games.Selected!);
        await main.Alsoft.Loading;
        Assert.Contains(main.Alsoft.Groups, g => g.Main.Any(o => o.Option.PerGameOnly));
    });

    [Fact]
    public Task WhatKeepsOptionsFromBeingSavedStaysInView() => ui.RunAsync(async (main, window, t) =>
    {
        main.ShownPage = Page.Alsoft;
        await main.Alsoft.Loading;
        await Ui.ShownAsync();
        var rare = main.Alsoft.Options.First(o => o.Option.Key == "dither-depth");
        var group = main.Alsoft.Groups.Single(g => g.More.Contains(rare));
        var expander = Ui.All<Expander>(window).Single(e => e.DataContext == group);
        expander.IsExpanded = true;
        rare.Text = "abc";
        expander.IsExpanded = false;
        await Ui.ShownAsync();
        Assert.Equal((true, true), (group.IsOpen, expander.IsExpanded));
        rare.Reset.Execute(null);
        expander.IsExpanded = false;
        await Ui.ShownAsync();
        Assert.Equal((false, false), (group.IsOpen, expander.IsExpanded));
    });

    [Fact]
    public Task ADefaultThatIsWrittenOutIsNoChange() => ui.RunAsync(async (main, window, t) =>
    {
        Profile.All.First(p => p.Id == "stereo").Apply(main.Paths);
        File.AppendAllText(main.Paths.AlsoftIni, "resampler=spline\r\n");
        main.Alsoft.Load();
        await main.Alsoft.Loading;
        var method = main.Alsoft.Options.First(o => o.Option.Key == "resampler");
        Assert.Equal((3, false, false), (main.Alsoft.Options.Count(o => o.IsSet), method.IsSet, main.Alsoft.IsDirty));
        // (for a game it can stand against the value for all games)
        var (game, _) = await AddGameAsync(main, t);
        File.WriteAllText(OptionFile.PathOf(ComponentKind.OpenAlSoft, game.Exe), "[general]\r\nresampler=spline\r\n");
        main.Alsoft.Show(game);
        await main.Alsoft.Loading;
        main.Alsoft.Load();
        await main.Alsoft.Loading;
        Assert.True(main.Alsoft.Options.First(o => o.Option.Key == "resampler").IsSet);
    });

    [Fact]
    public Task AGameListsItsWrappersWithWhatIsChanged() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        Assert.True(game.HasNoWrappers);
        // (as WiReWrap leaves it, without a download)
        Installer.Apply(new InstallRequest(game.Exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null));
        await game.RefreshAsync();
        Assert.Equal(("reAL", "As for all games"), (game.WrapperLines.Single().Name, game.WrapperLines[0].Changes));

        File.WriteAllText(OptionFile.PathOf(ComponentKind.Real, game.Exe), "[default]\r\nredm=true\r\nhrtf=C:\\Sounds\\head.sofa\r\nmidi=true\r\nlog=1\r\nmaxvoicecount=64\r\n");
        await game.LookAsync();
        Assert.Contains("head.sofa · ", game.WrapperLines[0].Changes);
        Assert.DoesNotContain("Sounds", game.WrapperLines[0].Changes);
        Assert.EndsWith(" · 1 more", game.WrapperLines[0].Changes);

        game.WrapperLines[0].Edit.Execute(null);
        await main.Real.Loading;
        Assert.Equal((Page.Real, game, 5), (main.ShownPage, main.Real.Scope?.Game, main.Real.Options.Count(o => o.IsSet)));
    });

    [Fact]
    public Task TheArrowKeysChangeAWholeNumber() => ui.RunAsync(async (main, window, t) =>
    {
        main.ShownPage = Page.Real;
        await main.Real.Loading;
        main.Real.Groups.Single(g => g.More.Any(o => o.Option.Key == "buffers")).IsOpen = true;
        await Ui.ShownAsync();
        var buffers = main.Real.Options.First(o => o.Option.Key == "buffers");
        var box = Ui.All<NumberBox>(window).First(b => b.DataContext == buffers);
        void Press(Key key) => box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Assert.Equal("4", box.Text);
        await Ui.KeysFreeAsync();
        Press(Key.Up);
        Assert.Equal(("5", "5"), (box.Text, buffers.Value));
        // (back at the default, nothing has to be saved)
        Press(Key.Down);
        Assert.Equal(("4", null, false), (box.Text, buffers.Value, main.Real.IsDirty));
        Press(Key.PageDown);
        Assert.Equal("2", box.Text);
        // (the button that empties a text field would lie below the two of this one)
        box.Focus();
        await Ui.ShownAsync();
        Assert.False(Ui.All<Button>(box).Single(b => b.Name == "DeleteButton").IsVisible);
        var plus = Ui.All<RepeatButton>(window).First(b => b.DataContext == buffers && AutomationProperties.GetName(b) == "Increase");
        plus.Command.Execute(plus.CommandParameter);
        Assert.Equal("3", box.Text);
    });

    [Fact]
    public Task AnEmptiedFieldStaysEmptyUntilItIsLeft() => ui.RunAsync(async (main, window, t) =>
    {
        await main.Alsoft.Loading;
        var rate = main.Alsoft.Options.First(o => o.Option.Key == "frequency");
        var usual = rate.Text;
        Assert.NotEqual("", usual);
        rate.Text = "";
        Assert.Equal(("", false), (rate.Text, rate.IsSet));
        rate.Text = "4";
        Assert.Equal("4", rate.Text);
        rate.Text = "";
        rate.EndTyping();
        Assert.Equal((usual, false), (rate.Text, main.Alsoft.IsDirty));
    });

    [Fact]
    public Task ADecoderOfThePackageOutlivesItsNextVersion() => ui.RunAsync((main, window, t) =>
    {
        var file = Path.Combine(main.Paths.ComponentsDir, "OpenAL Soft", "1.0", "presets", "square.ambdec");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        var kept = main.Alsoft.Lasting(file)!;
        Assert.False(GameScanner.IsIn(kept, main.Paths.ComponentsDir));
        Assert.Equal("x", File.ReadAllText(kept));
        Assert.Equal(t["own.ambdec"], main.Alsoft.Lasting(t["own.ambdec"]));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingWhileSeveralGamesAreChangedAsksAndFinishesTheOneInProgress() => ui.RunAsync(async (main, window, t) =>
    {
        var dll = new WrapperFile("dinput.dll", SourceFile.Of(t.Pe("dinput.dll")), Engines.DInputTo8, "1");
        foreach (var n in new[] { "One", "Two" })
        {
            var exe = t.Pe($@"{n}\{n}.exe");
            Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [dll] });
            await main.Games.AddAsync(exe);
        }
        using var gate = new ManualResetEventSlim();
        var held = main.WriteAsync(gate.Wait);
        var many = main.Games.ApplyManyAsync([.. main.Games.Games.Select(g => (g, Engines.None))], main.Games.Job, _ => "all done");
        var (asked, isClosed) = (0, false);
        window.Closed += (_, _) => isClosed = true;
        main.Ask = _ => asked++ > 0;
        window.Close();
        for (var i = 0; i < 100 && asked == 0; i++) await Task.Delay(20);
        Assert.Equal((1, false, true), (asked, isClosed, main.Games.IsChangingMany));
        window.Close();
        for (var i = 0; i < 100 && asked == 1; i++) await Task.Delay(20);
        gate.Set();
        await Task.WhenAll(held, many);
        for (var i = 0; i < 100 && !isClosed; i++) await Task.Delay(20);
        Assert.True(isClosed);
        Assert.Equal((false, true), (File.Exists(t[@"One\dinput.dll"]), File.Exists(t[@"Two\dinput.dll"])));
    });

    [Fact]
    public Task LogsThatGrowKeepTheirLines() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        File.WriteAllText(t[@"Game\own.log"], "one");
        await game.LookAsync();
        var line = Assert.Single(game.Logs);
        game.ShowLog.Execute(line);
        for (var i = 0; i < 100 && game.LogText != "one"; i++) await Task.Delay(20);
        File.WriteAllText(t[@"Game\own.log"], "one\ntwo");
        await game.LookAsync(isRepeat: true);
        Assert.Same(line, Assert.Single(game.Logs));
        Assert.Equal((7L, "one\ntwo"), (line.Log.Size, game.LogText));
    });

    [Fact]
    public Task OptionsComeAndGoWithWhatTheyDependOn() => ui.RunAsync(async (main, window, t) =>
    {
        var page = main.Alsoft;
        main.ShownPage = Page.Alsoft;
        await page.Loading;
        OptionViewModel Of(string key) => page.Options.First(o => o.Option.Key == key);
        Of("channels").Value = "stereo";
        Assert.Equal((true, false), (Of("hrtf-mode").IsShown, Of("hq-mode").IsShown));
        Of("hrtf-mode").Value = "ambi1";
        Of("channels").Value = "surround51";
        // (what is set stays, and says why it does nothing)
        Assert.Equal((true, true, false, true), (Of("hrtf-mode").IsShown, Of("hrtf-mode").HasLimit, Of("cf_level").IsShown, Of("hq-mode").IsShown));
        await Ui.ShownAsync();
        Assert.DoesNotContain(Ui.All<ComboBox>(window), b => b.IsVisible && b.DataContext == Of("cf_level"));
        Of("hrtf-mode").Reset.Execute(null);
        Assert.False(Of("hrtf-mode").IsShown);
    });

    [Fact]
    public Task OnlyChangedOptionsCanBeShown() => ui.RunAsync(async (main, window, t) =>
    {
        var page = main.Real;
        main.ShownPage = Page.Real;
        await page.Loading;
        Assert.False(page.CanShowOnlyChanged);
        var buffers = page.Options.First(o => o.Option.Key == "buffers");
        var all = page.Groups;
        buffers.Value = "8";
        Assert.True(page.CanShowOnlyChanged);
        page.IsOnlyChanged = true;
        await Ui.ShownAsync();
        Assert.Equal([buffers], page.Groups.SelectMany(g => g.Main.Concat(g.More)));
        Assert.Equal((false, false), (page.HasMoreThanOptions, page.IsNothingChanged));
        // (it does not vanish while it is being changed)
        buffers.Reset.Execute(null);
        Assert.Single(page.Groups);
        page.Load();
        await page.Loading;
        Assert.True(page.IsNothingChanged && page.CanShowOnlyChanged);
        page.IsOnlyChanged = false;
        Assert.Equal(all, page.Groups);
        Assert.False(page.IsNothingChanged || page.CanShowOnlyChanged);
    });

    [Fact]
    public Task ASwitchTakesEffectAtOnceAndSaysItsState() => ui.RunAsync(async (main, window, t) =>
    {
        main.ShownPage = Page.Updates;
        await Ui.ShownAsync();
        var box = Ui.All<ToggleSwitch>(window).Single(b => b.IsVisible);
        var toggle = (System.Windows.Automation.Provider.IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(box).GetPattern(PatternInterface.Toggle);
        string State() => Ui.All<TextBlock>(box).Single(b => b.Name == "State").Text;
        Assert.Equal((true, ToggleState.On, "On"), (main.Settings.CheckUpdatesOnStart, toggle.ToggleState, State()));
        toggle.Toggle();
        Assert.Equal((false, ToggleState.Off, "Off"), (main.Settings.CheckUpdatesOnStart, toggle.ToggleState, State()));
        toggle.Toggle();
        Assert.True(main.Settings.CheckUpdatesOnStart);
    });

    [Fact]
    public Task TheSideBarShowsOnlyWrappersThatAGameUses() => ui.RunAsync(async (main, window, t) =>
    {
        async Task<string> Shown()
        {
            await Ui.ShownAsync();
            return string.Join(" ", Ui.All<ListBoxItem>(window).Where(i => i.IsVisible && i.Tag is Page or null && i.Parent is ListBox).Select(i => i.Tag?.ToString() ?? "-"));
        }
        // (downloaded, but not used)
        t.Pe(Path.Combine(main.Paths.ComponentsDir, "reAL", "3.2.2", "dsound.dll"), text: "reAL_winmm_bind reAL-version:3.2.2\0");
        var (game, _) = await AddGameAsync(main, t);
        Assert.Equal("Games - Sound Computer Updates About", await Shown());

        Installer.Apply(new InstallRequest(game.Exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null));
        await game.RefreshAsync();
        Assert.Equal("Games - Sound Real Computer Updates About", await Shown());
        main.ShownPage = Page.Xidi;
        Assert.Equal("Games - Sound Real - Xidi Computer Updates About", await Shown());
        // (a page that is open stays, so that what is chosen in the side bar is never missing there)
        main.ShownPage = Page.Real;
        Installer.Apply(new InstallRequest(game.Exe, null, null, null));
        await game.RefreshAsync();
        Assert.Equal("Games - Sound Real Computer Updates About", await Shown());
        Assert.Equal(Page.Real, Ui.All<ListBox>(window).First(l => l.SelectedValuePath == "Tag").SelectedValue);
        main.ShownPage = Page.Games;
        Assert.Equal("Games - Sound Computer Updates About", await Shown());
    });

    [Fact]
    public Task WinmmIsAskedForOnlyWhereItHasToBeFetched() => ui.RunAsync(async (main, window, t) =>
    {
        const string Real = "reAL_winmm_bind reAL-version:3.2.2\0";
        var dir = Path.Combine(main.Paths.ComponentsDir, "reAL", "3.2.2");
        t.Pe(Path.Combine(dir, "dsound.dll"), text: Real);
        File.WriteAllText(Path.Combine(dir, "release.json"), System.Text.Json.JsonSerializer.Serialize(new Release("3.2.2", "a.zip", "", null, default, "", "")));
        var (game, _) = await AddGameAsync(main, t);
        var asked = 0;
        main.Ask = _ => { asked++; return false; };
        (game.UseOpenAl, game.UseWinmm) = (false, true);
        await DoAsync(game, game.Apply);
        Assert.Equal((1, false), (asked, game.State.Winmm));

        t.Pe(Path.Combine(dir, "winmm.dll"), text: Real);
        await DoAsync(game, game.Apply);
        Assert.Equal((1, true), (asked, game.State.Winmm));
    });

    [Fact]
    public Task SavesAreCopiedBeforeXLiveLessNessIsSetUpAndOnlyAfterAsking() => ui.RunAsync(async (main, window, t) =>
    {
        var dir = Path.Combine(main.Paths.ComponentsDir, "XLiveLessNess", "1.6.2.1");
        t.Pe(Path.Combine(dir, "xlive.dll"));
        Directory.CreateDirectory(Path.Combine(dir, LiveGames.Defaults));
        File.WriteAllText(Path.Combine(dir, LiveGames.Defaults, "10040002.dat"), "x");
        File.WriteAllText(Path.Combine(dir, "release.json"), "{\"Version\":\"1.6.2.1\",\"AssetName\":\"\",\"Url\":\"\",\"Notes\":\"\",\"Page\":\"\"}");
        var saves = Path.Combine(main.Paths.Known(Environment.SpecialFolder.MyDocuments), @"My Games\Fallout3\Saves");
        Directory.CreateDirectory(saves);
        File.WriteAllText(Path.Combine(saves, "one.fos"), "x");
        var exe = t.Pe(@"Fallout 3\game.exe", text: "xlive.dll");
        var game = new GameViewModel(main, new FoundGame("Fallout 3", t["Fallout 3"], exe, [exe], "Steam", null), null);
        main.Games.Games.Add(game);
        await game.LookAsync();
        Assert.True(game.IsLive);
        Assert.Contains("Games for Windows LIVE", game.Recognised);
        game.UseReal = false;
        game.UseXLiveLessNess = true;
        var (asked, answer) = (0, false);
        main.Ask = q =>
        {
            Assert.Contains(saves, q.Text);
            asked++;
            return answer;
        };
        await DoAsync(game, game.Apply);
        Assert.Equal((1, false, false), (asked, File.Exists(t[@"Fallout 3\xlive.dll"]), game.HasSavesBackup));
        answer = true;
        await DoAsync(game, game.Apply);
        Assert.Equal((2, true, true, true), (asked, File.Exists(t[@"Fallout 3\xlive.dll"]), game.HasXLiveLessNess, game.HasSavesBackup));
        Assert.Single(Directory.GetFiles(LiveGames.BackupsOf("Fallout 3", main.Paths), "one.fos", SearchOption.AllDirectories));
        main.CloseMessage.Execute(null);
    });

    [Fact]
    public Task SpecialKIsSetUpInAGameWithAntiCheatOnlyAfterAWarning() => ui.RunAsync(async (main, window, t) =>
    {
        var dir = Path.Combine(main.Paths.ComponentsDir, "SpecialK", "26.10.10");
        t.Pe(Path.Combine(dir, "SpecialK32.dll"));
        t.Pe(Path.Combine(dir, "SpecialK64.dll"), x64: true);
        File.WriteAllText(Path.Combine(dir, "release.json"), "{\"Version\":\"26.10.10\",\"AssetName\":\"SpecialK.7z\",\"Url\":\"\",\"Notes\":\"\",\"Page\":\"\"}");
        var exe = t.Pe(@"Shooter\game.exe", text: "d3d11.dll");
        Directory.CreateDirectory(t[@"Shooter\pb"]);
        File.WriteAllText(t[@"Shooter\pb\pbsv.dll"], "x");
        var game = new GameViewModel(main, new FoundGame("Shooter", t["Shooter"], exe, [exe], "Steam", null), null);
        main.Games.Games.Add(game);
        await game.LookAsync();
        game.UseReal = false;
        game.UseSpecialK = true;
        Assert.False(game.UseDgVoodoo);
        var (asked, answer) = (0, false);
        main.Ask = q =>
        {
            Assert.Contains("PunkBuster", q.Text);
            asked++;
            return answer;
        };
        await DoAsync(game, game.Apply);
        Assert.Equal((1, false, true), (asked, File.Exists(t[@"Shooter\dxgi.dll"]), game.UseSpecialK));
        answer = true;
        await DoAsync(game, game.Apply);
        Assert.Equal((2, true, true), (asked, File.Exists(t[@"Shooter\dxgi.dll"]), game.HasSpecialK));
        main.CloseMessage.Execute(null);
    });

    [Fact]
    public Task UnionIsPointedToOnlyWhereItIsMissing() => ui.RunAsync((main, _, t) =>
    {
        var exe = t.Pe(@"Gothic\System\Gothic2.exe", text: "dsound.dll");
        t.Pe(@"Gothic\System\vdfs32g.dll");
        var game = new GameViewModel(main, new FoundGame("Gothic 2", t["Gothic"], exe, [exe], "GOG", GameDatabase.LoadEmbedded().Match("Gothic 2 Gold")), null);
        Assert.Equal(["Extension: Union", "Normal maps for GD3D11", "Mod manager: Spine"], game.Links.Select(l => l.Text));
        File.WriteAllText(t[@"Gothic\System\Union.patch"], "");
        Assert.DoesNotContain(game.Links, l => l.Text.Contains("Union"));
        Assert.True(game.HasLinks);
        // the renderers made for this game, of which only one can be ticked
        game.UseGd3d11 = true;
        Assert.Equal((false, "GD3D11 does this itself: press F11 in the game."), (game.CanLimit, game.LimitHint));
        game.UseAltRenderer = true;
        Assert.Equal((false, true, true), (game.UseGd3d11, game.UseAltRenderer, game.Offers["Gd3d11"].IsShown));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnUnrealRendererIsChosenInTheGameAndTakenBack() => ui.RunAsync(async (main, _, t) =>
    {
        OneGameRendererTests.Keep(t, main.Paths.ComponentsDir);
        var (exe, ini) = (OneGameRendererTests.Game(t), t[@"g\System\DeusEx.ini"]);
        var game = new GameViewModel(main, new FoundGame("Deus Ex", t["g"], exe, [exe], "GOG", null), null);
        main.Games.Games.Add(game);
        await game.LookAsync();
        Assert.Equal((true, 0), (game.Offers["UnrealOpenGlDrv"].IsShown, game.Links.Count(l => l.Text.Contains("OpenGLDrv"))));
        // (offered in plain sight, not among the wrappers for every game)
        Assert.Equal((true, true, false), (game.HasOwnRenderers, game.HasOneGameOffers, game.ShowWrappers));
        game.UseReal = false;
        game.UseUnreal = true;
        Assert.Equal((true, false, true), (game.UseUnrealDirect3D9, game.CanLimit, game.Offers["ForUnreal"].IsShown));
        // without its settings nothing is changed
        await DoAsync(game, game.Apply);
        Assert.Contains("Deus Ex", main.Message);
        Assert.False(File.Exists(t[@"g\System\D3D9Drv.dll"]));
        main.CloseMessage.Execute(null);

        const string Before = "[Engine.Engine]\r\nGameRenderDevice=GlideDrv.GlideRenderDevice\r\n";
        File.WriteAllText(ini, Before);
        await DoAsync(game, game.Apply);
        Assert.Equal((true, true), (File.Exists(t[@"g\System\D3D9Drv.dll"]), File.ReadAllText(ini).Contains("=D3D9Drv.D3D9RenderDevice")));
        Assert.Contains("Unreal Engine 1 Renderers 30.1.1", game.Status);
        game.UseUnrealOpenGlDrv = true;
        Assert.Contains("VerticalSynchronisation", game.LimitHint);
        game.UseUnrealOpenGl = true;
        Assert.Equal((false, false), (game.UseUnrealDirect3D9, game.UseUnrealOpenGlDrv));
        await DoAsync(game, game.Apply);
        Assert.Equal((false, true), (File.Exists(t[@"g\System\D3D9Drv.dll"]), File.ReadAllText(ini).Contains("=OpenGL1xDrv.OpenGLRenderDevice")));
        await game.RestoreAsync();
        Assert.Equal((Before, 0), (File.ReadAllText(ini), main.Settings.RendererBefore.Count));
        Assert.Equal(Engines.None, game.State.Wanted);
        // antivirus software or a repair of the game may have taken the renderer away
        game.UseUnreal = true;
        await DoAsync(game, game.Apply);
        File.Delete(t[@"g\System\D3D9Drv.dll"]);
        await game.RefreshAsync();
        await game.RestoreAsync();
        Assert.Equal((Before, 0), (File.ReadAllText(ini), main.Settings.RendererBefore.Count));
        main.CloseMessage.Execute(null);
    });

    [Fact]
    public Task VideosAreSkippedAtOnceAndRestoringBringsThemBack() => ui.RunAsync(async (main, window, t) =>
    {
        const string Title = "Star Wars: Republic Commando";
        var exe = t.Pe(@"Republic\GameData\System\game.exe", text: "d3d8.dll");
        Directory.CreateDirectory(t[@"Republic\GameData\Movies"]);
        foreach (var n in new[] { "LECIntro.avi", "NVIDIAIntro.avi", "logo.bik" }) File.WriteAllBytes(t[@"Republic\GameData\Movies\" + n], IntroTests.Bink(9));
        var game = new GameViewModel(main, new FoundGame(Title, t["Republic"], exe, [exe], "Steam", GameDatabase.LoadEmbedded().Match(Title)), null);
        main.Games.Games.Add(game);
        await game.LookAsync();
        // (the whole folder is read only for the game in view)
        Assert.Empty(game.Intros.Rows);
        main.Games.Selected = game;
        await game.LookAsync();
        Assert.Equal((3, true, true, true), (game.Intros.Rows.Count, game.Intros.CanSkipKnown, game.Intros.HasGuesses, game.HasLinks));
        async Task Until(Func<bool> done) { for (var i = 0; i < 200 && !(done() && game.Job.IsIdle); i++) await Task.Delay(20); Assert.True(done()); }
        var row = game.Intros.Rows[0];
        game.Intros.SkipKnown.Execute(null);
        await Until(() => game.Intros.Rows.Count(r => r.IsSkipped) == 2);
        // (made anew, it would lose the keyboard focus)
        Assert.Same(row, game.Intros.Rows[0]);
        Assert.Equal(["LECIntro.avi.WiReWrap-skipped", "logo.bik", "NVIDIAIntro.avi.WiReWrap-skipped"], t.Names(@"Republic\GameData\Movies"));
        Assert.Equal((true, false, false, 2), (game.IsInstalled, game.CanShare, game.Intros.CanSkipKnown, main.Settings.SkippedVideos.Count));
        game.Intros.Rows[0].IsSkipped = false;
        await Until(() => game.Intros.Rows.Count(r => r.IsSkipped) == 1);

        // (what the program itself remembers may be lost: the files say it)
        main.Settings.SkippedVideos = [];
        await game.LookAsync();
        Assert.True(game.IsInstalled);
        await DoAsync(game, game.Remove);
        Assert.Equal(["LECIntro.avi", "logo.bik", "NVIDIAIntro.avi"], t.Names(@"Republic\GameData\Movies"));
        Assert.Equal((false, 0), (game.IsInstalled, main.Settings.SkippedVideos.Count));
    });

    [Fact]
    public Task CompatibilitySettingsAreWrittenAtOnceAndRestoringTakesThemBack() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t.Pe(@"Old\game.exe");
        main.CompatibilityStore.Write(exe, "HIGHDPIAWARE Other");
        var game = new GameViewModel(main, new FoundGame("Old", t["Old"], exe, [exe], "Steam", null), null);
        main.Games.Games.Add(game);
        main.Games.Selected = game;
        main.Games.Part = GamePart.Settings;
        await game.LookAsync();
        Assert.Equal(("HIGHDPIAWARE", true, false), (game.Compatibility.DpiWay, game.Compatibility.HasOthers, game.IsInstalled));
        // (changed elsewhere since it was read: that is not lost)
        main.CompatibilityStore.Write(exe, "HIGHDPIAWARE Other 640X480");
        main.Settings.Before[exe] = Engines.None;
        async Task Until(Func<bool> done) { for (var i = 0; i < 200 && !(done() && game.Job.IsIdle); i++) await Task.Delay(20); Assert.True(done()); }
        // (one straight after the other, as with the arrow keys)
        game.Compatibility.Version = "WIN98";
        game.Compatibility.Version = "WINXPSP3";
        game.Compatibility.HasNoOptimisations = true;
        await Until(() => main.CompatibilityStore.Read(exe) == "~ DISABLEDXMAXIMIZEDWINDOWEDMODE HIGHDPIAWARE WINXPSP3 640X480 Other" && game.Compatibility.IsSmall);
        // (it was the last change, so there is no other one to undo; and it does not decide about the wrappers)
        Assert.Equal((true, true, false, false), (game.IsInstalled, game.Compatibility.BringsAdministrator, game.CanUndo, game.IsDecided));
        // (they belong to this program alone: with another one chosen, it keeps an entry of its own)
        var other = t.Pe(@"Old\other.exe");
        var both = new GameViewModel(main, new FoundGame("Old", t["Old"], exe, [exe, other], "Steam", null), null);
        main.Games.Games[main.Games.Games.IndexOf(game)] = both;
        main.Games.Selected = both;
        await both.LookAsync();
        var asked = 0;
        main.AskOrBack = _ => { asked++; return false; };
        both.Exe = other;
        await Until(() => both.Exe == other && main.Games.Games.Count == 2);
        game = main.Games.Games.Single(g => g != both);
        Assert.Equal((1, exe, true, false), (asked, game.Exe, game.IsInstalled, both.IsInstalled));
        await DoAsync(game, game.Remove);
        Assert.Equal(("HIGHDPIAWARE Other 640X480", false, 0), (main.CompatibilityStore.Read(exe), game.IsInstalled, main.Settings.Compatibility.Count));
        Assert.Equal("", game.Compatibility.Version);
    });

    [Fact]
    public Task A16BitProgramIsToldAsSuch() => ui.RunAsync(async (main, window, t) =>
    {
        var b = new byte[200];
        (b[0], b[1], b[60], b[128], b[129]) = ((byte)'M', (byte)'Z', 128, (byte)'N', (byte)'E');
        Directory.CreateDirectory(t["Disc"]);
        File.WriteAllBytes(t[@"Disc\setup.exe"], b);
        await main.Games.AddAsync(t[@"Disc\setup.exe"]);
        var game = main.Games.Selected!;
        await game.LookAsync();
        Assert.Equal((true, false, false), (game.Parts.IsBygone, game.Parts.HasMissing, game.Parts.IsGuarded));
    });

    [Fact]
    public Task ARecommendationThatIsUntickedAgainIsNoLongerPlanned() => ui.RunAsync(async (main, window, t) =>
    {
        const string Title = "Star Wars: Republic Commando";
        var exe = t.Pe(@"Republic\game.exe", text: "d3d8.dll");
        var info = GameDatabase.LoadEmbedded().Match(Title);
        var game = new GameViewModel(main, new FoundGame(Title, t["Republic"], exe, [exe], "Steam", info), null);
        main.Games.Games.Add(game);
        await game.LookAsync();
        (game.UseReal, game.UseOpenAl, game.UseOneCore) = (false, false, true);
        await DoAsync(game, game.Apply);
        game.Recommended.Take.Execute(null);
        Assert.Equal((true, false, true, "60"), (game.Recommended.IsPlanned, game.Recommended.CanTake, game.HasChanges, game.LimitText));
        game.UseDgVoodoo = false;
        Assert.Equal((false, true, false, ""), (game.Recommended.IsPlanned, game.Recommended.CanTake, game.HasChanges, game.Recommended.State));

        // (another program may hold the settings for a moment)
        File.WriteAllText(t[@"Republic\dgVoodoo.conf"], "[GeneralExt]\r\nFPSLimit = 60\r\n");
        using (new FileStream(t[@"Republic\dgVoodoo.conf"], FileMode.Open, FileAccess.ReadWrite, FileShare.None)) await game.LookAsync();
    });

    [Fact]
    public Task WithMoreThanTwoSpeakersEaxIsRecommendedInsteadOfA3d() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t.Pe(@"Unreal\Unreal.exe", text: "ddraw.dll dsound.dll");
        var game = new GameViewModel(main, new FoundGame("Unreal Gold", t["Unreal"], exe, [exe], "GOG", null), null);
        main.Games.Games.Add(game);
        static Computer Pc(int channels, bool headphones = false) => new() { Sound = new("x", channels, 48000, headphones) };
        main.Computer.Use(Pc(2));
        Assert.True(game.Recommended.Advised.HasFlag(Engines.RealWinmm));
        Assert.Contains("A3D sound", game.Recommended.Why);
        main.Computer.Use(Pc(6));
        Assert.Equal(Engines.Real | Engines.DgDirectDraw, game.Recommended.Advised);
        Assert.Contains("EAX suits it better", game.Recommended.Why);
        Assert.StartsWith("Adjusted", game.Recommended.Origin);
        // (somebody who has followed the other advice is told)
        game.Choice = Engines.Real | Engines.RealWinmm | Engines.DgDirectDraw;
        game.Recommended.Take.Execute(null);
        Assert.Equal((false, "false"), (game.UseWinmm, game.Recommended.SettingsFor(Engines.Real).Single().Value));
        main.Computer.Use(Pc(8, headphones: true));
        Assert.True(game.Recommended.Advised.HasFlag(Engines.RealWinmm));
        await Ui.ShownAsync();
    });

    [Fact]
    public Task ARecommendationThatIsCarriedOutTakesOneLine() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t.Pe(@"Live\game.exe", text: "d3d9.dll xlive.dll");
        var game = new GameViewModel(main, new FoundGame("Live", t["Live"], exe, [exe], "Steam", null), null);
        main.Games.Games.Add(game);
        await game.LookAsync();
        Assert.Equal((true, false), (game.Recommended.IsInFull, game.Recommended.IsDone));
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [new WrapperFile("xlive.dll", SourceFile.Of(t.Pe("xlive.dll", text: "x")), Engines.XLiveLessNess, "1.6")] });
        await game.RefreshAsync();
        await game.LookAsync();
        Assert.Equal((false, true, "XLiveLessNess is set up, as recommended"), (game.Recommended.IsInFull, game.Recommended.IsDone, game.Recommended.DoneText));
        main.Games.Selected = game;
        await Ui.ShownAsync();
        Assert.Contains(Ui.All<TextBlock>(window), b => b.IsVisible && b.Text == game.Recommended.DoneText);
        Assert.DoesNotContain(Ui.All<TextBlock>(window), b => b.IsVisible && b.Text == game.Recommended.Heading);
    });

    [Fact]
    public Task WhatWasStartedBeforeSaysNothingOfAnotherProgramOrWrapper() => ui.RunAsync(async (main, window, t) =>
    {
        const string Real = "reAL_winmm_bind reAL-version:3.2.2\0";
        var dir = Path.Combine(main.Paths.ComponentsDir, "reAL", "3.2.2");
        t.Pe(Path.Combine(dir, "dsound.dll"), text: Real);
        File.WriteAllText(Path.Combine(dir, "release.json"), System.Text.Json.JsonSerializer.Serialize(new Release("3.2.2", "a.zip", "", null, default, "", "")));
        string one = t.Pe(@"Two\one.exe"), two = t.Pe(@"Two\two.exe");
        var game = new GameViewModel(main, new FoundGame("Two", t["Two"], one, [one, two], "Steam", null), null);
        main.Games.Games.Add(game);
        (game.UseReal, game.UseOpenAl) = (true, false);
        void Started() => game._started = DateTime.Now.AddMinutes(-2);
        Started();
        await DoAsync(game, game.Apply);
        Assert.False(game.Checks.Single().IsWarning);
        Started();
        await game.LookAsync();
        Assert.True(game.Checks.Single().IsWarning);
        game.Exe = two;
        await Ui.ShownAsync();
        while (game.Job.IsRunning) await Task.Delay(10);
        await game.LookAsync();
        Assert.False(game.Checks.Single().IsWarning);
    });

    [Fact]
    public Task AGameStartsAlsoWhereItsLogCannotBeTurnedOn() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t[@"steamapps\common\Squad\squad.exe"];
        t.Pe(exe);
        File.WriteAllBytes(exe, TempDir.PeThatAsksFor("KERNEL32.dll"));
        File.WriteAllText(t[@"steamapps\appmanifest_6000.acf"], "\"AppState\"\n{\n\"StateFlags\"  \"4\"\n\"installdir\"  \"squad\"\n}");
        Assert.NotNull(GameScanner.SteamStart(exe));
        var game = new GameViewModel(main, new FoundGame("Squad", Path.GetDirectoryName(exe)!, exe, [exe], "Steam", null), null);
        var ini = t[@"steamapps\common\Squad\reAL.ini"];
        File.WriteAllText(ini, "log=0\r\n");
        using (new FileStream(ini, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) await game.LogByFileAsync(exe, Engines.Real);
        Assert.Equal("log=0\r\n", File.ReadAllText(ini));
    });

    [Fact]
    public Task AnEntryMadeDuringASearchStays() => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"own\Thief Gold\thief.exe"), second = t.Pe(@"own\Thief Gold\mp.exe");
        main.Settings.ExtraFolders.Add(t["own"]);
        await main.Games.ScanAsync();
        IEnumerable<GameViewModel> Mine() => main.Games.Games.Where(g => g.Exe.StartsWith(t.Path, StringComparison.OrdinalIgnoreCase));
        var game = Mine().Single();
        var other = game.Exe == first ? second : first;
        (game.UseReal, game.UseOpenAl, game.UseOneCore) = (false, false, true);
        await DoAsync(game, game.Apply);
        main.AskOrBack = _ => false;
        var search = main.Games.ScanAsync();
        game.Exe = other;
        await search;
        while (game.Job.IsRunning) await Task.Delay(10);
        Assert.Equal([second, first], Mine().Select(g => g.Exe).Order(StringComparer.OrdinalIgnoreCase));
    });

    [Fact]
    public Task TheFrameRateIsLimitedThroughAWrapper() => ui.RunAsync(async (main, window, t) =>
    {
        // (a dgVoodoo 2 that need not be downloaded)
        var dir = Path.Combine(main.Paths.ComponentsDir, "dgVoodoo2", "2.0");
        foreach (var n in new[] { "DDraw", "D3DImm", "D3D8", "D3D9" }) t.Pe(Path.Combine(dir, "MS", "x86", n + ".dll"), text: "dgVoodoo");
        foreach (var n in new[] { @"MS\x64\D3D9.dll", @"3Dfx\x86\Glide2x.dll" }) t.Pe(Path.Combine(dir, n), text: "dgVoodoo");
        File.WriteAllText(Path.Combine(dir, "dgVoodoo.conf"), "[GeneralExt]\r\nFPSLimit = 0\r\n\r\n[Glide]\r\n3DfxSplashScreen = false\r\n");
        File.WriteAllText(Path.Combine(dir, "release.json"), "{\"Version\":\"2.0\",\"AssetName\":\"dg.zip\",\"Url\":\"\",\"Notes\":\"\",\"Page\":\"\"}");
        var (game, _) = await AddGameAsync(main, t);
        var conf = OptionFile.PathOf(ComponentKind.DgVoodoo, game.Exe);
        string Limit() => File.ReadAllLines(conf).Single(l => l.StartsWith("FPSLimit")).Split('=')[1].Trim();
        Assert.Equal((true, false, false), (game.CanLimit, game.IsLimited, game.HasChanges));

        // ticked for the limit, it goes with the limit
        game.IsLimited = true;
        Assert.Equal((true, "60", true), (game.UseDgVoodoo, game.LimitText, game.HasChanges));
        game.IsLimited = false;
        Assert.Equal((false, false), (game.UseDgVoodoo, game.HasChanges));

        game.IsLimited = true;
        game.LimitText = "fast";
        Assert.Equal((true, false), (game.HasLimitError, game.Apply.CanExecute(null)));
        game.LimitText = "75";
        await DoAsync(game, game.Apply);
        Assert.Equal((true, "75", false, true, "75"), (game.IsLimited, game.LimitText, game.HasChanges, game.State.Engines.HasFlag(Engines.DgDirect3D9), Limit()));

        // another value alone is a change too, and typing back what stands there is none
        game.LimitText = "30";
        Assert.True(game.HasChanges);
        game.LimitText = "75";
        Assert.False(game.HasChanges);
        game.IsLimited = false;
        Assert.True(game.UseDgVoodoo);
        await DoAsync(game, game.Apply);
        Assert.Equal((false, true, "0"), (game.IsLimited, game.State.Engines.HasFlag(Engines.DgDirect3D9), Limit()));

        // DDrawCompat cannot do it
        game.UseDxDDrawCompat = true;
        Assert.Equal((false, false), (game.CanLimit, game.IsLimited));
        game.UseDxWnd = true;
        Assert.True(game.CanLimit);
    });

    [Fact]
    public Task AnotherProgramOfAGameIsChosenInItsEntry() => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"G\one.exe"), second = t.Pe(@"G\two.exe"), below = t.Pe(@"G\Other\three.exe");
        main.Games.Games.Add(new GameViewModel(main, new FoundGame("Game", Path.GetDirectoryName(first)!, first, [first, second, below], "Steam", null), null));
        await main.Games.AddAsync(second.ToUpperInvariant());
        var game = Assert.Single(main.Games.Games);
        while (game.Job.IsRunning) await Task.Delay(10);
        Assert.Equal((second, game), (game.Exe, main.Games.Selected));
        Assert.Empty(main.Settings.ManualGames);
        // (that may be a game of its own)
        await main.Games.AddAsync(below);
        Assert.Equal(2, main.Games.Games.Count);
    });

    private static GameViewModel AddWithTwo(MainViewModel main, string first, string second)
    {
        var game = new GameViewModel(main, new FoundGame("Game", Path.GetDirectoryName(first)!, first, [first, second], "Steam", null), null);
        main.Games.Games.Add(game);
        main.Games.Selected = game;
        main.Games.Update();
        (game.UseReal, game.UseOneCore) = (false, true);
        return game;
    }

    private static async Task ChooseAsync(GameViewModel game, string exe)
    {
        game.Exe = exe;
        // (the question comes a moment later)
        await Ui.ShownAsync();
        while (game.Job.IsRunning) await Task.Delay(10);
        await Ui.ShownAsync();
    }

    [Theory]
    [InlineData(@"G\bin\two.exe")]
    [InlineData(@"G\two.exe")]
    public Task WhatIsSetUpForOneProgramStaysInViewWithAnother(string other) => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"G\one.exe"), second = t.Pe(other);
        var before = File.ReadAllBytes(first);
        var game = AddWithTwo(main, first, second);
        await DoAsync(game, game.Apply);

        main.AskOrBack = _ => null;
        await ChooseAsync(game, second);
        Assert.Equal((first, true), (game.Exe, game.IsInstalled));

        main.AskOrBack = _ => false;
        await ChooseAsync(game, second);
        Assert.Equal((second, false), (game.Exe, game.IsInstalled));
        var kept = Assert.Single(main.Games.Games, g => g != game);
        Assert.Equal((first, true, true), (kept.Exe, kept.IsInstalled, main.Games.CanRestoreAll));

        await ChooseAsync(game, first);
        Assert.Equal((game, true), (Assert.Single(main.Games.Games), game.IsInstalled));

        main.AskOrBack = _ => true;
        await ChooseAsync(game, second);
        Assert.Equal((second, false), (game.Exe, game.IsInstalled));
        Assert.Equal(before, File.ReadAllBytes(first));
    });

    [Fact]
    public Task AKeptProgramIsStillThereAfterASearch() => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"own\Thief Gold\thief.exe"), second = t.Pe(@"own\Thief Gold\mp.exe");
        main.Settings.ExtraFolders.Add(t["own"]);
        await main.Games.ScanAsync();
        var game = main.Games.Games.Single(g => g.Exe.StartsWith(t.Path));
        var other = game.Exe == first ? second : first;
        (game.UseReal, game.UseOneCore) = (false, true);
        await DoAsync(game, game.Apply);
        main.AskOrBack = _ => false;
        await ChooseAsync(game, other);
        await main.Games.ScanAsync();
        Assert.Equal([(first, other != first), (second, other != second)], main.Games.Games.Where(g => g.Exe.StartsWith(t.Path)).Select(g => (g.Exe, g.IsInstalled)).OrderByDescending(g => g.Exe));
    });

    [Fact]
    public Task WhatIsSetUpStaysInViewWhenTheSearchFindsABetterProgram() => ui.RunAsync(async (main, window, t) =>
    {
        var old = t.Pe(@"own\Thief Gold\thief.exe");
        main.Settings.ExtraFolders.Add(t["own"]);
        await main.Games.ScanAsync();
        var game = main.Games.Games.Single(g => g.Exe == old);
        (game.UseReal, game.UseOneCore) = (false, true);
        await DoAsync(game, game.Apply);
        var better = t.Pe(@"own\Thief Gold\new\thief.exe", text: "dsound.dll" + new string(' ', 1 << 20));
        await main.Games.ScanAsync();
        GameViewModel[] Mine() => [.. main.Games.Games.Where(g => g.Exe.StartsWith(t.Path)).OrderBy(g => g.Exe)];
        Assert.Equal([(better, false), (old, true)], Mine().Select(g => (g.Exe, g.IsInstalled)));
        var left = Mine()[1];
        await DoAsync(left, left.Remove);
        await main.Games.ScanAsync();
        Assert.Equal([better], Mine().Select(g => g.Exe));
    });

    [Fact]
    public Task AKeptProgramStillKnowsItsGame() => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"Neo\one\game.exe"), second = t.Pe(@"Neo\two\other.exe");
        var ini = t[@"Neo\one\MatrixConfig.ini"];
        File.WriteAllText(ini, "EAX_ENABLED=1\r\n");
        var info = GameDatabase.LoadEmbedded().Match("The Matrix: Path of Neo")!;
        var game = new GameViewModel(main, new FoundGame(info.Name, t["Neo"], first, [first, second], "Steam", info), null);
        main.Games.Games.Add(game);
        (game.UseReal, game.UseOneCore) = (false, true);
        await DoAsync(game, game.Apply);
        main.Settings.EaxBefore[ini] = new() { ["EAX_ENABLED"] = "0" };
        main.AskOrBack = _ => false;
        await ChooseAsync(game, second);
        // (as after a new start)
        main.Games.Games.Clear();
        await main.Games.ScanAsync();
        var kept = main.Games.Games.Single(g => g.Exe == first);
        await kept.LookAsync();
        Assert.Equal((info.Name, true), (kept.Title, kept.HasEaxSwitch));
        await DoAsync(kept, kept.Remove);
        Assert.Equal("EAX_ENABLED=0", File.ReadAllText(ini).Trim());
        await main.Games.ForgetAsync(kept);
        Assert.Empty(main.Settings.ManualTitles);
    });

    [Fact]
    public Task AKeptProgramThatIsChosenAgainDoesNotComeBackEmpty() => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"G\one.exe"), second = t.Pe(@"G\bin\two.exe");
        var game = AddWithTwo(main, first, second);
        await DoAsync(game, game.Apply);
        main.AskOrBack = _ => false;
        await ChooseAsync(game, second);
        Assert.Equal(["Game (one.exe)", "Game (two.exe)"], main.Games.Games.Select(g => g.Label).Order());
        await ChooseAsync(game, first);
        Assert.Equal("Game", game.Label);
        await DoAsync(game, game.Remove);
        await ChooseAsync(game, second);
        Assert.Empty(main.Settings.ManualGames);
        Assert.Empty(main.Settings.ManualTitles);
    });

    [Fact]
    public void ASettingInSeveralSectionsNeedsOne()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"G\game.exe");
        File.WriteAllText(t[@"G\game.ini"], "Top=1\r\n[Video]\r\nEnabled=1\r\n[Audio]\r\nEnabled=1\r\n");
        var e = new FixEditorViewModel(exe, Bits.X86, null) { Place = @"{exe}\game.ini", Key = "Enabled", Value = "0" };
        Assert.Equal((false, ""), (e.IsReady, e.Now));
        Assert.Contains("[Video], [Audio]", e.Problem);
        e.Section = "Audio";
        Assert.True(e.IsReady, e.Problem);
        (e.Section, e.Key, e.Value) = ("", "Top", "0");
        Assert.True(e.IsReady, e.Problem);
    }

    [Fact]
    public Task UnsavedSettingsMoveToTheChosenProgram() => ui.RunAsync(async (main, window, t) =>
    {
        string first = t.Pe(@"G\one.exe"), second = t.Pe(@"G\bin\two.exe");
        var game = AddWithTwo(main, first, second);
        main.Real.Scope = main.Real.Scopes[1];
        await main.Real.Loading;
        var flag = main.Real.Options.First(o => o.Option.Type == OptionType.Bool);
        flag.IsOn = !flag.IsOn;
        await ChooseAsync(game, second);
        await main.Real.Loading;
        Assert.Equal((true, OptionFile.PathOf(ComponentKind.Real, second)), (main.Real.IsDirty, main.Real.FilePath));
        main.Real.Save.Execute(null);
        for (var i = 0; main.Real.IsDirty && i < 200; i++) await Task.Delay(10);
        Assert.NotNull(OptionFile.ForGame(ComponentKind.Real, second).Get(flag.Option));
        Assert.False(File.Exists(OptionFile.PathOf(ComponentKind.Real, first)));
    });

    [Fact]
    public Task AShortcutOfGogGalaxyAddsItsGame() => ui.RunAsync(async (main, window, t) =>
    {
        var client = t.Pe(@"GOG Galaxy\GalaxyClient.exe");
        var exe = t.Pe(@"Thief Gold\thief.exe");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var link = shell.CreateShortcut(t["a.lnk"]);
        (link.TargetPath, link.Arguments) = (client, $"/command=runGame /gameId=1 /path=\"{t["Thief Gold"]}\"");
        link.Save();
        await main.Games.DropAsync([t["a.lnk"]]);
        Assert.Equal(exe, Assert.Single(main.Games.Games).Exe, ignoreCase: true);
    });

    [Fact]
    public Task ProgramsInOneFolderShowTheSameState() => ui.RunAsync(async (main, window, t) =>
    {
        var dir = Path.Combine(main.Paths.ComponentsDir, "reAL", "3.2.2");
        t.Pe("r.dll", text: "reAL_winmm_bind reAL-version:3.2.2\0");
        Directory.CreateDirectory(dir);
        File.Copy(t["r.dll"], Path.Combine(dir, "dsound.dll"));
        File.WriteAllText(Path.Combine(dir, "release.json"), System.Text.Json.JsonSerializer.Serialize(new Release("3.2.2", "a.zip", "", null, default, "", "")));
        await main.Games.AddAsync(t.Pe(@"G\one.exe"));
        await main.Games.AddAsync(t.Pe(@"G\two.exe"));
        var (one, two) = (main.Games.Games[0], main.Games.Games[1]);
        await DoAsync(one, one.Apply);
        Assert.Equal((true, true), (one.IsInstalled, two.IsInstalled));
        await DoAsync(two, two.Remove);
        Assert.Equal((false, false), (one.IsInstalled, two.IsInstalled));
    });

    [Fact]
    public Task AfterAGameIsTakenOffTheListOneInViewIsShown() => ui.RunAsync(async (main, window, t) =>
    {
        foreach (var name in new[] { "zeta", "alpha1", "alpha2" }) await main.Games.AddAsync(t.Pe($@"{name}\{name}.exe"));
        main.Games.Filter = "alpha";
        main.Games.Selected = main.Games.Games[1];
        await main.Games.ForgetAsync(main.Games.Selected);
        await Ui.ShownAsync();
        Assert.Equal("alpha2", main.Games.Selected?.Title);
    });

    [Fact]
    public Task AFolderIsNoLongerSearchedButItsSetUpGamesStay() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        game.UseOneCore = true;
        await DoAsync(game, game.Apply);
        // (as if the search had found it there)
        main.Settings.ManualGames.Clear();
        main.Settings.ExtraFolders.AddRange([t.Path, @"X:\other"]);
        main.Games.RefreshTexts();
        Assert.Equal(2, main.Games.Folders.Count);
        main.Games.RemoveFolder.Execute(t.Path);
        main.Games.Job.Cancel();
        while (main.Games.Job.IsRunning) await Task.Delay(10);
        Assert.Equal([@"X:\other"], main.Games.Folders);
        Assert.Equal([game.Exe], main.Settings.ManualGames);
    });

    [Theory]
    [InlineData(@"D:\Games\a\a.exe", @"D:\", true)]
    [InlineData(@"D:\Games\a\a.exe", @"d:\games", true)]
    [InlineData(@"D:\Games\a\a.exe", @"D:\Games\", true)]
    [InlineData(@"D:\Games2\a.exe", @"D:\Games", false)]
    [InlineData(@"D:\Games\a.exe", @"C:\", false)]
    public void AFolderCanBeAWholeDrive(string file, string folder, bool isIn) => Assert.Equal(isIn, GameScanner.IsIn(file, folder));

    [Fact]
    public Task ADownloadThatLacksAFileIsOfferedAnew() => ui.RunAsync((main, window, t) =>
    {
        AddReal(t);
        main.Updates.Refresh();
        var real = main.Updates.Of(ComponentKind.Real);
        Assert.Equal("3.2.2", real.Installed);
        File.Delete(t[@"data\components\reAL\3.2.2\dsound.dll"]);
        main.Updates.Refresh();
        Assert.Null(real.Installed);
        Assert.True(real.CanDownload);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSameChangeEnteredAgainTakesThePlaceOfTheOldEntry() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        await game.Fixes.PutAsync(null, Ini("x", "5"));
        await game.Fixes.PutAsync(null, Ini("y", "6"));
        var better = Ini("x", "5") with { Why = "sharper" };
        await game.Fixes.PutAsync(null, better);
        Assert.Equal([Ini("y", "6"), better], game.Fixes.Rows.Select(r => r.Fix));
        Assert.All(game.Fixes.Rows, r => Assert.True(r.IsOn));
        // (and so does another one that is changed into it)
        var last = better with { Why = "sharpest" };
        await game.Fixes.PutAsync(Ini("y", "6"), last);
        Assert.Equal([last], game.Fixes.Rows.Select(r => r.Fix));
        Assert.True(game.Fixes.Rows[0].IsOn);
    });

    [Theory]
    [InlineData("Do it", true)]
    [InlineData("Leave it", false)]
    [InlineData("Back", null)]
    public Task AQuestionCanHaveAWayBack(string button, bool? answer) => ui.RunAsync(async (main, window, t) =>
    {
        Press(window, button);
        Assert.Equal(answer, QuestionWindow.AskOrBack(new("Title", "Text", "Do it", "Leave it") { Back = "Back" }));
        await Ui.ShownAsync();
    });

    private static void Press(Window window, string button) => window.Dispatcher.InvokeAsync(async () =>
    {
        await Ui.ShownAsync();
        var dialog = Application.Current.Windows.OfType<QuestionWindow>().Single();
        Assert.Same(window, dialog.Owner);
        var b = Ui.All<Button>(dialog).Single(b => button.Equals(b.Content));
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        if (dialog.IsVisible) dialog.Close();
    });

    [Theory]
    [InlineData("Do it", true)]
    [InlineData("Leave it", false)]
    public Task AQuestionIsAnswered(string button, bool answer) => ui.RunAsync(async (main, window, t) =>
    {
        Press(window, button);
        Assert.Equal(answer, QuestionWindow.Ask(new("Title", "Text", "Do it", "Leave it")));
        await Ui.ShownAsync();
    });

    [Fact]
    public Task AnEntryCanBeFilledIn() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, _) = await AddGameAsync(main, t);
        var editor = new FixEditorViewModel(game.Exe, Bits.X86, null);
        var dialog = new FixWindow(editor) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = -8000, ShowActivated = false };
        dialog.Show();
        await Ui.ShownAsync();
        Assert.False(editor.IsReady);
        var boxes = Ui.All<ComboBox>(dialog).ToList();
        boxes[0].Text = @"{exe}\game.ini";
        boxes[0].GetBindingExpression(ComboBox.TextProperty).UpdateSource();
        (editor.Section, editor.Key) = ("A", "x");
        Assert.Contains("1", editor.Now);
        editor.Value = "7";
        Assert.True(editor.IsReady, editor.Problem);
        Assert.Equal(Ini("x", "7"), editor.Fix);
        dialog.Close();
    });

    /// <summary>As if reAL had been downloaded.</summary>
    private static void AddReal(TempDir t)
    {
        t.Pe(@"data\components\reAL\3.2.2\dsound.dll", text: "reAL.ini reAL-version:3.2.2");
        File.WriteAllText(t[@"data\components\reAL\3.2.2\release.json"], "{}");
    }

    [Fact]
    public Task SettingUpAllNamesTheGamesThatLackReDm() => ui.RunAsync(async (main, window, t) =>
    {
        AddReal(t);
        t.Pe(@"g\vdfs32g.dll");
        await main.Games.AddAsync(t.Pe(@"g\Gothic2.exe"));
        main.Ask = _ => true;
        main.Games.InstallAll.Execute(null);
        while (main.Games.Job.IsRunning) await Task.Delay(10);
        await Ui.ShownAsync();
        Assert.True(main.Games.Selected!.State.Engines.HasFlag(Engines.Real), main.Message);
        Assert.StartsWith("1 game set up.", main.Message);
        Assert.EndsWith($"{main.Games.Selected.Label}.", main.Message);
        Assert.Contains("Turn on reDM", main.Message);
    });

    [Fact]
    public Task GothicWithoutALoaderIsOfferedReDm() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t.Pe(@"g\Gothic2.exe");
        t.Pe(@"g\vdfs32g.dll");
        AddReal(t);
        Installer.Apply(new InstallRequest(exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null));
        await main.Games.AddAsync(exe);
        var game = main.Games.Selected!;
        await game.LookAsync();
        Assert.True(game.LacksReDm);
        main.Games.Part = GamePart.SetUp;
        await Ui.ShownAsync();
        Assert.Contains(Ui.All<Button>(window), b => b.IsVisible && b.Command == game.TurnReDmOn);
        await DoAsync(game, game.TurnReDmOn);
        await game.LookAsync();
        Assert.False(game.LacksReDm);
        Assert.True(main.Registered.IsReDmHere);
        Assert.Equal([Texts.T("Redirect DirectMusic to reDM")], main.Real.ForAllOfWindows);
        Assert.Contains("redm=true", File.ReadAllText(t[@"g\reAL.ini"]));
        // (reAL understands this as well)
        File.WriteAllText(t[@"g\reAL.ini"], "[default]\r\nredm=1\r\n");
        await game.LookAsync();
        Assert.False(game.LacksReDm);
        Assert.True(main.Settings.IsOwn(t[@"g\reAL.ini"]));

        // (another program is just writing the file)
        using (new FileStream(t[@"g\reAL.ini"], FileMode.Open, FileAccess.Write, FileShare.Read)) await game.LookAsync();
        await game.LookAsync();

        // its file goes: the game would be left without music
        File.Delete(t[@"data\registered\reDM.dll"]);
        await main.Real.CheckSystemAsync();
        Assert.False(main.Registered.IsReDmHere);
        Assert.Contains("• Redirect DirectMusic to reDM", main.Message);
        main.CloseMessage.Execute(null);
        await game.LookAsync();
        Assert.True(game.LacksReDm);
    });

    [Fact]
    public Task ALogOfARunWithReDmDoesNotHideThatItIsNeeded() => ui.RunAsync(async (main, window, t) =>
    {
        AddReal(t);
        var exe = t.Pe(@"g\Gothic2.exe");
        t.Pe(@"g\vdfs32g.dll");
        Installer.Apply(new InstallRequest(exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null));
        await main.Games.AddAsync(exe);
        var game = main.Games.Selected!;
        foreach (var redm in new[] { 1, 0 })
        {
            File.WriteAllText(t[@"g\reAL.log"], $"[1 1] reAL 3.3.1 (x) loaded into {exe}\n[1 1]   redm={redm} (set by x)\n");
            await game.LookAsync();
            Assert.Equal(redm == 1, game.LacksReDm);
        }
    });

    [Fact]
    public Task SettingsThatCannotBeReadComeBackByThemselves() => ui.RunAsync(async (main, window, t) =>
    {
        var exe = t.Pe(@"g\game.exe");
        var ini = t[@"g\reAL.ini"];
        File.WriteAllText(ini, "[default]\r\nlog=1\r\n");
        await main.Games.AddAsync(exe);
        var page = main.Real;
        await page.Loading;
        page.Show(main.Games.Selected!);
        await page.Loading;
        Assert.True(page.HasOptions && page.CanShowOnlyChanged);
        using (new FileStream(ini, FileMode.Open, FileAccess.Write, FileShare.None))
        {
            page.Load();
            await page.Loading;
            await Ui.ShownAsync();
            Assert.True(page.IsUnreadable);
            Assert.False(page.HasOptions);
            Assert.False(page.IsDirty);
            Assert.False(main.IsError, main.Message);
            Assert.NotNull(await main.Games.Selected!.CreateReportAsync());
            Assert.Contains("(cannot be read at the moment)", File.ReadAllText(t[@"data\logs\WiReWrap-report.txt"]));
        }
        while (!page.IsLoaded) await Task.Delay(50);
        Assert.True(page.HasOptions && page.CanShowOnlyChanged);
    });

    [Fact]
    public Task MissingInstrumentsAreNamedAndReDmGoesWithItsLastGame() => ui.RunAsync(async (main, window, t) =>
    {
        AddReal(t);
        var exe = t.Pe(@"g\System\Gothic2.exe");
        t.Pe(@"g\System\vdfs32g.dll");
        Installer.Apply(new InstallRequest(exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null));
        await main.Games.AddAsync(exe);
        var game = main.Games.Selected!;
        await game.LookAsync();
        Assert.DoesNotContain("instruments", game.LacksReDmText);
        Directory.CreateDirectory(t[@"g\_work\Data\Music\new"]);
        File.WriteAllBytes(t[@"g\_work\Data\Music\new\a.dls"], SoundLogTests.Dls(1, 2));
        await game.LookAsync();
        Assert.Contains("instruments will be missing", game.LacksReDmText);
        await DoAsync(game, game.TurnReDmOn);

        Directory.CreateDirectory(t[@"data\logs"]);
        File.WriteAllText(t[@"data\logs\reDM.log"], $"[1 1] reAL 3.3.1 (x) loaded into {exe}\n[1 1] music: synth refused a wave download (-4, 9 bytes)\n");
        await game.LookAsync();
        Assert.Contains(game.Checks, c => c.IsWarning && c.Text.StartsWith("reDM: reAL could not load some instruments"));

        var asked = new List<string>();
        main.Ask = q =>
        {
            asked.Add(q.Title);
            return true;
        };
        await DoAsync(game, game.Remove);
        while (main.Registered.IsReDmHere || game.Job.IsRunning) await Task.Delay(10);
        Assert.Equal("Turn off reDM for Windows too?", asked[^1]);
        Assert.Empty(main.Real.ForAllOfWindows);

        // set up anew, the logs of the run with reDM prove nothing
        File.WriteAllText(t[@"g\System\reAL.log"], $"[1 1] reAL 3.3.1 (x) loaded into {exe}\n[1 1]   redm=1 (set by x)\n");
        main.Ask = q => q.Title != "Turn on reDM?";
        game.UseReal = true;
        await DoAsync(game, game.Apply);
        Assert.True(game.CanTurnReDmOn);
        Assert.DoesNotContain(game.Checks, c => c.Text.StartsWith("reDM:"));
    });

    [Fact]
    public Task ReDmIsNotOfferedWhereWindowsPassesItOver() => ui.RunAsync(async (main, window, t) =>
    {
        t.Pe(@"g\vdfs32g.dll");
        var exe = t.Pe(@"g\Gothic2.exe");
        ModTests.AddResources(exe, "requireAdministrator");
        Installer.Apply(new InstallRequest(exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null));
        await main.Games.AddAsync(exe);
        var game = main.Games.Selected!;
        await game.LookAsync();
        Assert.True(game.LacksReDm);
        Assert.False(game.CanTurnReDmOn);
        Assert.Contains("ignores reDM", game.LacksReDmText);
        main.Games.Part = GamePart.SetUp;
        await Ui.ShownAsync();
        Assert.DoesNotContain(Ui.All<Button>(window), b => b.IsVisible && b.Command == game.TurnReDmOn);
    });

    [Fact]
    public Task ADownloadGoesOnAsLongAsSomebodyWantsIt() => ui.RunAsync(async (main, _, _) =>
    {
        var (one, two, download) = (new Job(main), new Job(main), new Job(main));
        var arrive = new TaskCompletionSource();
        Task Fetch() => download.RunOrThrowAsync("Downloading", () => arrive.Task.WaitAsync(download.Stop), canCancel: true);

        var fetch = Fetch();
        var (first, second) = (one.RunAsync("One", () => one.FollowAsync(download, fetch), canCancel: true), two.RunAsync("Two", () => two.FollowAsync(download, fetch), canCancel: true));
        one.Cancel();
        Assert.False(await first);
        Assert.True(download.IsRunning && two.IsRunning);
        arrive.SetResult();
        Assert.True(await second);

        // the last one who wants it ends it, but not if it was asked for on its own page
        arrive = new();
        fetch = Fetch();
        first = one.RunAsync("One", () => one.FollowAsync(download, fetch), canCancel: true);
        one.Cancel();
        Assert.False(await first);
        Assert.True(fetch.IsCanceled);
        fetch = Fetch();
        var page = download.WantAsync(fetch);
        first = one.RunAsync("One", () => one.FollowAsync(download, fetch), canCancel: true);
        one.Cancel();
        Assert.False(await first);
        Assert.False(fetch.IsCompleted);

        // cancelled there, whoever waits for it hears of it
        first = one.RunAsync("One", () => one.FollowAsync(download, fetch), canCancel: true);
        download.Cancel();
        Assert.False(await first);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => page);
        Assert.StartsWith("The download was cancelled elsewhere", main.Message);
        main.CloseMessage.Execute(null);
    });

    [Fact]
    public Task GamesInNoListDoNotShareWhatIsWrittenDown() => ui.RunAsync(async (main, _, t) =>
    {
        main.Settings.Own["same"] = new OwnGame("from before", []);
        await main.Games.AddAsync(t.Pe(@"Alpha\Same.exe"));
        await main.Games.AddAsync(t.Pe(@"Beta\Same.exe"));
        var (a, b) = (main.Games.Games.First(g => g.Folder.EndsWith("Alpha")), main.Games.Games.First(g => g.Folder.EndsWith("Beta")));
        Assert.Equal("from before", a.Fixes.Note);
        a.Fixes.Note = "only here";
        Assert.Equal(("only here", ""), (a.Fixes.Note, b.Fixes.Note));
        a.Fixes.Note = "";
        Assert.Empty(main.Settings.Own);
    });

    [Theory]
    [InlineData(true), InlineData(false)]
    public Task TwoProgramsWithOneFileGetBackWhatStoodThereAtFirst(bool isFirstFirst) => ui.RunAsync(async (main, _, t) =>
    {
        main.Ask = _ => true;
        File.WriteAllText(t["game.ini"], "[A]\r\nx=0\r\n");
        GameViewModel[] games = [await Of("One.exe", "1"), await Of("Two.exe", "2")];
        Assert.Contains("x=2", File.ReadAllText(t["game.ini"]));
        foreach (var g in isFirstFirst ? games : games.Reverse())
        {
            g.Remove.Execute(null);
            while (g.Job.IsRunning || g.Fixes.Applied.Count > 0) await Task.Delay(10);
        }
        Assert.Equal("[A]\r\nx=0\r\n", File.ReadAllText(t["game.ini"]));
        Assert.Empty(main.Settings.Fixes);

        async Task<GameViewModel> Of(string name, string value)
        {
            await main.Games.AddAsync(t.Pe(name));
            var g = main.Games.Selected!;
            await g.Fixes.PutAsync(null, new GameFix(FixStyle.Ini, @"{exe}\game.ini", "A", "x", value));
            (g.UseReal, g.UseOpenAl) = (false, false);
            g.Apply.Execute(null);
            while (g.Job.IsRunning || g.Fixes.Applied.Count == 0) await Task.Delay(10);
            return g;
        }
    });

    [Fact]
    public Task ADamagedPackageDoesNotHoldUpTheOthers() => ui.RunAsync(async (main, _, t) =>
    {
        main.Ask = _ => true;
        Directory.CreateDirectory(t["p"]);
        // (one by its name a package, so that it is opened in the folder as well)
        File.WriteAllText(t[@"p\Xidi-v1.zip"], "x");
        File.WriteAllBytes(t[@"p\reAL-9.0.zip"], Fake.Zip("reAL_winmm_bind reAL-version:9.0\0"u8, "reAL-9.0/dsound.dll"));
        foreach (var paths in new string[][] { [t["p"]], [t[@"p\Xidi-v1.zip"], t[@"p\reAL-9.0.zip"]] })
        {
            await main.Updates.TakeAsync(paths);
            Assert.True(main.IsError);
            Assert.Contains("Xidi-v1.zip is damaged", main.Message);
            Assert.Contains("reAL 9.0 ", main.Message);
            Assert.Equal("9.0", main.Store.InstalledVersion(ComponentKind.Real));
            main.CloseMessage.Execute(null);
        }
    });
}
