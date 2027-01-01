using System.Windows.Input;
using WiReWrap.Core;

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
    public Task Ended => _done?.Task ?? Task.CompletedTask;

    // ---------------------------------------------------------------- cancelling

    private CancellationTokenSource? _stop;
    /// <summary>Set when the user no longer wants the work.</summary>
    public CancellationToken Stop => _stop?.Token ?? CancellationToken.None;

    private bool _canCancel;
    /// <summary>Only while nothing is being changed: that is always brought to its end.</summary>
    public bool CanCancel { get => _canCancel; set => Set(ref _canCancel, value); }
    public ICommand CancelCommand => field ??= new Command(Cancel);

    public void Cancel()
    {
        if (!CanCancel) return;
        CanCancel = false;
        _stop?.Cancel();
    }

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
    public async Task RunOrThrowAsync(string text, Func<Task> work, bool canCancel = false)
    {
        while (IsRunning) await Ended;
        var done = _done = new TaskCompletionSource();
        Text = text;
        Progress = 0;
        _stop = new CancellationTokenSource();
        CanCancel = canCancel;
        Changed();
        try { await work(); }
        finally
        {
            _done = null;
            CanCancel = false;
            Changed();
            done.SetResult();
        }
    }

    /// <summary>Runs the work unless some is running here; trouble ends in the message line. True if it went through.</summary>
    public async Task<bool> RunAsync(string text, Func<Task> work, bool canCancel = false)
    {
        if (IsRunning) return false;
        try
        {
            await RunOrThrowAsync(text, work, canCancel);
            return true;
        }
        catch (Exception e) when (IsUsersWish(e)) { return false; }
        catch (Exception e)
        {
            main.Fail(e, text);
            return false;
        }
    }

    /// <summary>The user has said no or has cancelled.</summary>
    public static bool IsUsersWish(Exception e) => e is DeclinedException or OperationCanceledException;

    /// <summary>How many want this work. It is only cancelled for all when the last of them no longer does.</summary>
    private int _wantedBy;

    /// <summary>Counts whoever has asked for the work here, and not through another job.</summary>
    public async Task WantAsync(Task task)
    {
        _wantedBy++;
        try { await task; }
        finally { _wantedBy--; }
    }

    /// <summary>
    /// Shows another job's text and progress here until the task, which is part of it, is done. Cancelled here, the other
    /// goes on as long as somebody else wants it.
    /// </summary>
    public async Task FollowAsync(Job other, Task task)
    {
        var (text, canCancel) = (Text, CanCancel);
        void Copy(object? s, EventArgs e) => (Text, Progress, CanCancel) = (other.Text, other.Progress, other.CanCancel && !Stop.IsCancellationRequested);
        other.PropertyChanged += Copy;
        other._wantedBy++;
        Copy(null, EventArgs.Empty);
        try
        {
            try { await task.WaitAsync(Stop); }
            catch (OperationCanceledException) when (Stop.IsCancellationRequested && !task.IsCompleted)
            {
                if (other._wantedBy > 1) throw;
                other.Cancel();
                await task;
            }
            catch (OperationCanceledException) when (!Stop.IsCancellationRequested) { throw new UserException(Texts.T("The download was cancelled elsewhere. Please try again.")); }
        }
        finally
        {
            other.PropertyChanged -= Copy;
            other._wantedBy--;
            (Text, Progress, CanCancel) = (text, 0, canCancel && !Stop.IsCancellationRequested);
        }
    }

    private void Changed()
    {
        RaiseAll(nameof(IsRunning), nameof(IsIdle));
        CommandManager.InvalidateRequerySuggested();
    }
}
