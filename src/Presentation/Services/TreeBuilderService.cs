// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: TreeBuilderService.cs
// Layer: Presentation
// Responsibility: Pure building, ordering, and flat list generation for SessionTreeNodeViewModel trees
// =====================================================================

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using NexusTerm.Domain.Models;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Handles construction of hierarchical session tree nodes and linear flattening for virtualized UI.
/// </summary>
public static class TreeBuilderService
{
    /// <summary>
    /// Builds the hierarchical tree of <see cref="SessionTreeNodeViewModel"/> from sessions and folder metadata.
    /// </summary>
    public static void BuildSessionTree(
        ObservableCollection<SessionTreeNodeViewModel> rootNodes,
        IEnumerable<Session> sessions,
        List<FolderMetadata>? folders,
        Dictionary<string, List<TreeOrderItemDto>>? treeOrder,
        Dictionary<string, string> folderMetadataCache)
    {
        var expandedPaths = new HashSet<string>();
        CollectExpandedPaths(rootNodes, expandedPaths);

        // Harvest current custom icons into cache
        HarvestFolderMetadataToCache(rootNodes, folderMetadataCache);

        rootNodes.Clear();

        // Build metadata map (cache + disk overlay)
        var folderMetadataMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kvp in folderMetadataCache)
        {
            folderMetadataMap[kvp.Key] = kvp.Value;
        }

        if (folders != null)
        {
            foreach (var f in folders)
            {
                if (!string.IsNullOrEmpty(f.Path) && !string.IsNullOrEmpty(f.IconKey))
                {
                    folderMetadataMap[f.Path] = f.IconKey;
                    folderMetadataCache[f.Path] = f.IconKey;
                }
            }
        }

        var sessionsList = sessions.OrderBy(s => s.FolderPath).ThenBy(s => s.Name).ToList();

        foreach (var session in sessionsList)
        {
            string iconKey = !string.IsNullOrEmpty(session.IconKey) ? session.IconKey : IconRegistry.GetProtocolIconKey(session.Protocol);
            var sessionNode = new SessionTreeNodeViewModel(session.Id, session.Name, iconKey, session.Host, session.Protocol, session.Port);

            if (string.IsNullOrEmpty(session.FolderPath))
            {
                rootNodes.Add(sessionNode);
            }
            else
            {
                var folderNode = EnsureFolderPath(rootNodes, session.FolderPath, folderMetadataMap);
                folderNode.Children.Add(sessionNode);
            }
        }

        // Recreate empty or custom folders
        if (folders != null)
        {
            foreach (var f in folders)
            {
                var node = EnsureFolderPath(rootNodes, f.Path, folderMetadataMap);
                if (node != null && !string.IsNullOrEmpty(f.IconKey))
                {
                    node.IconKey = f.IconKey;
                }
            }
        }

