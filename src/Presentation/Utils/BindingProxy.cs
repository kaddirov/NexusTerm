using System.Windows;

namespace NexusTerm.Presentation.Utils;

/// <summary>
/// A helper class to allow shared resources (like ContextMenus) to bind to a ViewModel
/// that is not in their direct visual tree ancestry.
/// </summary>
public class BindingProxy : Freezable
{
    protected override Freezable CreateInstanceCore()
    {
        return new BindingProxy();
    }

    public object Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register("Data", typeof(object), typeof(BindingProxy), new PropertyMetadata(null));
}
