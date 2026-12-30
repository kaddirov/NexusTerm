// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: TreeOperationsService.cs
// Layer: Presentation
// Responsibility: Encapsulates structural manipulations, folder hierarchy modifications,
//                reparenting, and recursive session tree mutations.
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Service providing tree mutation operations (move, reparent, rename, delete, recursive updates).
/// </summary>
public sealed class TreeOperationsService
{
    private readonly ISessionRepository _repository;

    public TreeOperationsService(ISessionRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    /// <summary>
    /// Checks whether a node is equal to or a descendant of the target parent node.
    /// </summary>
    public bool IsDescendantOf(
        SessionTreeNodeViewModel child,
        SessionTreeNodeViewModel parent,
        ObservableCollection<SessionTreeNodeViewModel> rootNodes)
    {
        if (child == parent)
        {
            return true;
        }

        var current = child;
        while (true)
        {
            var (_, parentNode) = FindParentCollection(rootNodes, current);
            if (parentNode == null)
            {
                break;
            }

            if (parentNode == parent)
            {
                return true;
            }

            current = parentNode;
        }
        return false;
    }

    /// <summary>
    /// Finds the containing collection and immediate parent node for a given tree item.
    /// </summary>
    public (ObservableCollection<SessionTreeNodeViewModel>? Collection, SessionTreeNodeViewModel? ParentNode) FindParentCollection(
        ObservableCollection<SessionTreeNodeViewModel> rootNodes,
        SessionTreeNodeViewModel node)
    {
        if (rootNodes.Contains(node))
        {
            return (rootNodes, null);
        }

        return FindParentCollectionRecursive(rootNodes, node);
    }

    private (ObservableCollection<SessionTreeNodeViewModel>? Collection, SessionTreeNodeViewModel? ParentNode) FindParentCollectionRecursive(
        IEnumerable<SessionTreeNodeViewModel> nodes,
        SessionTreeNodeViewModel target)
    {
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            if (node.Children.Contains(target))
            {
                return (node.Children, node);
            }

            var found = FindParentCollectionRecursive(node.Children, target);
            if (found.Collection != null)
            {
                return found;
            }
        }
        return (null, null);
    }

    /// <summary>
    /// Removes a node from either the root collection or nested child collections.
    /// </summary>
    public void RemoveNodeFromTree(ObservableCollection<SessionTreeNodeViewModel> nodes, SessionTreeNodeViewModel target)
    {
        if (nodes.Contains(target)) { nodes.Remove(target); return; }
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            RemoveNodeFromTree(node.Children, target);
        }
    }

    /// <summary>
    /// Counts total sessions nested inside a folder hierarchy.
    /// </summary>
    public int CountSessions(SessionTreeNodeViewModel folder)
    {
        int count = folder.Children.Count(n => !n.IsFolder);
        foreach (var sub in folder.Children.Where(n => n.IsFolder))
        {
            count += CountSessions(sub);
        }

        return count;
    }

    /// <summary>
    /// Recursively collects all session leaf nodes contained within a folder.
    /// </summary>
    public void CollectAllSessions(SessionTreeNodeViewModel folder, List<SessionTreeNodeViewModel> sessions)
    {
        foreach (var child in folder.Children)
        {
            if (child.IsFolder)
            {
                CollectAllSessions(child, sessions);
            }
            else
            {
                sessions.Add(child);
            }
        }
    }

    /// <summary>
    /// Moves all sessions contained in a folder to the root (FolderPath = "").
    /// </summary>
    public async Task MoveChildSessionsToRootAsync(SessionTreeNodeViewModel folder)
    {
        var sessions = new List<SessionTreeNodeViewModel>();
        CollectAllSessions(folder, sessions);

        foreach (var sNode in sessions)
        {
            var session = await _repository.GetByIdAsync(sNode.SessionId);
            if (session != null)
            {
                session = session.WithFolderPath(string.Empty); // Empty folder = root
                await _repository.SaveAsync(session);
            }
        }
    }

    /// <summary>
    /// Recursively deletes all sessions contained in a folder hierarchy from the repository.
    /// </summary>
    public async Task DeleteSessionsInFolderRecursiveAsync(SessionTreeNodeViewModel folderNode)
    {
        foreach (var child in folderNode.Children)
        {
            if (child.IsFolder)
            {
                await DeleteSessionsInFolderRecursiveAsync(child);
            }
            else
            {
                await _repository.DeleteAsync(child.SessionId);
            }
        }
    }

    /// <summary>
    /// Updates FolderPath for all sessions matching oldPath or subpaths of oldPath.
    /// </summary>
    public async Task UpdateSessionFolderPathsAsync(string oldPath, string newPath)
    {
        var allSessions = await _repository.GetAllAsync();
        foreach (var s in allSessions.Where(s => s.FolderPath == oldPath || s.FolderPath.StartsWith(oldPath + "/")))
        {
            string sub = s.FolderPath.Substring(oldPath.Length);
            string updated = newPath + sub;
            var updatedSession = s.WithFolderPath(updated);
            await _repository.SaveAsync(updatedSession);
        }
    }

    /// <summary>
    /// Updates child folder paths recursively when a parent folder is renamed.
    /// </summary>
    public Task UpdateChildFolderPathsAsync(SessionTreeNodeViewModel folder)
    {
        UpdateChildFolderPathsInternal(folder);
        return Task.CompletedTask;
    }

    private void UpdateChildFolderPathsInternal(SessionTreeNodeViewModel folder)
    {
        foreach (var child in folder.Children.Where(c => c.IsFolder))
        {
            child.FolderPath = $"{folder.FolderPath}/{child.Name}";
            UpdateChildFolderPathsInternal(child);
        }
    }

    /// <summary>
    /// Updates node paths and persists session reparenting to the database.
    /// </summary>
    public async Task UpdateNodePathsAndSaveAsync(SessionTreeNodeViewModel node, string newParentPath)
    {
        string newPath = string.IsNullOrEmpty(newParentPath) ? node.Name : $"{newParentPath}/{node.Name}";
        node.FolderPath = newPath;

        if (node.IsFolder)
        {
            foreach (var child in node.Children)
            {
                await UpdateNodePathsAndSaveAsync(child, newPath);
            }
        }
        else
        {
            var session = await _repository.GetByIdAsync(node.SessionId);
            if (session != null)
            {
                session = session.WithFolderPath(newParentPath);
                await _repository.SaveAsync(session);
            }
        }
    }
}
