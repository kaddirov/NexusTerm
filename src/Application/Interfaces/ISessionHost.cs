namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines the contract for hosting a remote session (SSH, RDP, etc.) 
/// inside the NexusTerm UI. Supports both embedded window hosts and
/// native stream-based terminals.
/// </summary>
public interface ISessionHost : IDisposable
{
    // ─────────────────────────────────────────────────────────────────
    // Common
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Gets the process ID associated with this session, if applicable.
    /// </summary>
    int? ProcessId { get; }

    /// <summary>
    /// Raised when the remote session is closed or terminated.
    /// Provides an optional reason or error message.
    /// </summary>
    event Action<string>? SessionTerminated;

    /// <summary>
    /// Raised when remote operating system information has been detected.
    /// </summary>
    event Action<string>? RemoteOsInfoDetected;

    // ─────────────────────────────────────────────────────────────────
    // Embedded Window Support (RDP, VNC, etc.)
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// True if this host renders via a native WPF terminal control
    /// (stream-based). False if it requires Win32 window embedding.
    /// </summary>
    bool IsNativeTerminal { get; }

    /// <summary>
    /// Gets the WinForms control to embed directly in WindowsFormsHost.
    /// Returns null for native terminal hosts (SSH, Telnet).
    /// When non-null, this control should be cast to System.Windows.Forms.Control
    /// and set as WindowsFormsHost.Child for proper ActiveX siting.
    /// </summary>
    object? EmbeddedControl { get; }

    /// <summary>
    /// Attaches the session window to the specified parent handle.
    /// Only meaningful when <see cref="IsNativeTerminal"/> is false
    /// and <see cref="EmbeddedControl"/> is null.
    /// </summary>
    void Attach(IntPtr parentHandle);

    /// <summary>
    /// Notifies the guest window that the parent container has been resized.
    /// </summary>
    void Resize(int width, int height);

    /// <summary>
    /// Notifies native terminals of their character dimensions along with pixel bounds.
    /// Default implementation calls Resize(width, height) for compatibility.
    /// </summary>
    void ResizeTerminal(int columns, int rows, int width, int height) 
    {
        Resize(width, height);
    }

    /// <summary>
    /// Detaches the session window from the parent.
    /// Only meaningful when <see cref="IsNativeTerminal"/> is false.
    /// </summary>
    void Detach();

    // ─────────────────────────────────────────────────────────────────
    // Native Terminal Support (SSH, Telnet)
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Raised when data is received from the remote server.
    /// Only used when <see cref="IsNativeTerminal"/> is true.
    /// </summary>
    event Action<string>? DataReceived;

    /// <summary>
    /// Sends user input (keystrokes) to the remote server.
    /// Only used when <see cref="IsNativeTerminal"/> is true.
    /// </summary>
    void SendInput(string text);

    /// <summary>
    /// Connects the session host to the remote endpoint.
    /// Default implementation is a no-op for terminal hosts.
    /// </summary>
    void Connect()
    {
    }

    /// <summary>
    /// Gets the detected operating system information of the remote host.
    /// Only populated for protocols supporting OS detection (e.g. SSH).
    /// </summary>
    string RemoteOsInfo => string.Empty;

    /// <summary>
    /// Gets the raw server version string sent during connection handshake (e.g., SSH-2.0-OpenSSH).
    /// </summary>
    string ServerVersion => string.Empty;

    /// <summary>
    /// Executes a non-interactive background command on the host (if supported, e.g. via an SSH exec channel)
    /// without polluting the interactive terminal shell.
    /// Returns null if not supported or if the command fails.
    /// </summary>
    Task<string?> ExecuteBackgroundCommandAsync(string command, System.Threading.CancellationToken cancellationToken = default)
    {
        return Task.FromResult<string?>(null);
    }
}
