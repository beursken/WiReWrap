using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace WiReWrap.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void RaiseAll(params string[] names)
    {
        foreach (var n in names) Raise(n);
    }

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed class Command(Action<object?> run, Func<bool>? can = null) : ICommand
{
    public Command(Action run, Func<bool>? can = null) : this(_ => run(), can) { }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? p) => can?.Invoke() ?? true;
    public void Execute(object? p) => run(p);
}

internal static class Tasks
{
    /// <summary>
    /// Starts work that nobody waits for. Trouble that is not dealt with there reaches the window at once, which shows it
    /// and notes it down; a task that is simply dropped would keep it to itself. To be called on the window's thread.
    /// </summary>
    public static async void Go(this Task work)
    {
        try { await work; }
        catch (Exception e) when (Job.IsUsersWish(e)) { }
    }
}
