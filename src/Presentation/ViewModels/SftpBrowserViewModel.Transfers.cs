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

                    var transferItem = new SftpTransferItem(fileName, isUpload: true, path, remotePath, totalSize);
                    ActiveTransfers.Add(transferItem);

                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            transferItem.Status = "En cours";
                            transferItem.StartTracking();
                            await _sftpService.UploadFileAsync(path, remotePath, (transferred) =>
                            {
                                transferItem.TransferredBytes = (long)transferred;
                            }, transferItem.CancellationToken);
                            transferItem.Status = "Terminé";

                            await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
                            {
                                await LoadDirectoryAsync(_currentDirectory);
                            });
                        }
                        catch (OperationCanceledException)
                        {
                            transferItem.Status = "Annulé";
                        }
                        catch (Exception ex)
                        {
                            if (transferItem.CancellationToken.IsCancellationRequested)
                            {
                                transferItem.Status = "Annulé";
                            }
                            else
                            {
                                transferItem.Status = "Échoué";
                                transferItem.ErrorMessage = ex.Message;
                            }
                        }
                    });
                }
                else if (System.IO.Directory.Exists(path))
                {
                    string dirName = System.IO.Path.GetFileName(path);
                    string remotePath = _currentDirectory == "/" ? $"/{dirName}" : $"{_currentDirectory}/{dirName}";

                    var transferItem = new SftpTransferItem(dirName, isUpload: true, path, remotePath, 0);
                    ActiveTransfers.Add(transferItem);

                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            transferItem.Status = "En cours";
                            await _sftpService.UploadDirectoryAsync(path, remotePath);
                            transferItem.Status = "Terminé";

                            await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () =>
                            {
                                await LoadDirectoryAsync(_currentDirectory);
                            });
                        }
                        catch (Exception ex)
                        {
                            transferItem.Status = "Échoué";
                            transferItem.ErrorMessage = ex.Message;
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

    private async Task DownloadItemAsync(RemoteFileDto item)
    {
        if (item.IsDirectory)
        {
            ErrorMessage = "Le téléchargement de dossiers n'est pas supporté via ce bouton.";
            return;
        }

        var localPath = await _dialogService.ShowSaveFileDialogAsync(
            defaultFileName: item.Name,
            filter: "Tous les fichiers (*.*)|*.*",
            defaultExt: System.IO.Path.GetExtension(item.Name));

        if (!string.IsNullOrEmpty(localPath))
        {
            var fileName = item.Name;
            var remotePath = item.FullPath;
            var totalSize = item.Length;

            var transferItem = new SftpTransferItem(fileName, isUpload: false, remotePath, localPath, totalSize);
            ActiveTransfers.Add(transferItem);

            _ = Task.Run(async () =>
            {
                try
                {
                    transferItem.Status = "En cours";
                    transferItem.StartTracking();
                    await _sftpService.DownloadFileAsync(remotePath, localPath, (transferred) =>
                    {
                        transferItem.TransferredBytes = (long)transferred;
                    }, transferItem.CancellationToken);
                    transferItem.Status = "Terminé";
                }
                catch (OperationCanceledException)
                {
                    transferItem.Status = "Annulé";
                }
                catch (Exception ex)
                {
                    if (transferItem.CancellationToken.IsCancellationRequested)
                    {
                        transferItem.Status = "Annulé";
                    }
                    else
                    {
                        transferItem.Status = "Échoué";
                        transferItem.ErrorMessage = ex.Message;
                    }
                }
            });
        }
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
            if (item.Name == "." || item.Name == "..") continue;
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
        string tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NexusTermDragDrop");
        
        try
        {
            IsLoading = true;
            ErrorMessage = string.Empty;

            if (System.IO.Directory.Exists(tempRoot))
            {
                try
                {
                    System.IO.Directory.Delete(tempRoot, true);
                }
                catch
                {
                    // Ignore errors if some files are locked in temp
                }
            }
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
            _eventAggregator.Publish(new ShowSftpPropertiesMessage(details));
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

