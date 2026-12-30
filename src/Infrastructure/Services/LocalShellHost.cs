using System.Text;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Hosts a local shell (CMD.exe) session.
/// </summary>
public sealed class LocalShellHost : ISessionHost
{
    private Porta.Pty.IPtyConnection? _ptyConnection;
    private bool _isDisposed;
    private Action<string>? _dataReceived;
    private readonly StringBuilder _pendingOutput = new();

    /// <inheritdoc/>
    public int? ProcessId => _ptyConnection?.Pid;

    /// <inheritdoc/>
    public bool IsNativeTerminal => true;

    /// <inheritdoc/>
    public object? EmbeddedControl => null;

    /// <inheritdoc/>
    public event Action<string>? SessionTerminated;

#pragma warning disable CS0067
    /// <inheritdoc/>
    public event Action<string>? RemoteOsInfoDetected;
#pragma warning restore CS0067

    /// <inheritdoc/>
    public event Action<string>? DataReceived
    {
        add
        {
            _dataReceived += value;
            FlushPendingOutput();
        }
        remove { _dataReceived -= value; }
    }

    /// <summary>
    /// Starts the local shell process using a pseudo-terminal (ConPTY).
    /// </summary>
    public void Start()
    {
        Task.Run(async () =>
        {
            try
            {
                var options = new Porta.Pty.PtyOptions
                {
                    Name = "xterm-256color",
                    Cols = 120,
                    Rows = 30,
                    Cwd = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    App = "powershell.exe"
                };

                // Add OpenSSH to PATH if missing
                var envPath = Environment.GetEnvironmentVariable("PATH");
                string openSshPath = @"C:\Windows\System32\OpenSSH";
                if (envPath != null && !envPath.Contains(openSshPath))
                {
                    options.Environment = new Dictionary<string, string>
                    {
                        { "PATH", envPath + ";" + openSshPath }
                    };
                }

                _ptyConnection = await Porta.Pty.PtyProvider.SpawnAsync(options, CancellationToken.None);

                _ptyConnection.ProcessExited += (s, e) =>
                {
                    SessionTerminated?.Invoke($"Process exited with code: {e.ExitCode}");
                };

                // Read output continuously
                byte[] buffer = new byte[8192];
                while (!_isDisposed && _ptyConnection != null)
                {
                    int bytesRead = await _ptyConnection.ReaderStream.ReadAsync(buffer, 0, buffer.Length);
                    if (bytesRead > 0)
                    {
                        string text = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                        OnDataReceived(text);
                    }
                    else
                    {
                        break; // EOF
                    }
                }
            }
            catch (Exception ex)
            {
                OnDataReceived($"\r\n\x1b[31mTerminal Error: {ex.Message}\x1b[0m\r\n");
                SessionTerminated?.Invoke("Terminal error.");
            }
        });
    }

    /// <summary>
    /// Sends input to the pseudo-terminal.
    /// </summary>
    public void SendInput(string text)
    {
        if (_ptyConnection != null && !_isDisposed)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            try
            {
                _ptyConnection.WriterStream.Write(data, 0, data.Length);
                _ptyConnection.WriterStream.Flush();
            }
            catch { }
        }
    }

    /// <inheritdoc/>
    public void Resize(int width, int height)
    {
        // Simple sizing estimation
        int cols = Math.Max(10, width / 8);
        int rows = Math.Max(5, height / 16);
        ResizeTerminal(cols, rows, width, height);
    }

    /// <inheritdoc/>
    public void ResizeTerminal(int columns, int rows, int width, int height)
    {
        try
        {
            _ptyConnection?.Resize(columns, rows);
        }
        catch { }
    }

    /// <inheritdoc/>
    public void Attach(IntPtr parentHandle) { /* Not needed for native PTY sessions */ }

    /// <inheritdoc/>
    public void Detach() { /* Not needed for native PTY sessions */ }

    private void OnDataReceived(string text)
    {
        if (_dataReceived != null)
        {
            _dataReceived.Invoke(text);
        }
        else
        {
            lock (_pendingOutput)
            {
                _pendingOutput.Append(text);
            }
        }
    }

    private void FlushPendingOutput()
    {
        if (_dataReceived == null)
        {
            return;
        }

        string? buffered = null;
        lock (_pendingOutput)
        {
            if (_pendingOutput.Length > 0)
            {
                buffered = _pendingOutput.ToString();
                _pendingOutput.Clear();
            }
        }
        if (buffered != null)
        {
            _dataReceived.Invoke(buffered);
        }
    }

    /// <summary>
    /// Disposes the pseudo-terminal process.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        try
        {
            _ptyConnection?.Dispose();
        }
        catch { }
    }
}
