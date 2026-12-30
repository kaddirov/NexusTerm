using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NexusTerm.Presentation.Core;

/// <summary>
/// A command whose sole purpose is to relay its functionality to other
/// objects by invoking async delegates. The default return value for the CanExecute
/// method is 'true'. Protects against async void crashes.
/// </summary>
public class AsyncRelayCommand : ICommand
{
    private readonly Func<object?, Task> _execute;
    private readonly Predicate<object?>? _canExecute;
    private readonly Action<Exception>? _onException;
    private bool _isExecuting;

    /// <summary>
    /// Initializes a new instance of the AsyncRelayCommand class that can always execute.
    /// </summary>
    /// <param name="execute">The async execution logic.</param>
    /// <param name="onException">Optional global exception handler.</param>
    public AsyncRelayCommand(Func<object?, Task> execute, Action<Exception>? onException = null)
        : this(execute, null, onException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the AsyncRelayCommand class that can always execute, taking a parameterless delegate.
    /// </summary>
    public AsyncRelayCommand(Func<Task> execute, Action<Exception>? onException = null)
        : this(_ => execute(), null, onException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the AsyncRelayCommand class.
    /// </summary>
    /// <param name="execute">The execution logic.</param>
    /// <param name="canExecute">The execution status logic.</param>
    /// <param name="onException">Optional global exception handler.</param>
    public AsyncRelayCommand(Func<object?, Task> execute, Predicate<object?>? canExecute, Action<Exception>? onException = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
        _onException = onException;
    }

    /// <summary>
    /// Initializes a new instance of the AsyncRelayCommand class taking a parameterless delegate.
    /// </summary>
    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute, Action<Exception>? onException = null)
        : this(_ => execute(), canExecute == null ? null : _ => canExecute(), onException)
    {
    }

    /// <summary>
    /// Occurs when changes occur that affect whether or not the command should execute.
    /// </summary>
    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    /// <summary>
    /// Defines the method that determines whether the command can execute in its current state.
    /// </summary>
    public bool CanExecute(object? parameter)
    {
        return !_isExecuting && (_canExecute == null || _canExecute(parameter));
    }

    /// <summary>
    /// Defines the method to be called when the command is invoked.
    /// </summary>
    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        _isExecuting = true;
        RaiseCanExecuteChanged();

        try
        {
            await _execute(parameter);
        }
        catch (Exception ex)
        {
            if (_onException != null)
            {
                _onException(ex);
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"AsyncRelayCommand Exception: {ex}");
                NexusTerm.Presentation.Views.CustomMessageBox.Show($"Une erreur est survenue :\n\n{ex.Message}", "Erreur Inattendue", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }
        finally
        {
            _isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged()
    {
        CommandManager.InvalidateRequerySuggested();
    }
}
