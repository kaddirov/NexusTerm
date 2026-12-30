using System.IO.Ports;
using System.Text;
using Microsoft.Extensions.Logging;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Hosts an interactive serial port (RS-232 / UART) session compatible with the WebView2 / xterm.js terminal.
/// </summary>
public sealed class SerialSessionHost : ISessionHost
{
    private readonly SerialPort _serialPort;
    private readonly ILogger<SerialSessionHost> _logger;
    private readonly CancellationTokenSource _cts = new();
    private Task? _readLoopTask;
    private bool _disposed;

    /// <inheritdoc/>
    public int? ProcessId => null;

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
    public event Action<string>? DataReceived;

    /// <summary>
    /// Initializes a new instance of the <see cref="SerialSessionHost"/> class.
    /// </summary>
    /// <param name="portName">System port name (e.g. COM1).</param>
    /// <param name="baudRate">Baud rate (bits per second).</param>
    /// <param name="dataBits">Data bits (typically 8).</param>
    /// <param name="parity">Parity bit setting.</param>
    /// <param name="stopBits">Stop bits setting.</param>
    /// <param name="handshake">Flow control handshake.</param>
    /// <param name="logger">Structured logger.</param>
    public SerialSessionHost(
        string portName,
        int baudRate,
        int dataBits,
        Parity parity,
        StopBits stopBits,
        Handshake handshake,
        ILogger<SerialSessionHost> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _serialPort = new SerialPort(portName, baudRate, parity, dataBits, stopBits)
        {
            Handshake = handshake,
            ReadTimeout = 500,
            WriteTimeout = 2000,
            Encoding = Encoding.UTF8,
            DtrEnable = true,
            RtsEnable = true
        };
    }

    /// <summary>
    /// Opens the serial port and starts the background read loop.
    /// </summary>
    public void Start()
    {
        try
        {
            _serialPort.Open();
            _logger.LogInformation("Serial port {Port} opened at {BaudRate} baud.", _serialPort.PortName, _serialPort.BaudRate);

            // Announce connection to the terminal
            DataReceived?.Invoke($"\r\n\x1b[32m[NexusTerm] Connected to {_serialPort.PortName} ({_serialPort.BaudRate} bps, {_serialPort.DataBits}{_serialPort.Parity.ToString()[0]}{(_serialPort.StopBits == StopBits.One ? "1" : _serialPort.StopBits.ToString())})\x1b[0m\r\n");

            _readLoopTask = Task.Run(ReadLoopAsync, _cts.Token);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open serial port {Port}.", _serialPort.PortName);
            SessionTerminated?.Invoke($"Failed to open serial port {_serialPort.PortName}: {ex.Message}");
            throw;
        }
    }

    /// <inheritdoc/>
    public void SendInput(string text)
    {
        if (_disposed || !_serialPort.IsOpen)
        {
            return;
        }

        try
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            _serialPort.Write(bytes, 0, bytes.Length);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write data to serial port {Port}.", _serialPort.PortName);
        }
    }

    private async Task ReadLoopAsync()
    {
        byte[] buffer = new byte[4096];

        while (!_cts.Token.IsCancellationRequested && _serialPort.IsOpen)
        {
            try
            {
                int bytesRead = await _serialPort.BaseStream.ReadAsync(buffer, 0, buffer.Length, _cts.Token);
                if (bytesRead > 0)
                {
                    string text = Encoding.UTF8.GetString(buffer, 0, bytesRead);
                    DataReceived?.Invoke(text);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (TimeoutException)
            {
                // Normal timeout on BaseStream read
            }
            catch (Exception ex)
            {
                if (!_disposed && !_cts.Token.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Error reading from serial port {Port}.", _serialPort.PortName);
                    SessionTerminated?.Invoke($"Serial connection closed: {ex.Message}");
                }
                break;
            }
        }
    }

    /// <inheritdoc/>
    public void Attach(IntPtr parentHandle) { }

    /// <inheritdoc/>
    public void Detach() { }

    /// <inheritdoc/>
    public void Resize(int width, int height) { }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _cts.Cancel();
        try
        {
            if (_serialPort.IsOpen)
            {
                _serialPort.Close();
            }
            _serialPort.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Exception while disposing serial port {Port}.", _serialPort.PortName);
        }

        _cts.Dispose();
        SessionTerminated?.Invoke("Session ended.");
    }
}
