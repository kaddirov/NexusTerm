using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Xaml.Behaviors;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Behaviors;

/// <summary>
/// Behavior to handle Drag and Drop for ListBox specialized for SessionTreeNodeViewModel.
/// </summary>
public class ListBoxDragDropBehavior : Behavior<System.Windows.Controls.ListBox>
{
    private System.Windows.Point _lastMouseDown;

    public static readonly DependencyProperty MoveCommandProperty = DependencyProperty.Register(
        nameof(MoveCommand), typeof(ICommand), typeof(ListBoxDragDropBehavior), new PropertyMetadata(null));

    public ICommand MoveCommand
    {
        get => (ICommand)GetValue(MoveCommandProperty);
        set => SetValue(MoveCommandProperty, value);
    }

    private SessionTreeNodeViewModel? _currentDragOverNode;

    protected override void OnAttached()
    {
        base.OnAttached();
        AssociatedObject.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
        AssociatedObject.MouseMove += OnMouseMove;
        AssociatedObject.DragEnter += OnDragEnter;
        AssociatedObject.DragOver += OnDragOver;
        AssociatedObject.DragLeave += OnDragLeave;
        AssociatedObject.Drop += OnDrop;
        AssociatedObject.AllowDrop = true;
    }

    protected override void OnDetaching()
    {
        base.OnDetaching();
        AssociatedObject.PreviewMouseLeftButtonDown -= OnPreviewMouseLeftButtonDown;
        AssociatedObject.MouseMove -= OnMouseMove;
        AssociatedObject.DragEnter -= OnDragEnter;
        AssociatedObject.DragOver -= OnDragOver;
        AssociatedObject.DragLeave -= OnDragLeave;
        AssociatedObject.Drop -= OnDrop;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _lastMouseDown = e.GetPosition(AssociatedObject);
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            System.Windows.Point currentPosition = e.GetPosition(AssociatedObject);

            if (Math.Abs(currentPosition.X - _lastMouseDown.X) > SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(currentPosition.Y - _lastMouseDown.Y) > SystemParameters.MinimumVerticalDragDistance)
            {
                var listBoxItem = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
                if (listBoxItem != null)
                {
                    var draggedItem = listBoxItem.DataContext as SessionTreeNodeViewModel;
                    if (draggedItem != null)
                    {
                        // If the dragged item is selected and there are other selected items, drag the collection
                        var selectedItems = new System.Collections.Generic.List<SessionTreeNodeViewModel>();
                        if (draggedItem.IsSelected)
                        {
                            foreach (var item in AssociatedObject.SelectedItems)
                            {
                                if (item is SessionTreeNodeViewModel node)
                                {
                                    selectedItems.Add(node);
                                }
                            }
                        }
                        
                        if (selectedItems.Count > 1)
                        {
                            DragDrop.DoDragDrop(listBoxItem, selectedItems, System.Windows.DragDropEffects.Move);
                        }
                        else
                        {
                            DragDrop.DoDragDrop(listBoxItem, draggedItem, System.Windows.DragDropEffects.Move);
                        }
                    }
                }
            }
        }
    }

    private void OnDragEnter(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(SessionTreeNodeViewModel)) &&
            !e.Data.GetDataPresent(typeof(System.Collections.Generic.List<SessionTreeNodeViewModel>)))
        {
            e.Effects = System.Windows.DragDropEffects.None;
        }
    }

    private void OnDragLeave(object sender, System.Windows.DragEventArgs e)
    {
        ResetDragOverState();
    }

    private void ResetDragOverState()
    {
        if (_currentDragOverNode != null)
        {
            _currentDragOverNode.IsDragOver = false;
            _currentDragOverNode.DragOverPosition = null;
            _currentDragOverNode = null;
        }
    }

    private void OnDragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = System.Windows.DragDropEffects.None;

        if (e.Data.GetDataPresent(typeof(SessionTreeNodeViewModel)) ||
            e.Data.GetDataPresent(typeof(System.Collections.Generic.List<SessionTreeNodeViewModel>)))
        {
            var listBoxItem = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
            if (listBoxItem != null)
            {
                var targetNode = listBoxItem.DataContext as SessionTreeNodeViewModel;
                if (targetNode != null)
                {
                    e.Effects = System.Windows.DragDropEffects.Move;

                    // Calcul de la position de drag
                    var mousePos = e.GetPosition(listBoxItem);
                    double height = listBoxItem.ActualHeight;
                    DragDropPosition position = DragDropPosition.Inside;

                    if (targetNode.IsFolder)
                    {
                        if (mousePos.Y < height * 0.25)
                        {
                            position = DragDropPosition.Before;
                        }
                        else if (mousePos.Y > height * 0.75)
                        {
                            position = DragDropPosition.After;
                        }
                        else
                        {
                            position = DragDropPosition.Inside;
                        }
                    }
                    else
                    {
                        if (mousePos.Y < height * 0.5)
                        {
                            position = DragDropPosition.Before;
                        }
                        else
                        {
                            position = DragDropPosition.After;
                        }
                    }

                    if (_currentDragOverNode != targetNode)
                    {
                        ResetDragOverState();
                        _currentDragOverNode = targetNode;
                        _currentDragOverNode.IsDragOver = true;
                    }
                    
                    if (_currentDragOverNode != null)
                    {
                        _currentDragOverNode.DragOverPosition = position;
                    }
                }
                else
                {
                    ResetDragOverState();
                }
            }
            else
            {
                // Dropping on empty space (root)
                ResetDragOverState();
                e.Effects = System.Windows.DragDropEffects.Move;
            }
        }
        else
        {
            ResetDragOverState();
        }
        e.Handled = true;
    }

    private void OnDrop(object sender, System.Windows.DragEventArgs e)
    {
        ResetDragOverState();

        var sourceNodes = new System.Collections.Generic.List<SessionTreeNodeViewModel>();
        if (e.Data.GetDataPresent(typeof(SessionTreeNodeViewModel)))
        {
            if (e.Data.GetData(typeof(SessionTreeNodeViewModel)) is SessionTreeNodeViewModel node)
            {
                sourceNodes.Add(node);
            }
        }
        else if (e.Data.GetDataPresent(typeof(System.Collections.Generic.List<SessionTreeNodeViewModel>)))
        {
            if (e.Data.GetData(typeof(System.Collections.Generic.List<SessionTreeNodeViewModel>)) is System.Collections.Generic.List<SessionTreeNodeViewModel> list)
            {
                sourceNodes.AddRange(list);
            }
        }

        if (sourceNodes.Count == 0) return;

        var listBoxItem = FindAncestor<ListBoxItem>((DependencyObject)e.OriginalSource);
        SessionTreeNodeViewModel? targetNode = null;
        DragDropPosition position = DragDropPosition.Inside;

        if (listBoxItem != null)
        {
            targetNode = listBoxItem.DataContext as SessionTreeNodeViewModel;
            if (targetNode != null)
            {
                var mousePos = e.GetPosition(listBoxItem);
                double height = listBoxItem.ActualHeight;

                if (targetNode.IsFolder)
                {
                    if (mousePos.Y < height * 0.25)
                    {
                        position = DragDropPosition.Before;
                    }
                    else if (mousePos.Y > height * 0.75)
                    {
                        position = DragDropPosition.After;
                    }
                    else
                    {
                        position = DragDropPosition.Inside;
                    }
                }
                else
                {
                    if (mousePos.Y < height * 0.5)
                    {
                        position = DragDropPosition.Before;
                    }
                    else
                    {
                        position = DragDropPosition.After;
                    }
                }
            }
        }

        // We execute MoveCommand for each dragged node, or pass the list if supported.
        // For simplicity and matching current Command signature, we loop over the dragged items.
        if (MoveCommand != null)
        {
            foreach (var srcNode in sourceNodes)
            {
                var args = new TreeDragDropArgs(srcNode, targetNode, position);
                if (MoveCommand.CanExecute(args))
                {
                    MoveCommand.Execute(args);
                }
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
