using System.IO.Ports;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.Interfaces;

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Discovers available COM ports using WMI (Win32_PnPEntity) with fallback to <see cref="SerialPort.GetPortNames"/>.
/// </summary>
public sealed class SerialPortDiscoveryService : ISerialPortDiscoveryService
{
    private static readonly Regex ComPortRegex = new(@"\((COM\d+)\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private readonly ILogger<SerialPortDiscoveryService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SerialPortDiscoveryService"/> class.
    /// </summary>
    /// <param name="logger">Structured logger instance.</param>
    public SerialPortDiscoveryService(ILogger<SerialPortDiscoveryService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc/>
    public IReadOnlyList<SerialPortInfoDto> GetAvailablePorts()
    {
        var result = new Dictionary<string, SerialPortInfoDto>(StringComparer.OrdinalIgnoreCase);

        // 1. Try high-level WMI detection to obtain user-friendly device names
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Caption, DeviceID, Manufacturer, Name FROM Win32_PnPEntity WHERE ClassGuid=\"{4d36e978-e325-11ce-bfc1-08002be10318}\" OR Name LIKE '%(COM%)'");

            foreach (ManagementBaseObject obj in searcher.Get())
            {
                using (obj)
                {
                    string? name = obj["Name"]?.ToString() ?? obj["Caption"]?.ToString();
                    string? manufacturer = obj["Manufacturer"]?.ToString();

                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    var match = ComPortRegex.Match(name);
                    if (match.Success)
                    {
                        string portName = match.Groups[1].Value.ToUpperInvariant();
                        result[portName] = new SerialPortInfoDto(
                            PortName: portName,
                            Description: name,
                            Manufacturer: manufacturer);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "WMI serial port query failed. Falling back to SerialPort.GetPortNames().");
        }

        // 2. Fallback / Complement with standard SerialPort.GetPortNames()
        try
        {
            foreach (string port in SerialPort.GetPortNames())
            {
                string cleanPort = port.Trim().ToUpperInvariant();
                if (!result.ContainsKey(cleanPort))
                {
                    result[cleanPort] = new SerialPortInfoDto(
                        PortName: cleanPort,
                        Description: $"{cleanPort} (Port Série Standard)",
                        Manufacturer: "Generic");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to query SerialPort.GetPortNames().");
        }

        return result.Values
            .OrderBy(p => ExtractPortNumber(p.PortName))
            .ToList();
    }

    private static int ExtractPortNumber(string portName)
    {
        if (portName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(portName[3..], out int num))
        {
            return num;
        }
        return 9999;
    }
}
