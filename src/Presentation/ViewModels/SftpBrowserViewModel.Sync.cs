using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using NexusTerm.Application.DTOs;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

public enum SftpSyncDirection
{
    Bidirectional,
    LocalToRemote,
    RemoteToLocal
}

public enum SftpSyncStatus
{
    LocalOnly,
    RemoteOnly,
    NewerLocal,
    NewerRemote,
    Identical
}

public enum SftpSyncAction
{
    Skip,
    Upload,
    Download
}

public sealed class SftpSyncItem
{
    public string FileName { get; init; } = string.Empty;
    public string LocalPath { get; init; } = string.Empty;
    public string RemotePath { get; init; } = string.Empty;
    public SftpSyncStatus Status { get; init; }
    public SftpSyncAction Action { get; set; }
    public long? LocalSize { get; init; }
    public long? RemoteSize { get; init; }
    public DateTime? LocalModified { get; init; }
    public DateTime? RemoteModified { get; init; }
}

public sealed partial class SftpBrowserViewModel
{
    private static readonly TimeSpan SyncTimestampTolerance = TimeSpan.FromSeconds(2);

    public ICommand? SyncDirectoryCommand { get; private set; }

    private void InitializeSyncCommand()
    {
        SyncDirectoryCommand = new AsyncRelayCommand(PromptAndSyncDirectoryAsync);
    }

    /// <summary>
    /// Compares direct files in <paramref name="localDirectory"/> and <paramref name="remoteDirectory"/>
    /// and computes the recommended sync action for each file based on <paramref name="direction"/>.
    /// </summary>
    public async Task<IReadOnlyList<SftpSyncItem>> CompareDirectoriesAsync(
        string localDirectory,
        string remoteDirectory,
        SftpSyncDirection direction = SftpSyncDirection.Bidirectional)
    {
        if (string.IsNullOrWhiteSpace(localDirectory) || !Directory.Exists(localDirectory))
        {
            throw new DirectoryNotFoundException($"Dossier local introuvable : {localDirectory}");
        }

        var localFiles = new DirectoryInfo(localDirectory)
            .GetFiles()
            .ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        var remoteEntries = await _sftpService.ListDirectoryAsync(remoteDirectory);
        var remoteFiles = remoteEntries
            .Where(r => !r.IsDirectory && r.Name != "." && r.Name != "..")
            .ToDictionary(r => r.Name, StringComparer.Ordinal);

        var allNames = localFiles.Keys
            .Union(remoteFiles.Keys, StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.Ordinal);

        var result = new List<SftpSyncItem>();
        foreach (var name in allNames)
        {
            localFiles.TryGetValue(name, out var local);
            remoteFiles.TryGetValue(name, out var remote);

            var localPath = Path.Combine(localDirectory, name);
            var remotePath = remote != null
                ? remote.FullPath
                : $"{remoteDirectory.TrimEnd('/')}{Path.AltDirectorySeparatorChar}{name}";

            SftpSyncStatus status;
            if (local != null && remote == null)
            {
                status = SftpSyncStatus.LocalOnly;
            }
            else if (local == null && remote != null)
            {
                status = SftpSyncStatus.RemoteOnly;
            }
            else
            {
                var diff = local!.LastWriteTimeUtc - remote!.LastWriteTime.ToUniversalTime();
                if (Math.Abs(diff.TotalSeconds) <= SyncTimestampTolerance.TotalSeconds && local.Length == remote.Length)
                {
                    status = SftpSyncStatus.Identical;
                }
                else
                {
                    status = diff > TimeSpan.Zero ? SftpSyncStatus.NewerLocal : SftpSyncStatus.NewerRemote;
                }
            }

            SftpSyncAction action = status switch
            {
                SftpSyncStatus.LocalOnly => direction == SftpSyncDirection.RemoteToLocal ? SftpSyncAction.Skip : SftpSyncAction.Upload,
                SftpSyncStatus.RemoteOnly => direction == SftpSyncDirection.LocalToRemote ? SftpSyncAction.Skip : SftpSyncAction.Download,
                SftpSyncStatus.NewerLocal => direction == SftpSyncDirection.RemoteToLocal ? SftpSyncAction.Skip : SftpSyncAction.Upload,
                SftpSyncStatus.NewerRemote => direction == SftpSyncDirection.LocalToRemote ? SftpSyncAction.Skip : SftpSyncAction.Download,
                _ => SftpSyncAction.Skip
            };

            result.Add(new SftpSyncItem
            {
                FileName = name,
                LocalPath = localPath,
                RemotePath = remotePath,
                Status = status,
                Action = action,
                LocalSize = local?.Length,
                RemoteSize = remote?.Length,
                LocalModified = local?.LastWriteTimeUtc,
                RemoteModified = remote?.LastWriteTime.ToUniversalTime()
            });
        }

        return result;
    }

