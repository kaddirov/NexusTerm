using NexusTerm.Application.DTOs;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Provides port discovery operations for serial / COM devices.
/// </summary>
public interface ISerialPortDiscoveryService
{
    /// <summary>
    /// Gets all available serial (COM) ports currently present on the system.
    /// </summary>
    /// <returns>A read-only list of discovered serial port descriptions.</returns>
    IReadOnlyList<SerialPortInfoDto> GetAvailablePorts();
}
