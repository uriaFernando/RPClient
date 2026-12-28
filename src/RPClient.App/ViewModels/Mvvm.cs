using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace RPClient.App.ViewModels;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));

    /// <summary>Avisa de que cualquier propiedad puede haber cambiado.</summary>
    protected void RaiseAll() => PropertyChanged?.Invoke(this, new(string.Empty));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed class Command(Action<object?> run) : ICommand
{
    public Command(Action run) : this(_ => run()) { }

    // Los botones que no proceden se ocultan o se desactivan con enlaces, no con CanExecute.
    public event EventHandler? CanExecuteChanged
    {
        add { /* Nunca cambia. */ }
        remove { /* Nunca cambia. */ }
    }

    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => run(parameter);
}
