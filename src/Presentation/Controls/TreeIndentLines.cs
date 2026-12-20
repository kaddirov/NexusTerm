using System;
using System.Windows;
using System.Windows.Media;

namespace NexusTerm.Presentation.Controls;

/// <summary>
/// A high-performance custom control that draws the vertical and horizontal tree connection lines
/// directly on the visual context. This replaces nested ItemsControl templates for huge rendering speedups.
/// </summary>
public class TreeIndentLines : FrameworkElement
{
    public static readonly DependencyProperty AncestorHasNextProperty =
        DependencyProperty.Register(nameof(AncestorHasNext), typeof(object), typeof(TreeIndentLines),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty HasNextProperty =
        DependencyProperty.Register(nameof(HasNext), typeof(bool), typeof(TreeIndentLines),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsExpandedProperty =
        DependencyProperty.Register(nameof(IsExpanded), typeof(bool), typeof(TreeIndentLines),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DepthProperty =
        DependencyProperty.Register(nameof(Depth), typeof(int), typeof(TreeIndentLines),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty LineBrushProperty =
        DependencyProperty.Register(nameof(LineBrush), typeof(System.Windows.Media.Brush), typeof(TreeIndentLines),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Gets or sets the indicator of whether each ancestor at level i has a sibling following it.
    /// </summary>
    public object AncestorHasNext
    {
        get => GetValue(AncestorHasNextProperty);
        set => SetValue(AncestorHasNextProperty, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether this node has a sibling following it.
    /// </summary>
    public bool HasNext
    {
        get => (bool)GetValue(HasNextProperty);
        set => SetValue(HasNextProperty, value);
    }

    /// <summary>
    /// Gets or sets a value indicating whether this node's folder is expanded.
    /// </summary>
    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    /// <summary>
    /// Gets or sets the nesting depth of this node.
    /// </summary>
    public int Depth
    {
        get => (int)GetValue(DepthProperty);
        set => SetValue(DepthProperty, value);
    }

    /// <summary>
    /// Gets or sets the brush used to draw the connection lines.
    /// </summary>
    public System.Windows.Media.Brush LineBrush
    {
        get => (System.Windows.Media.Brush)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size availableSize)
    {
        // Width is determined by depth (10px per indent level + 10px for current level expander area)
        double width = (Depth + 1) * 10;
        double height = double.IsNaN(Height) ? 22 : Height;
        if (availableSize.Height > 0 && !double.IsInfinity(availableSize.Height))
        {
            height = availableSize.Height;
        }
        return new System.Windows.Size(width, height);
    }

    private System.Windows.Media.Pen? _cachedPen;
    private System.Windows.Media.Brush? _lastBrush;
    private static readonly System.Windows.Media.DashStyle SharedDashStyle;

    static TreeIndentLines()
    {
        SharedDashStyle = new System.Windows.Media.DashStyle(new double[] { 1, 3 }, 0);
        SharedDashStyle.Freeze();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var brush = LineBrush ?? System.Windows.Media.Brushes.Gray;
        if (_cachedPen == null || !ReferenceEquals(_lastBrush, brush))
        {
            _lastBrush = brush;
            var pen = new System.Windows.Media.Pen(brush, 1.0);
            pen.DashStyle = SharedDashStyle;
            if (pen.CanFreeze)
            {
                pen.Freeze();
            }
            _cachedPen = pen;
        }

        var penToUse = _cachedPen;

        double height = ActualHeight;
        double centerY = height / 2.0;

        // Snapping coordinates to device pixels (adding 0.5 offset for sharp 1px lines in WPF)
        var guidelines = new GuidelineSet();

        // 1. Ancestor vertical lines (up to Depth - 1)
        var ancestors = AncestorHasNext as bool[];
        int maxAncestors = Math.Min(Depth - 1, ancestors?.Length ?? 0);
        for (int i = 0; i < maxAncestors; i++)
        {
            if (ancestors![i])
            {
                double x = i * 10.0 + 5.0;
                guidelines.GuidelinesX.Add(x + 0.5);
            }
        }

        // 2. Immediate parent vertical line (at Depth - 1)
        double parentX = (Depth - 1) * 10.0 + 5.0;
        if (Depth > 0)
        {
            guidelines.GuidelinesX.Add(parentX + 0.5);
        }

        // 3. Current node vertical guide (at Depth, if expanded)
        double currentX = Depth * 10.0 + 5.0;
        if (IsExpanded)
        {
            guidelines.GuidelinesX.Add(currentX + 0.5);
        }

        guidelines.GuidelinesY.Add(centerY + 0.5);
        drawingContext.PushGuidelineSet(guidelines);

        // Draw ancestor vertical lines
        for (int i = 0; i < maxAncestors; i++)
        {
            if (ancestors![i])
            {
                double x = i * 10.0 + 5.0;
                drawingContext.DrawLine(penToUse, new System.Windows.Point(x, 0), new System.Windows.Point(x, height));
            }
        }

        // Draw parent vertical guide line and horizontal connection line
        if (Depth > 0)
        {
            double endY = HasNext ? height : centerY;
            drawingContext.DrawLine(penToUse, new System.Windows.Point(parentX, 0), new System.Windows.Point(parentX, endY));

            // Horizontal connection line
            drawingContext.DrawLine(penToUse, new System.Windows.Point(parentX, centerY), new System.Windows.Point(currentX, centerY));
        }

        // Draw current level guide if expanded (to connect to its children)
        if (IsExpanded)
        {
            drawingContext.DrawLine(penToUse, new System.Windows.Point(currentX, centerY), new System.Windows.Point(currentX, height));
        }

        drawingContext.Pop();
    }
}
