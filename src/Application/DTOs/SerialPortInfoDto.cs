namespace NexusTerm.Application.DTOs;

/// <summary>
/// Represents a discovered serial (COM) communication port.
/// </summary>
/// <param name="PortName">System port identifier (e.g. "COM1", "COM3").</param>
/// <param name="Description">Human-readable device description (e.g. "USB-SERIAL CH340 (COM3)").</param>
/// <param name="Manufacturer">Hardware manufacturer, if available.</param>
public sealed record SerialPortInfoDto(
    string PortName,
    string Description,
    string? Manufacturer = null);
