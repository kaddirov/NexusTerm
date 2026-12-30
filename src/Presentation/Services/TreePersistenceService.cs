// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: TreePersistenceService.cs
// Layer: Presentation
// Responsibility: Persistence of folder structure metadata and tree node ordering
// =====================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NexusTerm.Domain.Common;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Data transfer object representing folder metadata (path and custom icon key) on disk.
/// </summary>
public sealed class FolderMetadata
{
    public string Path { get; set; } = string.Empty;
    public string IconKey { get; set; } = string.Empty;
}

/// <summary>
/// Data transfer object for persisted tree node ordering.
/// </summary>
public sealed class TreeOrderItemDto
{
    public string Type { get; set; } = string.Empty;
    public string Id { get; set; } = string.Empty;
}

/// <summary>
/// Handles asynchronous loading and saving of folder metadata and tree ordering.
/// </summary>
public sealed class TreePersistenceService
{
    private readonly ILogger<TreePersistenceService> _logger;

    public TreePersistenceService(ILogger<TreePersistenceService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Loads folder structure metadata from folders.json (or fallback backup).
    /// </summary>
    public async Task<List<FolderMetadata>> LoadFolderStructureMetadataAsync()
    {
        try
        {
            string path = AppDataPaths.FoldersFilePath;
            if (!File.Exists(path))
            {
                string backupPath = AppDataPaths.FoldersBackupFilePath;
                if (File.Exists(backupPath))
                {
                    try
                    {
                        File.Copy(backupPath, path, overwrite: true);
                        _logger.LogWarning("folders.json absent -> restauré depuis backup {Backup}", backupPath);
                    }
                    catch (Exception copyEx)
                    {
                        _logger.LogWarning(copyEx, "Restauration du backup folders.json impossible");
                    }
                }
                else
                {
                    _logger.LogWarning("folders.json not found at {Path}", path);
                    return new List<FolderMetadata>();
                }
            }

            string json = await File.ReadAllTextAsync(path);
            var folders = JsonSerializer.Deserialize<List<FolderMetadata>>(json) ?? new List<FolderMetadata>();
            var customKeys = folders.Where(f => f.IconKey?.StartsWith("user:", StringComparison.OrdinalIgnoreCase) == true)
                .Select(f => $"{f.Path}={f.IconKey}").ToList();
            _logger.LogInformation(
                "Loaded folders.json: {Count} entrée(s), customs: [{Customs}]",
                folders.Count, string.Join(", ", customKeys));
            return folders;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load folder structure metadata");
            return new List<FolderMetadata>();
        }
    }

    /// <summary>
    /// Saves current folder hierarchy non-destructively to folders.json and creates a backup copy.
    /// </summary>
    public async Task SaveFolderStructureAsync(IEnumerable<SessionTreeNodeViewModel> rootNodes, string reason = "unknown")
    {
        try
        {
            var current = new List<FolderMetadata>();
            CollectAllFolderInfo(rootNodes, current);

            var diskMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string diskPath = AppDataPaths.FoldersFilePath;
                if (File.Exists(diskPath))
                {
                    var disk = JsonSerializer.Deserialize<List<FolderMetadata>>(
                        await File.ReadAllTextAsync(diskPath)) ?? new List<FolderMetadata>();
                    foreach (var f in disk)
                    {
                        if (!string.IsNullOrEmpty(f.Path) && !string.IsNullOrEmpty(f.IconKey))
                        {
                            diskMap[f.Path] = f.IconKey!;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Merge: impossible de lire l'ancien folders.json, écrasement");
            }

            var merged = new List<FolderMetadata>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int keptFromDisk = 0, keptCurrent = 0;
            foreach (var f in current)
            {
                string key = f.IconKey ?? "";
                string finalKey = key;

                if (diskMap.TryGetValue(f.Path, out var diskKey) && !string.IsNullOrWhiteSpace(diskKey))
                {
                    if (string.IsNullOrWhiteSpace(key) || key == "folder:default")
                    {
                        finalKey = diskKey;
                        keptFromDisk++;
                    }
                    else
                    {
                        keptCurrent++;
                    }
                }
                else if (!string.IsNullOrWhiteSpace(key))
                {
                    keptCurrent++;
                }

                merged.Add(new FolderMetadata { Path = f.Path, IconKey = finalKey });
                seen.Add(f.Path);
            }

            foreach (var kv in diskMap)
            {
                if (!seen.Contains(kv.Key))
                {
                    merged.Add(new FolderMetadata { Path = kv.Key, IconKey = kv.Value });
                    keptFromDisk++;
                }
            }

            string path = AppDataPaths.FoldersFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string json = JsonSerializer.Serialize(merged);
            await File.WriteAllTextAsync(path, json);

            try
            {
                string backupPath = AppDataPaths.FoldersBackupFilePath;
                File.Copy(path, backupPath, overwrite: true);
            }
            catch (Exception backupEx)
            {
                _logger.LogWarning(backupEx, "Échec écriture backup folders.json");
            }

            _logger.LogInformation(
                "Folder structure saved [{Reason}]: {Count} dossier(s) -> {Path} (current-keep={Current}, disk-keep={Disk})",
                reason, merged.Count, path, keptCurrent, keptFromDisk);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save folder structure to folders.json");
            throw;
        }
    }

    /// <summary>
    /// Loads tree ordering dictionary from disk.
    /// </summary>
    public async Task<Dictionary<string, List<TreeOrderItemDto>>?> LoadTreeOrderAsync()
    {
        try
        {
            string path = AppDataPaths.TreeOrderFilePath;
            if (!File.Exists(path))
            {
                return null;
            }

            string json = await File.ReadAllTextAsync(path);
            return JsonSerializer.Deserialize<Dictionary<string, List<TreeOrderItemDto>>>(json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load tree order");
            return null;
        }
    }

    /// <summary>
    /// Saves tree ordering dictionary to disk.
    /// </summary>
    public async Task SaveTreeOrderAsync(IEnumerable<SessionTreeNodeViewModel> rootNodes)
    {
        try
        {
            var orderDict = new Dictionary<string, List<TreeOrderItemDto>>();

            var rootItems = rootNodes.Select(n => new TreeOrderItemDto
            {
                Type = n.IsFolder ? "Folder" : "Session",
                Id = n.IsFolder ? n.Name : n.SessionId.ToString()
            }).ToList();
            orderDict[""] = rootItems;

            CollectTreeOrderRecursive(rootNodes, orderDict);

            string path = AppDataPaths.TreeOrderFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string json = JsonSerializer.Serialize(orderDict, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(path, json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save tree order");
        }
    }

    private static void CollectAllFolderInfo(IEnumerable<SessionTreeNodeViewModel> nodes, List<FolderMetadata> list)
    {
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            list.Add(new FolderMetadata { Path = node.FolderPath, IconKey = node.IconKey });
            CollectAllFolderInfo(node.Children, list);
        }
    }

    private static void CollectTreeOrderRecursive(IEnumerable<SessionTreeNodeViewModel> nodes, Dictionary<string, List<TreeOrderItemDto>> orderDict)
    {
        foreach (var node in nodes.Where(n => n.IsFolder))
        {
            var items = node.Children.Select(n => new TreeOrderItemDto
            {
                Type = n.IsFolder ? "Folder" : "Session",
                Id = n.IsFolder ? n.Name : n.SessionId.ToString()
            }).ToList();
            orderDict[node.FolderPath] = items;
            CollectTreeOrderRecursive(node.Children, orderDict);
        }
    }
}
