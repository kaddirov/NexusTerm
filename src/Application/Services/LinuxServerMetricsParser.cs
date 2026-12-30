using System;
using System.Globalization;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Services;

/// <summary>
/// Parser and state accumulator for Linux system metrics gathered from
/// /proc/stat, /proc/meminfo, and /proc/net/dev.
/// </summary>
public sealed class LinuxServerMetricsParser
{
    /// <summary>
    /// The shell probe command sent via SSH exec to collect metrics and OS distribution in a single network round-trip.
    /// Uses only standard POSIX / procfs tools present in every Linux distribution (including BusyBox).
    /// </summary>
    public const string MetricsProbeCommand = "cat /proc/stat 2>/dev/null | head -n 1; echo \"===MEM===\"; cat /proc/meminfo 2>/dev/null | grep -E '^(MemTotal|MemAvailable|MemFree|Buffers|Cached):'; echo \"===NET===\"; cat /proc/net/dev 2>/dev/null; echo \"===OS===\"; [ -f /etc/os-release ] && cat /etc/os-release 2>/dev/null; echo \"---KERNEL---\"; uname -r 2>/dev/null; echo \"---HOSTNAME---\"; hostname 2>/dev/null; echo \"---USER---\"; whoami 2>/dev/null";

    private long _prevCpuTotal;
    private long _prevCpuIdle;
    private long _prevRxBytes;
    private long _prevTxBytes;
    private DateTime? _prevNetTimestamp;

    /// <summary>
    /// Parses the raw command output and returns updated <see cref="ServerMetrics"/>,
    /// or null if the output does not contain valid Linux procfs data.
    /// </summary>
    public ServerMetrics? Parse(string? rawOutput)
    {
        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return null;
        }

        string[] sections = rawOutput.Split(new[] { "===MEM===", "===NET===", "===OS===" }, StringSplitOptions.None);
        if (sections.Length < 3)
        {
            return null;
        }

        string cpuSection = sections[0].Trim();
        string memSection = sections[1].Trim();
        string netSection = sections[2].Trim();
        string? osSection = sections.Length > 3 ? sections[3].Trim() : null;

        bool hasCpu = TryParseCpu(cpuSection, out double cpuPercent);
        bool hasMem = TryParseMem(memSection, out double ramUsedGb, out double ramTotalGb, out double ramPercent, out string ramText);
        TryParseNet(netSection, out string netUpText, out string netDownText);

        if (!hasCpu && !hasMem)
        {
            return null;
        }

        string? osName = null;
        string? osVersion = null;
        string? kernel = null;
        string? hostname = null;
        string? username = null;

        if (!string.IsNullOrWhiteSpace(osSection))
        {
            TryParseOs(osSection, out osName, out osVersion, out kernel, out hostname, out username);
        }

