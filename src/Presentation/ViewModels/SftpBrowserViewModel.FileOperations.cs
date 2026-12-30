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
    private async Task HandleItemDoubleClicked(RemoteFileDto file)
    {
        try
        {
            if (file.IsDirectory)
            {
                await _sftpService.ChangeDirectoryAsync(file.FullPath);
                await LoadDirectoryAsync(_sftpService.CurrentDirectory);
            }
            else
            {
                await EditFileAsync(file);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible d'ouvrir {file.Name}: {ex.Message}";
        }
    }

    private async Task EditFileAsync(RemoteFileDto file)
    {
        if (_editorWindow == null || !IsWindowOpen(_editorWindow))
        {
            _editorWindow = new NexusTerm.Presentation.Views.SftpMultiTabWindow();
        }

        _editorWindow.OpenFile(_sftpService, file.FullPath, _sftpService.ConnectionPassword, _sftpService.ConnectionDisplayName);
        await Task.CompletedTask;
    }

    private bool IsWindowOpen(Window window)
    {
        return System.Windows.Application.Current.Windows.Cast<Window>().Any(w => w == window);
    }

    private async Task CreateNewFileAsync()
    {
        string? newFileName = await _dialogService.ShowPromptAsync("Nouveau fichier SFTP", "Entrez le nom du fichier :", "nouveau_fichier.txt");
        if (!string.IsNullOrWhiteSpace(newFileName))
        {
            try
            {
                IsLoading = true;
                ErrorMessage = string.Empty;
                string remotePath = _currentDirectory == "/" ? $"/{newFileName}" : $"{_currentDirectory}/{newFileName}";

                // ── Tentative 1 : SFTP direct ─────────────────────────────────
                try
                {
                    await _sftpService.CreateEmptyFileAsync(remotePath);
                }
                catch (Exception ex) when (IsPermissionError(ex))
                {
                    // ── Tentative 2 : sudo avec le mot de passe de session ────
                    try
                    {
                        string? pass = _sftpService.ConnectionPassword != null ? _sftpService.ConnectionPassword.ToNormalString() : null;
                        await _sftpService.CreateEmptyFileAsync(remotePath, pass);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // ── Tentative 3 : demander le mot de passe sudo ───────
                        string? sudoPass = await _dialogService.ShowPromptAsync(
                            "Élévation requise",
                            "Le mot de passe de session n'a pas fonctionné pour sudo.\nEntrez votre mot de passe sudo :",
                            "");
                        if (!string.IsNullOrEmpty(sudoPass))
                        {
                            await _sftpService.CreateEmptyFileAsync(remotePath, sudoPass);
                        }
                        else
                        {
                            throw new Exception("Création annulée. Droits insuffisants et pas de sudo fourni.");
                        }
                    }
                }

                await LoadDirectoryAsync(_currentDirectory);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Impossible de créer le fichier: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }
    }

    private async Task CreateNewDirectoryAsync()
    {
        string? newDirName = await _dialogService.ShowPromptAsync("Nouveau dossier", "Entrez le nom du dossier :", "nouveau_dossier");
        if (!string.IsNullOrWhiteSpace(newDirName))
        {
            try
            {
                IsLoading = true;
                ErrorMessage = string.Empty;
                string remotePath = _currentDirectory == "/" ? $"/{newDirName}" : $"{_currentDirectory}/{newDirName}";

                try
                {
                    await _sftpService.CreateDirectoryAsync(remotePath);
                }
                catch (Exception ex) when (IsPermissionError(ex))
                {
                    try
                    {
                        string? pass = _sftpService.ConnectionPassword != null ? _sftpService.ConnectionPassword.ToNormalString() : null;
                        await _sftpService.CreateDirectoryAsync(remotePath, pass);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        string? sudoPass = await _dialogService.ShowPromptAsync(
                            "Élévation requise",
                            "Le mot de passe de session n'a pas fonctionné pour sudo.\nEntrez votre mot de passe sudo :",
                            "");
                        if (!string.IsNullOrEmpty(sudoPass))
                        {
                            await _sftpService.CreateDirectoryAsync(remotePath, sudoPass);
                        }
                        else
                        {
                            throw new Exception("Création annulée. Droits insuffisants et pas de sudo fourni.");
                        }
                    }
                }
                await LoadDirectoryAsync(_currentDirectory);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Impossible de créer le dossier: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }
    }

    private async Task DeleteItemAsync(RemoteFileDto item)
    {
        // For simplicity, we just delete. Real implementation might need Prompt confirmation.
        try
        {
            IsLoading = true;
            ErrorMessage = string.Empty;

            if (item.IsDirectory)
            {
                await _sftpService.DeleteDirectoryAsync(item.FullPath);
            }
            else
            {
                await _sftpService.DeleteFileAsync(item.FullPath);
            }
            await LoadDirectoryAsync(_currentDirectory);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Impossible de supprimer {item.Name}: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RenameItemAsync(RemoteFileDto item)
    {
        string? newName = await _dialogService.ShowPromptAsync("Renommer", $"Renommer '{item.Name}' en :", item.Name);
        if (!string.IsNullOrWhiteSpace(newName) && newName != item.Name)
        {
            try
            {
                IsLoading = true;
                ErrorMessage = string.Empty;
                string parentDir = item.FullPath.Substring(0, item.FullPath.LastIndexOf('/'));
                if (string.IsNullOrEmpty(parentDir))
                {
                    parentDir = "/";
                }

                string newPath = parentDir == "/" ? $"/{newName}" : $"{parentDir}/{newName}";

                try
                {
                    await _sftpService.RenameAsync(item.FullPath, newPath);
                }
                catch (Exception ex) when (IsPermissionError(ex))
                {
                    try
                    {
                        string? pass = _sftpService.ConnectionPassword != null ? _sftpService.ConnectionPassword.ToNormalString() : null;
                        await _sftpService.RenameAsync(item.FullPath, newPath, pass);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        string? sudoPass = await _dialogService.ShowPromptAsync(
                            "Élévation requise",
                            "Le mot de passe de session n'a pas fonctionné pour sudo.\nEntrez votre mot de passe sudo :",
                            "");
                        if (!string.IsNullOrEmpty(sudoPass))
                        {
                            await _sftpService.RenameAsync(item.FullPath, newPath, sudoPass);
                        }
                        else
                        {
                            throw new Exception("Renommage annulé. Droits insuffisants et pas de sudo fourni.");
                        }
                    }
                }
                await LoadDirectoryAsync(_currentDirectory);
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Impossible de renommer: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }
    }

    private static bool IsPermissionError(Exception ex)
    {
        if (ex is Renci.SshNet.Common.SftpPermissionDeniedException)
        {
            return true;
        }

        string msg = ex.Message.ToLower();
        return msg.Contains("permission denied") ||
               msg.Contains("access denied") ||
               msg.Contains("forbidden");
    }

}

