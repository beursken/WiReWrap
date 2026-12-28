namespace WiReWrap.ViewModels;

/// <summary>The user has said no: the work ends, and there is nothing to complain about.</summary>
public sealed class DeclinedException(string message) : Exception(message);

/// <summary>
/// The work of one part of the window: its text and progress are shown there, and only that part waits for it. The
/// work itself is a task that leaves the window's thread; whatever is set here is set on the window's thread.
/// </summary>
public sealed class Job(MainViewModel main) : ObservableObject
{
    private TaskCompletionSource? _done;

    private string _text = "";
    public string Text { get => _text; set => Set(ref _text, value); }

    private double _progress;
    public double Progress { get => _progress; set { if (Set(ref _progress, value)) Raise(nameof(IsIndeterminate)); } }
    public bool IsIndeterminate => Progress is <= 0 or >= 1;

    public bool IsRunning => _done is not null;
    public bool IsIdle => _done is null;

    /// <summary>For work on another thread. Reports that arrive after the end are dropped.</summary>
    public IProgress<double> Reporter
    {
        get
        {
            var mine = _done;
            return new Progress<double>(p => { if (mine is not null && mine == _done) Progress = p; });
        }
    }

    /// <summary>Runs the work, after what is running here already; trouble goes to the caller.</summary>
    public async Task RunOrThrowAsync(string text, Func<Task> work)
    {
        while (_done is { } running) await running.Task;
        var done = _done = new TaskCompletionSource();
        Text = text;
        Progress = 0;
        Changed();
        try { await work(); }
        finally
        {
            _done = null;
            Changed();
            done.SetResult();
        }
    }

    /// <summary>Runs the work unless some is running here; trouble ends in the message line. True if it went through.</summary>
    public async Task<bool> RunAsync(string text, Func<Task> work)
    {
        if (IsRunning) return false;
        try
        {
            await RunOrThrowAsync(text, work);
            return true;
        }
        catch (DeclinedException) { return false; }
        catch (Exception e)
        {
            main.Tell(e.Message, true);
            return false;
        }
    }

    /// <summary>Shows another job's text and progress here until the task, which is part of it, is done.</summary>
    public async Task FollowAsync(Job other, Task task)
    {
        var text = Text;
        void Copy(object? s, EventArgs e) => (Text, Progress) = (other.Text, other.Progress);
        other.PropertyChanged += Copy;
        try { await task; }
        finally
        {
            other.PropertyChanged -= Copy;
            (Text, Progress) = (text, 0);
        }
    }

    private void Changed()
    {
        Raise(nameof(IsRunning));
        Raise(nameof(IsIdle));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }
}
