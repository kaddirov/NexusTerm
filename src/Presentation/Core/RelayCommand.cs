using System.Windows.Input;

namespace NexusTerm.Presentation.Core;

/// <summary>
/// A reusable ICommand implementation for MVVM binding.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
        : this(_ => execute(), canExecute != null ? _ => canExecute() : null)
    {
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
    {
        return _canExecute == null || _canExecute(parameter);
    }

    public void Execute(object? parameter)
    {
        _execute(parameter);
    }

    /// <summary>
    /// Forces re-evaluation of CanExecute for all commands.
    /// </summary>
    public static void RaiseCanExecuteChanged()
    {
        CommandManager.InvalidateRequerySuggested();
    }
}


/// <summary>
/// A generic async-aware ICommand implementation.
/// </summary>
public sealed class AsyncRelayCommand<T> : ICommand
{
    private readonly Func<T?, Task> _execute;
    private readonly Func<T?, bool>? _canExecute;
    private bool _isExecuting;

    public AsyncRelayCommand(Func<T?, Task> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
    {
        if (_isExecuting)
        {
            return false;
        }

        if (parameter == null && !typeof(T).IsValueType)
        {
            return _canExecute == null || _canExecute(default);
        }

        return _canExecute == null || (parameter is T t && _canExecute(t));
    }

    public async void Execute(object? parameter)
    {
        if (_isExecuting)
        {
            return;
        }

        T? value = default;
        if (parameter is T t)
        {
            value = t;
        }
        else if (parameter == null && !typeof(T).IsValueType)
        {
            value = default;
        }

        _isExecuting = true;
        RelayCommand.RaiseCanExecuteChanged();

        try
        {
            await _execute(value);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Async Command Execution Error: {ex}");
            NexusTerm.Presentation.Views.CustomMessageBox.Show($"Une erreur inattendue est survenue:\n\n{ex.Message}",
                "Erreur", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
        finally
        {
            _isExecuting = false;
            RelayCommand.RaiseCanExecuteChanged();
        }
    }
}

/// <summary>
/// A generic ICommand implementation.
/// </summary>
public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Func<T?, bool>? _canExecute;

    public RelayCommand(Action<T?> execute, Func<T?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
    {
        if (parameter == null && !typeof(T).IsValueType)
        {
            return _canExecute == null || _canExecute(default);
        }

        return _canExecute == null || (parameter is T t && _canExecute(t));
    }

    public void Execute(object? parameter)
    {
        if (parameter is T t)
        {
            _execute(t);
        }
        else if (parameter == null && !typeof(T).IsValueType)
        {
            _execute(default);
        }
    }
}
