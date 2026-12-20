namespace NexusTerm.Presentation.ViewModels;

public enum DragDropPosition
{
    Before,
    After,
    Inside
}

public class TreeDragDropArgs
{
    public SessionTreeNodeViewModel SourceNode { get; }
    public SessionTreeNodeViewModel? TargetNode { get; }
    public DragDropPosition Position { get; }

    public TreeDragDropArgs(SessionTreeNodeViewModel sourceNode, SessionTreeNodeViewModel? targetNode, DragDropPosition position)
    {
        SourceNode = sourceNode;
        TargetNode = targetNode;
        Position = position;
    }
}
