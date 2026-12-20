namespace NexusTerm.Domain.Models;

/// <summary>
/// Represents real-time server resource utilization metrics (CPU, RAM, Network).
/// </summary>
public sealed class ServerMetrics
{
    /// <summary>
    /// Overall CPU usage percentage (0.0 - 100.0).
    /// </summary>
    public double CpuPercent { get; init; }

    /// <summary>
    /// Used RAM in gigabytes.
    /// </summary>
    public double RamUsedGb { get; init; }

    /// <summary>
    /// Total RAM in gigabytes.
    /// </summary>
    public double RamTotalGb { get; init; }

    /// <summary>
    /// RAM usage percentage (0.0 - 100.0).
    /// </summary>
    public double RamPercent { get; init; }

    /// <summary>
    /// Formatted RAM text (e.g. "1.25 GB / 8.00 GB").
    /// </summary>
    public string RamText { get; init; } = string.Empty;

    /// <summary>
    /// Formatted network upload speed (e.g. "120.5 Kb/s").
    /// </summary>
    public string NetUpText { get; init; } = "0.00 Mb/s";

    /// <summary>
    /// Formatted network download speed (e.g. "1.45 Mb/s").
    /// </summary>
    public string NetDownText { get; init; } = "0.00 Mb/s";

    /// <summary>
    /// Operating system distribution name (e.g. "Ubuntu", "Debian", "CentOS").
    /// </summary>
    public string? OsName { get; init; }

    /// <summary>
    /// Operating system version (e.g. "22.04 LTS").
    /// </summary>
    public string? OsVersion { get; init; }

    /// <summary>
    /// Kernel release (e.g. "5.15.0-89-generic").
    /// </summary>
    public string? Kernel { get; init; }

    /// <summary>
    /// Hostname of the remote host.
    /// </summary>
    public string? Hostname { get; init; }

    /// <summary>
    /// Logged in username on the remote host.
    /// </summary>
    public string? Username { get; init; }
}
