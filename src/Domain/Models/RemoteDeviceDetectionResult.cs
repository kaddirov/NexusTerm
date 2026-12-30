namespace NexusTerm.Domain.Models;

/// <summary>
/// Family or category of the remote target operating system / network device.
/// </summary>
public enum OsFamily
{
    Unknown,
    Linux,
    Windows,
    FreeBsd,
    CiscoIos,
    CiscoNxOs,
    CiscoXr,
    HuaweiVrp,
    JuniperJunos,
    MikroTik,
    AristaEos,
    FortiOS,
    VyOS,
    ArubaOS
}

/// <summary>
/// Detailed detection information for a remote host (OS or network device).
/// </summary>
public class RemoteDeviceDetectionResult
{
    public OsFamily Family { get; set; } = OsFamily.Unknown;
    public string Name { get; set; } = "Inconnu";
    public string Version { get; set; } = string.Empty;
    public string KernelOrBuild { get; set; } = string.Empty;
    public string Hostname { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public bool IsNetworkEquipment => Family is OsFamily.CiscoIos or OsFamily.CiscoNxOs or OsFamily.CiscoXr
                                            or OsFamily.HuaweiVrp or OsFamily.JuniperJunos or OsFamily.MikroTik
                                            or OsFamily.AristaEos or OsFamily.FortiOS or OsFamily.VyOS or OsFamily.ArubaOS;

    public string IconEmoji => Family switch
    {
        OsFamily.Linux => "🐧",
        OsFamily.Windows => "🪟",
        OsFamily.FreeBsd => "😈",
        OsFamily.CiscoIos or OsFamily.CiscoNxOs or OsFamily.CiscoXr => "🌐",
        OsFamily.HuaweiVrp => "📡",
        OsFamily.JuniperJunos => "🔀",
        OsFamily.MikroTik => "📶",
        OsFamily.AristaEos => "🔌",
        OsFamily.FortiOS => "🛡️",
        OsFamily.VyOS => "🛣️",
        OsFamily.ArubaOS => "🌴",
        _ => "💻"
    };

    /// <summary>
    /// Serializes to the standard pipe-delimited format: Dist|Version|Kernel|Hostname|User|Family
    /// </summary>
    public string ToDelimitedString()
    {
        return $"{Name}|{Version}|{KernelOrBuild}|{Hostname}|{Username}|{Family}";
    }

    /// <summary>
    /// Parses the pipe-delimited format.
    /// </summary>
    public static RemoteDeviceDetectionResult FromDelimitedString(string? raw)
    {
        var result = new RemoteDeviceDetectionResult();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return result;
        }

        var parts = raw.Split('|');
        if (parts.Length > 0)
        {
            result.Name = parts[0].Trim();
        }

        if (parts.Length > 1)
        {
            result.Version = parts[1].Trim();
        }

        if (parts.Length > 2)
        {
            result.KernelOrBuild = parts[2].Trim();
        }

        if (parts.Length > 3)
        {
            result.Hostname = parts[3].Trim();
        }

        if (parts.Length > 4)
        {
            result.Username = parts[4].Trim();
        }

        if (parts.Length > 5 && Enum.TryParse<OsFamily>(parts[5].Trim(), true, out var parsedFamily))
        {
            result.Family = parsedFamily;
        }
        else
        {
            result.Family = InferFamilyFromName(result.Name);
        }

        return result;
    }

    private static OsFamily InferFamilyFromName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return OsFamily.Unknown;
        }

        var lower = name.ToLowerInvariant();
        if (lower.Contains("cisco nx-os") || lower.Contains("nxos"))
        {
            return OsFamily.CiscoNxOs;
        }

        if (lower.Contains("cisco ios-xr") || lower.Contains("ios xr"))
        {
            return OsFamily.CiscoXr;
        }

        if (lower.Contains("cisco"))
        {
            return OsFamily.CiscoIos;
        }

        if (lower.Contains("huawei") || lower.Contains("vrp"))
        {
            return OsFamily.HuaweiVrp;
        }

        if (lower.Contains("juniper") || lower.Contains("junos"))
        {
            return OsFamily.JuniperJunos;
        }

        if (lower.Contains("mikrotik") || lower.Contains("routeros"))
        {
            return OsFamily.MikroTik;
        }

        if (lower.Contains("arista") || lower.Contains("eos"))
        {
            return OsFamily.AristaEos;
        }

        if (lower.Contains("fortios") || lower.Contains("fortinet"))
        {
            return OsFamily.FortiOS;
        }

        if (lower.Contains("vyos"))
        {
            return OsFamily.VyOS;
        }

        if (lower.Contains("aruba") || lower.Contains("procurve") || lower.Contains("hp switch"))
        {
            return OsFamily.ArubaOS;
        }

        if (lower.Contains("windows"))
        {
            return OsFamily.Windows;
        }

        if (lower.Contains("freebsd") || lower.Contains("openbsd"))
        {
            return OsFamily.FreeBsd;
        }

        return OsFamily.Linux;
    }
}
