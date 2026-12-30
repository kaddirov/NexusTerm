using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Xaml.Behaviors;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Behaviors;

/// <summary>
/// Behavior to handle DoubleClick for ListBox items.
/// </summary>
public class ListBoxDoubleClickBehavior : Behavior<System.Windows.Controls.ListBox>
{
    public static readonly DependencyProperty ConnectCommandProperty = DependencyProperty.Register(
        nameof(ConnectCommand), typeof(ICommand), typeof(ListBoxDoubleClickBehavior), new PropertyMetadata(null));

    public ICommand ConnectCommand
    {
        get => (ICommand)GetValue(ConnectCommandProperty);
        set => SetValue(ConnectCommandProperty, value);
    }

    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.PreviewMouseDoubleClick += OnPreviewMouseDoubleClick;
    }

    protected override void OnDetaching()
    {
        base.OnDetaching();
        AssociatedObject.PreviewMouseDoubleClick -= OnPreviewMouseDoubleClick;
    }

    private void OnPreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var clickedListBoxItem = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        if (clickedListBoxItem == null)
        {
            return;
        }

        var clickedNode = clickedListBoxItem.DataContext as SessionTreeNodeViewModel;
        if (clickedNode == null)
        {
            return;
        }

        if (clickedNode.IsFolder)
        {
            clickedNode.IsExpanded = !clickedNode.IsExpanded;
            e.Handled = true;
        }
        else
        {
            if (ConnectCommand != null && ConnectCommand.CanExecute(clickedNode))
            {
                ConnectCommand.Execute(clickedNode);
                e.Handled = true;
            }
        }
    }

    private static T? FindAncestor<T>(DependencyObject current) where T : DependencyObject
    {
        do
        {
            if (current is T ancestor)
            {
                return ancestor;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        while (current != null);
        return null;
    }
}
