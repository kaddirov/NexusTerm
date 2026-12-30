using System;
using System.Collections.ObjectModel;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Core;
using System.IO;
using NexusTerm.Domain.Security;
using System.ComponentModel;
using System.Windows.Data;
using System.Linq;

namespace NexusTerm.Presentation.ViewModels;

public sealed partial class SftpBrowserViewModel
{
    public async Task UploadItemsAsync(string[] localPaths)
    {
        try
        {
            ErrorMessage = string.Empty;

            foreach (var path in localPaths)
            {
                if (System.IO.File.Exists(path))
                {
                    string fileName = System.IO.Path.GetFileName(path);
                    string remotePath = _currentDirectory == "/" ? $"/{fileName}" : $"{_currentDirectory}/{fileName}";
                    var fileInfo = new System.IO.FileInfo(path);
                    long totalSize = fileInfo.Length;

                    var transferItem = new SftpTransferItem(fileName, isUpload: true, path, remotePath, totalSize, ResumeTransfer);
                    ActiveTransfers.Add(transferItem);

                    StartFileTransfer(transferItem, resumeOffset: 0);
                }
                else if (System.IO.Directory.Exists(path))
                {
                    string dirName = System.IO.Path.GetFileName(path);
                    string remotePath = _currentDirectory == "/" ? $"/{dirName}" : $"{_currentDirectory}/{dirName}";

                    var transferItem = new SftpTransferItem(dirName, isUpload: true, path, remotePath, 0);
                    ActiveTransfers.Add(transferItem);

                    string targetDir = _currentDirectory;
                    _ = Task.Run(async () =>
                    {
                        bool acquired = false;
                        try
                        {
                            await _transferSemaphore.WaitAsync();
                            acquired = true;
                            transferItem.Status = "En cours";
                            await _sftpService.UploadDirectoryAsync(path, remotePath);
                            transferItem.Status = "Terminé";

                            var dispatcher = System.Windows.Application.Current?.Dispatcher;
                            if (dispatcher != null)
                            {
                                await dispatcher.InvokeAsync(async () =>
                                {
                                    if (CurrentDirectory == targetDir)
                                    {
                                        await LoadDirectoryAsync(targetDir);
                                    }
                                }).Task.Unwrap();
                            }
                        }
                        catch (Exception ex)
                        {
                            transferItem.Status = "Échoué";
                            transferItem.ErrorMessage = ex.Message;
                        }
                        finally
                        {
                            if (acquired)
                            {
                                try { _transferSemaphore.Release(); } catch (ObjectDisposedException) { }
                            }
                        }
                    });
                }
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Échec du transfert: {ex.Message}";
        }
        await Task.CompletedTask;
    }

    private Task DownloadItemAsync(RemoteFileDto item)
    {
        try
        {
            if (item.IsDirectory)
            {
                ErrorMessage = "Le téléchargement de dossiers n'est pas supporté via ce bouton.";
                return Task.CompletedTask;
            }

            string targetDir = System.IO.Path.Combine(AppContext.BaseDirectory, "DOWNLOAD");
            if (System.Windows.Application.Current is App app &&
                app.ServiceProvider.GetService(typeof(NexusTerm.Application.Interfaces.ISettingsRepository)) is NexusTerm.Application.Interfaces.ISettingsRepository settingsRepo)
            {
                var settings = settingsRepo.LoadSettings();
                if (!string.IsNullOrWhiteSpace(settings.DefaultSftpDownloadDirectory))
                {
                    targetDir = settings.DefaultSftpDownloadDirectory.Trim();
                }
            }

            System.IO.Directory.CreateDirectory(targetDir);
            string localPath = System.IO.Path.Combine(targetDir, item.Name);

            if (!string.IsNullOrEmpty(localPath))
            {
                var fileName = item.Name;
                var remotePath = item.FullPath;
                var totalSize = item.Length;

                var transferItem = new SftpTransferItem(fileName, isUpload: false, remotePath, localPath, totalSize, ResumeTransfer);
                ActiveTransfers.Add(transferItem);

                StartFileTransfer(transferItem, resumeOffset: 0);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Échec du téléchargement: {ex.Message}";
        }

        return Task.CompletedTask;
    }

    private async Task UploadItemAsync()
    {
        var fileNames = await _dialogService.ShowOpenMultipleFilesDialogAsync(
            filter: "Tous les fichiers (*.*)|*.*");

        if (fileNames != null && fileNames.Length > 0)
        {
            await UploadItemsAsync(fileNames);
        }
    }

    private void ResumeTransfer(SftpTransferItem transferItem)
    {
        if (!transferItem.CanResume)
        {
            return;
        }

        transferItem.ResetCancellationToken();
        transferItem.ErrorMessage = string.Empty;
        transferItem.Status = "En attente";

        _ = Task.Run(async () =>
        {
            long resumeOffset = 0;
            try
            {
                if (transferItem.IsUpload)
                {
                    var remoteDetails = await _sftpService.GetFileDetailsAsync(transferItem.DestinationPath);
                    if (remoteDetails.Length > 0 && remoteDetails.Length < transferItem.TotalBytes)
                    {
                        resumeOffset = remoteDetails.Length;
                    }
                }
                else if (File.Exists(transferItem.DestinationPath))
                {
                    long localLength = new FileInfo(transferItem.DestinationPath).Length;
                    if (localLength > 0 && localLength < transferItem.TotalBytes)
                    {
                        resumeOffset = localLength;
                    }
                }
            }
            catch (Renci.SshNet.Common.SftpPathNotFoundException)
            {
                resumeOffset = 0;
            }
            catch (FileNotFoundException)
            {
                resumeOffset = 0;
            }
            catch (Exception ex)
            {
                transferItem.Status = "Échoué";
                transferItem.ErrorMessage = ex.Message;
                return;
            }

            StartFileTransfer(transferItem, resumeOffset);
        });
    }

    private void StartFileTransfer(SftpTransferItem transferItem, long resumeOffset)
    {
        string targetDir = _currentDirectory;
        _ = Task.Run(async () =>
        {
            var token = transferItem.CancellationToken;
            bool acquired = false;
            try
            {
                await _transferSemaphore.WaitAsync(token);
                acquired = true;
                transferItem.Status = "En cours";
                transferItem.StartTracking();
                if (resumeOffset > 0)
                {
                    transferItem.TransferredBytes = resumeOffset;
                }

                if (transferItem.IsUpload)
                {
                    await _sftpService.UploadFileAsync(transferItem.SourcePath, transferItem.DestinationPath, (transferred) =>
                    {
                        transferItem.TransferredBytes = (long)transferred;
                    }, token, resumeOffset);
                    transferItem.Status = "Terminé";

                    var dispatcher = System.Windows.Application.Current?.Dispatcher;
                    if (dispatcher != null)
                    {
                        await dispatcher.InvokeAsync(async () =>
                        {
                            if (CurrentDirectory == targetDir)
                            {
                                await LoadDirectoryAsync(targetDir);
                            }
                        }).Task.Unwrap();
                    }
                }
                else
                {
                    await _sftpService.DownloadFileAsync(transferItem.SourcePath, transferItem.DestinationPath, (transferred) =>
                    {
                        transferItem.TransferredBytes = (long)transferred;
                    }, token, resumeOffset);
                    transferItem.Status = "Terminé";
                }
            }
            catch (OperationCanceledException)
            {
                transferItem.Status = "Annulé";
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested)
                {
                    transferItem.Status = "Annulé";
                }
                else
                {
                    transferItem.Status = "Échoué";
                    transferItem.ErrorMessage = ex.Message;
                }
            }
            finally
            {
                if (acquired)
                {
                    try { _transferSemaphore.Release(); } catch (ObjectDisposedException) { }
                }
            }
        });
    }

    private void ClearCompletedTransfers()
    {
        var toRemove = ActiveTransfers.Where(t => t.Status == "Terminé" || t.Status == "Échoué" || t.Status == "Annulé").ToList();
        foreach (var item in toRemove)
        {
            ActiveTransfers.Remove(item);
            item.Dispose();
        }
    }

    /// <summary>
    /// Downloads a remote directory recursively to a local path.
    /// </summary>
    public async Task DownloadDirectoryRecursiveAsync(string remotePath, string localPath)
    {
        System.IO.Directory.CreateDirectory(localPath);
        var items = await _sftpService.ListDirectoryAsync(remotePath);
        foreach (var item in items)
        {
            if (item.Name == "." || item.Name == "..")
            {
                continue;
            }

            string localItemPath = System.IO.Path.Combine(localPath, item.Name);
            if (item.IsDirectory)
            {
                await DownloadDirectoryRecursiveAsync(item.FullPath, localItemPath);
            }
            else
            {
                await _sftpService.DownloadFileAsync(item.FullPath, localItemPath);
            }
        }
    }

    /// <summary>
    /// Prepares remote files/directories for dragging by downloading them to a local temp folder.
    /// </summary>
    public async Task<string[]> PrepareItemsForDragAsync(System.Collections.IList remoteItems)
    {
        var localPaths = new System.Collections.Generic.List<string>();
        string tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NexusTermDragDrop", Guid.NewGuid().ToString("N"));

        try
        {
            IsLoading = true;
            ErrorMessage = string.Empty;

            System.IO.Directory.CreateDirectory(tempRoot);

            foreach (var obj in remoteItems)
            {
                if (obj is RemoteFileDto file)
                {
                    string localPath = System.IO.Path.Combine(tempRoot, file.Name);
                    if (file.IsDirectory)
                    {
                        await DownloadDirectoryRecursiveAsync(file.FullPath, localPath);
                    }
                    else
                    {
                        await _sftpService.DownloadFileAsync(file.FullPath, localPath);
                    }
                    localPaths.Add(localPath);
                }
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Erreur lors de la préparation des fichiers: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }

        return localPaths.ToArray();
    }

    private async Task ShowPropertiesAsync(RemoteFileDto item)
    {
        try
        {
            IsLoading = true;
            ErrorMessage = string.Empty;

            var details = await _sftpService.GetFileDetailsAsync(item.FullPath);
            _eventAggregator.Publish(new ShowSftpPropertiesMessage(
                details,
                onApply: async (path, octal, recursive, owner, group, sudoPassword) =>
                {
                    await _sftpService.ChangePermissionsAsync(path, octal, recursive, owner, group, sudoPassword);
                    await LoadDirectoryAsync(_currentDirectory);
                },
                onPreview: (path, recursive) => _sftpService.PreviewPermissionChangeAsync(path, recursive)));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible de récupérer les propriétés: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }
}

