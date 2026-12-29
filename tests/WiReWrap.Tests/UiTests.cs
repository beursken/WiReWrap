using System.Windows;
using System.Windows.Automation.Peers;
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
    public Task ANoteStaysWhileItIsBeingWritten() => ui.RunAsync(async (main, window, t) =>
    {
        var (game, file) = await AddGameAsync(main, t);
        await game.Fixes.PutAsync(null, Ini("x", "5"));
        main.Games.Part = GamePart.Settings;
        await Ui.ShownAsync();
        var note = Ui.All<TextBox>(window).Single(b => b.IsVisible && b.AcceptsReturn && !b.IsReadOnly);
        note.Text = "half a no";

        // (the program looks at the game every other second)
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

    [Theory]
    [InlineData("Do it", true)]
    [InlineData("Leave it", false)]
    public Task AQuestionIsAnswered(string button, bool answer) => ui.RunAsync(async (main, window, t) =>
    {
        _ = window.Dispatcher.InvokeAsync(async () =>
        {
            await Ui.ShownAsync();
            var dialog = Application.Current.Windows.OfType<QuestionWindow>().Single();
            Assert.Same(window, dialog.Owner);
            var b = Ui.All<Button>(dialog).Single(b => button.Equals(b.Content));
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            if (dialog.IsVisible) dialog.Close();
        });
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
}
