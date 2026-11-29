using System.Windows.Input;
using System.Windows.Threading;

namespace TextScope.App.Commands;

/// <summary>Synchronous <see cref="ICommand"/> implementation.</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute is null ? null : _ => canExecute())
    {
    }

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// Asynchronous command: prevents re-entry while running and always notifies the UI about the
/// execution state. Notifications are marshalled to the dispatcher that started the command,
/// so a command that was started on the UI thread never touches WPF controls from a worker
/// thread even when the awaited operation does not capture a synchronisation context.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _isExecuting;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool IsExecuting => _isExecuting;

    public bool CanExecute(object? parameter) => !_isExecuting && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        var dispatcher = Dispatcher.CurrentDispatcher;
        _isExecuting = true;
        Notify(dispatcher);
        try
        {
            await _execute().ConfigureAwait(true);
        }
        finally
        {
            _isExecuting = false;
            Notify(dispatcher);
        }
    }

    public void RaiseCanExecuteChanged() =>
        Notify(Dispatcher.CurrentDispatcher);

    private void Notify(Dispatcher dispatcher)
    {
        void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);

        if (dispatcher.CheckAccess())
        {
            Raise();
        }
        else
        {
            dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(Raise));
        }
    }
}