        return new ServerMetrics
        {
            CpuPercent = cpuPercent,
            RamUsedGb = ramUsedGb,
            RamTotalGb = ramTotalGb,
            RamPercent = ramPercent,
            RamText = ramText,
            NetUpText = netUpText,
            NetDownText = netDownText,
            OsName = osName,
            OsVersion = osVersion,
            Kernel = kernel,
            Hostname = hostname,
            Username = username
        };
    }

    private static void TryParseOs(string osSection, out string? osName, out string? osVersion, out string? kernel, out string? hostname, out string? username)
    {
        osName = null;
        osVersion = null;
        kernel = null;
        hostname = null;
        username = null;

        var lines = osSection.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        int state = 0; // 0 = os-release, 1 = kernel, 2 = hostname, 3 = user

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Equals("---KERNEL---", StringComparison.OrdinalIgnoreCase)) { state = 1; continue; }
            if (line.Equals("---HOSTNAME---", StringComparison.OrdinalIgnoreCase)) { state = 2; continue; }
            if (line.Equals("---USER---", StringComparison.OrdinalIgnoreCase)) { state = 3; continue; }

            if (state == 0)
            {
                if (line.StartsWith("NAME=", StringComparison.OrdinalIgnoreCase))
                {
                    osName = line.Substring(5).Trim('"', '\'');
                }
                else if (line.StartsWith("VERSION=", StringComparison.OrdinalIgnoreCase))
                {
                    osVersion = line.Substring(8).Trim('"', '\'');
                }
                else if (string.IsNullOrEmpty(osVersion) && line.StartsWith("VERSION_ID=", StringComparison.OrdinalIgnoreCase))
                {
                    osVersion = line.Substring(11).Trim('"', '\'');
                }
            }
            else if (state == 1)
            {
                kernel = line;
            }
            else if (state == 2)
            {
                hostname = line;
            }
            else if (state == 3)
            {
                username = line;
            }
        }
    }

    private bool TryParseCpu(string cpuSection, out double cpuPercent)
    {
        cpuPercent = 0.0;
        var lines = cpuSection.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("cpu ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5)
            {
                continue;
            }

            if (long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long user) &&
                long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long nice) &&
                long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long system) &&
                long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long idle))
            {
                long iowait = parts.Length > 5 && long.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out long iw) ? iw : 0;
                long irq = parts.Length > 6 && long.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out long iq) ? iq : 0;
                long softirq = parts.Length > 7 && long.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out long siq) ? siq : 0;
                long steal = parts.Length > 8 && long.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out long st) ? st : 0;

                long idleTotal = idle + iowait;
                long nonIdle = user + nice + system + irq + softirq + steal;
                long total = idleTotal + nonIdle;

                if (_prevCpuTotal > 0 && total > _prevCpuTotal)
                {
                    long totalDelta = total - _prevCpuTotal;
                    long idleDelta = idleTotal - _prevCpuIdle;
                    if (totalDelta > 0 && idleDelta <= totalDelta)
                    {
                        cpuPercent = Math.Round((1.0 - (double)idleDelta / totalDelta) * 100.0, 1);
                    }
                }
                else if (total > 0)
                {
                    // Initial sample ratio
                    cpuPercent = Math.Round((1.0 - (double)idleTotal / total) * 100.0, 1);
                }

                _prevCpuTotal = total;
                _prevCpuIdle = idleTotal;
                cpuPercent = Math.Max(0.0, Math.Min(100.0, cpuPercent));
                return true;
            }
        }

        return false;
    }

    private static bool TryParseMem(string memSection, out double ramUsedGb, out double ramTotalGb, out double ramPercent, out string ramText)
    {
        ramUsedGb = 0;
        ramTotalGb = 0;
        ramPercent = 0;
        ramText = string.Empty;

        long memTotalKb = 0;
        long memAvailableKb = 0;
        long memFreeKb = 0;
        long buffersKb = 0;
        long cachedKb = 0;

        var lines = memSection.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var parts = line.Split(':', StringSplitOptions.TrimEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            string key = parts[0];
            string valStr = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            if (!long.TryParse(valStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out long valKb))
            {
                continue;
            }

            if (key.Equals("MemTotal", StringComparison.OrdinalIgnoreCase))
            {
                memTotalKb = valKb;
            }
            else if (key.Equals("MemAvailable", StringComparison.OrdinalIgnoreCase))
            {
                memAvailableKb = valKb;
            }
            else if (key.Equals("MemFree", StringComparison.OrdinalIgnoreCase))
            {
                memFreeKb = valKb;
            }
            else if (key.Equals("Buffers", StringComparison.OrdinalIgnoreCase))
            {
                buffersKb = valKb;
            }
            else if (key.Equals("Cached", StringComparison.OrdinalIgnoreCase))
            {
                cachedKb = valKb;
            }
        }

        if (memTotalKb <= 0)
        {
            return false;
        }

        long usedKb;
        if (memAvailableKb > 0)
        {
            usedKb = memTotalKb - memAvailableKb;
        }
        else
        {
            usedKb = memTotalKb - (memFreeKb + buffersKb + cachedKb);
        }

        if (usedKb < 0)
        {
            usedKb = 0;
        }

        ramTotalGb = Math.Round(memTotalKb / (1024.0 * 1024.0), 2);
        ramUsedGb = Math.Round(usedKb / (1024.0 * 1024.0), 2);
        ramPercent = ramTotalGb > 0 ? Math.Round((ramUsedGb / ramTotalGb) * 100.0, 1) : 0.0;
        ramPercent = Math.Max(0.0, Math.Min(100.0, ramPercent));
        ramText = $"{ramUsedGb.ToString("0.00", CultureInfo.InvariantCulture)} GB / {ramTotalGb.ToString("0.00", CultureInfo.InvariantCulture)} GB";

        return true;
    }

    private void TryParseNet(string netSection, out string netUpText, out string netDownText)
    {
        netUpText = "0.00 Mb/s";
        netDownText = "0.00 Mb/s";

        long totalRx = 0;
        long totalTx = 0;

        var lines = netSection.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            int colonIndex = rawLine.IndexOf(':');
            if (colonIndex <= 0)
            {
                continue;
            }

            string iface = rawLine.Substring(0, colonIndex).Trim();
            if (iface.Equals("lo", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string data = rawLine.Substring(colonIndex + 1);
            var parts = data.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 9)
            {
                if (long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long rx) &&
                    long.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out long tx))
                {
                    totalRx += rx;
                    totalTx += tx;
                }
            }
        }

        DateTime now = DateTime.UtcNow;
        if (_prevNetTimestamp.HasValue)
        {
            double elapsedSeconds = (now - _prevNetTimestamp.Value).TotalSeconds;
            if (elapsedSeconds >= 0.5)
            {
                long deltaRx = totalRx - _prevRxBytes;
                long deltaTx = totalTx - _prevTxBytes;

                if (deltaRx >= 0 && deltaTx >= 0)
                {
                    double rxBitsPerSec = (deltaRx * 8.0) / elapsedSeconds;
                    double txBitsPerSec = (deltaTx * 8.0) / elapsedSeconds;

                    netDownText = FormatSpeed(rxBitsPerSec);
                    netUpText = FormatSpeed(txBitsPerSec);
                }
            }
        }

        _prevRxBytes = totalRx;
        _prevTxBytes = totalTx;
        _prevNetTimestamp = now;
    }

    /// <summary>
    /// Formats transfer speed from bits per second to human-readable format (Mb/s, Kb/s, b/s).
    /// </summary>
    /// <param name="bitsPerSec">Speed in bits per second.</param>
    /// <returns>Formatted speed string.</returns>
    public static string FormatSpeed(double bitsPerSec)
    {
        if (bitsPerSec >= 1_000_000.0)
        {
            return (bitsPerSec / 1_000_000.0).ToString("0.00", CultureInfo.InvariantCulture) + " Mb/s";
        }
        if (bitsPerSec >= 1_000.0)
        {
            return (bitsPerSec / 1_000.0).ToString("0.0", CultureInfo.InvariantCulture) + " Kb/s";
        }
        return bitsPerSec.ToString("0", CultureInfo.InvariantCulture) + " b/s";
    }

    /// <summary>
    /// Resets cached cumulative counters.
    /// </summary>
    public void Reset()
    {
        _prevCpuTotal = 0;
        _prevCpuIdle = 0;
        _prevRxBytes = 0;
        _prevTxBytes = 0;
        _prevNetTimestamp = null;
    }
}
