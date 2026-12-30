// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: TreeFilterService.cs
// Layer: Presentation
// Responsibility: Pure filtering and search visibility logic for SessionTreeNodeViewModel trees
// =====================================================================

using System;
using System.Collections.Generic;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Provides recursive filtering and visibility updates for session tree nodes.
/// </summary>
public static class TreeFilterService
{
    /// <summary>
    /// Resets visibility of all nodes and their descendants to true.
    /// </summary>
    public static void ResetVisibility(IEnumerable<SessionTreeNodeViewModel> nodes)
    {
        foreach (var node in nodes)
        {
            node.IsVisible = true;
            if (node.IsFolder)
            {
                ResetVisibility(node.Children);
            }
        }
    }

    /// <summary>
    /// Filters tree nodes recursively by name or host, updating IsVisible and expanding matching branches.
    /// </summary>
    /// <param name="node">Node to filter.</param>
    /// <param name="filter">Search filter query string.</param>
    /// <returns>True if node or any child matched the filter, false otherwise.</returns>
    public static bool UpdateNodeVisibility(SessionTreeNodeViewModel node, string filter)
    {
        if (node == null)
        {
            return false;
        }

        bool isMatch = (node.Name != null && node.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) ||
                       (!node.IsFolder && node.Host != null && node.Host.Contains(filter, StringComparison.OrdinalIgnoreCase));

        if (node.IsFolder)
        {
            bool hasVisibleChildren = false;
            foreach (var child in node.Children)
            {
                if (UpdateNodeVisibility(child, filter))
                {
                    hasVisibleChildren = true;
                }
            }

            node.IsVisible = isMatch || hasVisibleChildren;

            // Auto-expand folder if it has matching children
            if (hasVisibleChildren && !string.IsNullOrEmpty(filter))
            {
                node.IsExpanded = true;
            }

            return node.IsVisible;
        }

        node.IsVisible = isMatch;
        return isMatch;
    }
}
