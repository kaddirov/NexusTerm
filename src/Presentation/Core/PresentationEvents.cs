using System;
using System.Threading.Tasks;
using NexusTerm.Presentation.ViewModels;

namespace NexusTerm.Presentation.Core;

// ─────────────────────────────────────────────────────────────────
// Navigation & Dialog Messages
// ─────────────────────────────────────────────────────────────────

public sealed class ShowCredentialManagerMessage
{
    public CredentialManagerViewModel ViewModel { get; }
    public ShowCredentialManagerMessage(CredentialManagerViewModel viewModel) => ViewModel = viewModel;
}

public sealed class ShowNewSessionMessage
{
    public NewSessionViewModel ViewModel { get; }
    public ShowNewSessionMessage(NewSessionViewModel viewModel) => ViewModel = viewModel;
}

public sealed class ShowEditSessionMessage
{
    public NewSessionViewModel ViewModel { get; }
    public ShowEditSessionMessage(NewSessionViewModel viewModel) => ViewModel = viewModel;
}



public sealed class ShowSettingsMessage
{
    public SettingsViewModel ViewModel { get; }
    public ShowSettingsMessage(SettingsViewModel viewModel) => ViewModel = viewModel;
}

public sealed class AppSettingsChangedMessage
{
    public NexusTerm.Domain.Models.AppSettings Settings { get; }
    public AppSettingsChangedMessage(NexusTerm.Domain.Models.AppSettings settings) => Settings = settings;
}


public sealed class ShowCommandLibraryMessage
{
    public CommandLibraryViewModel ViewModel { get; }
    public ShowCommandLibraryMessage(CommandLibraryViewModel viewModel) => ViewModel = viewModel;
}

public sealed class ShowBackupDialogMessage
{
    public BackupDialogViewModel ViewModel { get; }
    public ShowBackupDialogMessage(BackupDialogViewModel viewModel) => ViewModel = viewModel;
}

// ─────────────────────────────────────────────────────────────────
// Dialog Action & Callback Messages
// ─────────────────────────────────────────────────────────────────

public sealed class CloseNewSessionMessage
{
    public bool DialogResult { get; }
    public CloseNewSessionMessage(bool dialogResult) => DialogResult = dialogResult;
}

public sealed class CloseIconPickerMessage
{
    public bool DialogResult { get; }
    public CloseIconPickerMessage(bool dialogResult) => DialogResult = dialogResult;
}

public sealed class BrowseIconPickerMessage { }

public sealed class ShowAddCredentialMessage
{
    public AddCredentialViewModel ViewModel { get; }
    public ShowAddCredentialMessage(AddCredentialViewModel viewModel) => ViewModel = viewModel;
}

public sealed class CloseAddCredentialMessage
{
    public bool DialogResult { get; }
    public CloseAddCredentialMessage(bool dialogResult) => DialogResult = dialogResult;
}

public sealed class CredentialSavedMessage { }

public sealed class BrowsePrivateKeyMessage
{
    public Action<string?> Callback { get; }
    public BrowsePrivateKeyMessage(Action<string?> callback) => Callback = callback;
}

public sealed class CloseBackupDialogMessage { }

public sealed class SessionConnectMessage
{
    public Guid SessionId { get; }
    public SessionConnectMessage(Guid sessionId) => SessionId = sessionId;
}

// ─────────────────────────────────────────────────────────────────
// Internal Coordination Messages
// ─────────────────────────────────────────────────────────────────

/// <summary>Published by ConnectionViewModel when a session tab is successfully opened.</summary>
public sealed class SessionConnectedMessage { }

public sealed class ShowAboutMessage { }

public sealed class ShowIconManagerMessage { }

public sealed class ShowSftpPropertiesMessage
{
    public NexusTerm.Application.DTOs.FileDetailsDto Details { get; }
    public Func<string, string, bool, string?, string?, string?, Task>? OnApply { get; }
    public Func<string, bool, Task<string>>? OnPreview { get; }

    public ShowSftpPropertiesMessage(
        NexusTerm.Application.DTOs.FileDetailsDto details,
        Func<string, string, bool, string?, string?, string?, Task>? onApply = null,
        Func<string, bool, Task<string>>? onPreview = null)
    {
        Details = details;
        OnApply = onApply;
        OnPreview = onPreview;
    }
}