        RestoreExpandedPaths(rootNodes, expandedPaths);
        SortNodes(rootNodes, "", treeOrder);
    }

    /// <summary>
    /// Flattens visible hierarchical nodes into a linear list with indentation depth and tree connector flags.
    /// </summary>
    public static List<SessionTreeNodeViewModel> BuildFlatList(IEnumerable<SessionTreeNodeViewModel> rootNodes)
    {
        var flatList = new List<SessionTreeNodeViewModel>();
        var visibleRoots = rootNodes.Where(r => r.IsVisible).ToList();
        for (int i = 0; i < visibleRoots.Count; i++)
        {
            var root = visibleRoots[i];
            bool rootHasNext = (i < visibleRoots.Count - 1);
            AddNodeAndChildrenFlat(root, 0, flatList, new List<bool>(), rootHasNext);
        }
        return flatList;
    }

    public static SessionTreeNodeViewModel EnsureFolderPath(
        ObservableCollection<SessionTreeNodeViewModel> rootNodes,
        string folderPath,
        Dictionary<string, string>? folderMetadataMap = null)
    {
        var parts = folderPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var currentChildren = rootNodes;
        SessionTreeNodeViewModel? currentFolder = null;
        string builtPath = "";

        foreach (var part in parts)
        {
            builtPath = string.IsNullOrEmpty(builtPath) ? part : $"{builtPath}/{part}";
            var existing = currentChildren.FirstOrDefault(n => n.IsFolder && n.Name == part);

            if (existing == null)
            {
                string folderIconKey;
                if (folderMetadataMap != null && folderMetadataMap.TryGetValue(builtPath, out var customIcon) && !string.IsNullOrEmpty(customIcon))
                {
                    folderIconKey = customIcon;
                }
                else
                {
                    folderIconKey = SessionTreeNodeViewModel.GetFolderIconKey(part);
                }

                existing = new SessionTreeNodeViewModel(part, builtPath, folderIconKey) { IsExpanded = false };

                int insertIndex = 0;
                while (insertIndex < currentChildren.Count && currentChildren[insertIndex].IsFolder &&
                       string.Compare(currentChildren[insertIndex].Name, part, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    insertIndex++;
                }
                currentChildren.Insert(insertIndex, existing);
            }
            else if (folderMetadataMap != null && folderMetadataMap.TryGetValue(builtPath, out var customIcon) && !string.IsNullOrEmpty(customIcon))
            {
                existing.IconKey = customIcon;
            }

            currentFolder = existing;
            currentChildren = existing.Children;
        }
        return currentFolder!;
    }

    public static void SortNodes(
        ObservableCollection<SessionTreeNodeViewModel> nodes,
        string folderPath,
        Dictionary<string, List<TreeOrderItemDto>>? treeOrder)
    {
        if (treeOrder == null || !treeOrder.TryGetValue(folderPath, out var orderedItems))
        {
            var sorted = nodes.OrderBy(n => !n.IsFolder).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();
            nodes.Clear();
            foreach (var item in sorted)
            {
                nodes.Add(item);
            }

            return;
        }

        var itemIndexMap = new Dictionary<string, int>();
        for (int i = 0; i < orderedItems.Count; i++)
        {
            var key = $"{orderedItems[i].Type}:{orderedItems[i].Id}";
            if (!itemIndexMap.ContainsKey(key))
            {
                itemIndexMap[key] = i;
            }
        }

        var sortedNodes = nodes.OrderBy(n =>
        {
            var key = n.IsFolder ? $"Folder:{n.Name}" : $"Session:{n.SessionId}";
            if (itemIndexMap.TryGetValue(key, out var index))
            {
                return index;
            }

            return int.MaxValue;
        }).ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();

        nodes.Clear();
        foreach (var item in sortedNodes)
        {
            nodes.Add(item);
        }

        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            SortNodes(node.Children, node.FolderPath, treeOrder);
        }
    }

    public static void CollectExpandedPaths(IEnumerable<SessionTreeNodeViewModel> nodes, HashSet<string> expandedPaths)
    {
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            if (node.IsExpanded)
            {
                expandedPaths.Add(node.FolderPath);
            }

            CollectExpandedPaths(node.Children, expandedPaths);
        }
    }

    public static void RestoreExpandedPaths(IEnumerable<SessionTreeNodeViewModel> nodes, HashSet<string> expandedPaths)
    {
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            if (expandedPaths.Contains(node.FolderPath))
            {
                node.IsExpanded = true;
            }

            RestoreExpandedPaths(node.Children, expandedPaths);
        }
    }

    public static void HarvestFolderMetadataToCache(IEnumerable<SessionTreeNodeViewModel> nodes, Dictionary<string, string> cache)
    {
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            if (!string.IsNullOrEmpty(node.FolderPath) && !string.IsNullOrEmpty(node.IconKey))
            {
                cache[node.FolderPath] = node.IconKey;
            }
            HarvestFolderMetadataToCache(node.Children, cache);
        }
    }

    private static void AddNodeAndChildrenFlat(
        SessionTreeNodeViewModel node,
        int depth,
        List<SessionTreeNodeViewModel> flatList,
        List<bool> ancestorHasNext,
        bool hasNext)
    {
        node.Depth = depth;
        node.AncestorHasNext = ancestorHasNext.ToArray();
        node.HasNext = hasNext;

        if (!node.IsVisible)
        {
            return;
        }

        flatList.Add(node);

        if (node.IsFolder && node.IsExpanded)
        {
            var visibleChildren = node.Children.Where(c => c.IsVisible).ToList();
            for (int i = 0; i < visibleChildren.Count; i++)
            {
                var child = visibleChildren[i];
                bool childHasNext = (i < visibleChildren.Count - 1);

                var childAncestorHasNext = new List<bool>(ancestorHasNext) { hasNext };
                AddNodeAndChildrenFlat(child, depth + 1, flatList, childAncestorHasNext, childHasNext);
            }
        }
    }

    public static void GetVisibleDescendantsFlat(
        SessionTreeNodeViewModel parentNode,
        List<SessionTreeNodeViewModel> flatList,
        List<bool> parentAncestorHasNext,
        bool parentHasNext)
    {
        var visibleChildren = parentNode.Children.Where(c => c.IsVisible).ToList();
        for (int i = 0; i < visibleChildren.Count; i++)
        {
            var child = visibleChildren[i];
            bool childHasNext = (i < visibleChildren.Count - 1);

            child.Depth = parentNode.Depth + 1;
            var childAncestorHasNext = new List<bool>(parentAncestorHasNext) { parentHasNext };
            child.AncestorHasNext = childAncestorHasNext.ToArray();
            child.HasNext = childHasNext;

            flatList.Add(child);

            if (child.IsFolder && child.IsExpanded)
            {
                GetVisibleDescendantsFlat(child, flatList, childAncestorHasNext, childHasNext);
            }
        }
    }
}