    /// <summary>
    /// Executes the upload/download actions for all non-skipped items.
    /// </summary>
    public async Task<(int Uploaded, int Downloaded, int Errors)> ExecuteSyncAsync(IEnumerable<SftpSyncItem> items)
    {
        int uploaded = 0;
        int downloaded = 0;
        int errors = 0;

        foreach (var item in items)
        {
            if (item.Action == SftpSyncAction.Skip)
            {
                continue;
            }

            try
            {
                if (item.Action == SftpSyncAction.Upload)
                {
                    await _sftpService.UploadFileAsync(item.LocalPath, item.RemotePath);
                    uploaded++;
                }
                else if (item.Action == SftpSyncAction.Download)
                {
                    await _sftpService.DownloadFileAsync(item.RemotePath, item.LocalPath);
                    downloaded++;
                }
            }
            catch (Exception ex)
            {
                errors++;
                System.Diagnostics.Debug.WriteLine($"SFTP sync failed for '{item.FileName}': {ex.Message}");
            }
        }

        return (uploaded, downloaded, errors);
    }

    private async Task PromptAndSyncDirectoryAsync()
    {
        using var folderDialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = $"Choisir le dossier local à synchroniser avec {CurrentDirectory}",
            UseDescriptionForTitle = true
        };

        if (folderDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return;
        }

        IsLoading = true;
        ErrorMessage = string.Empty;
        try
        {
            var items = await CompareDirectoriesAsync(folderDialog.SelectedPath, CurrentDirectory, SftpSyncDirection.Bidirectional);
            int toUpload = items.Count(i => i.Action == SftpSyncAction.Upload);
            int toDownload = items.Count(i => i.Action == SftpSyncAction.Download);

            if (toUpload == 0 && toDownload == 0)
            {
                await _dialogService.ShowMessageAsync("Synchronisation SFTP", "Les deux dossiers sont déjà synchronisés.");
                return;
            }

            var message =
                $"Local : {folderDialog.SelectedPath}\n" +
                $"Distant : {CurrentDirectory}\n\n" +
                $"• {toUpload} fichier(s) à envoyer (Local → Distant)\n" +
                $"• {toDownload} fichier(s) à télécharger (Distant → Local)\n\n" +
                "Lancer la synchronisation bidirectionnelle ?";

            bool confirmed = await _dialogService.ShowConfirmationAsync("Synchronisation SFTP", message);
            if (!confirmed)
            {
                return;
            }

            var (uploaded, downloaded, errors) = await ExecuteSyncAsync(items);
            await LoadDirectoryAsync(CurrentDirectory);

            var summary = $"Synchronisation terminée :\n• Envoyés : {uploaded}\n• Téléchargés : {downloaded}";
            if (errors > 0)
            {
                summary += $"\n• Erreurs : {errors}";
            }

            await _dialogService.ShowMessageAsync("Synchronisation SFTP", summary);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Erreur de synchronisation : {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}
