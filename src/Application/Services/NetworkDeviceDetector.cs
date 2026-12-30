using System.Text.RegularExpressions;
using NexusTerm.Domain.Models;

namespace NexusTerm.Application.Services;

/// <summary>
/// Robust behavioral and structural detector for operating systems and network devices (Cisco, Huawei, Juniper, MikroTik, Linux, etc.)
/// Does NOT rely blindly on mutable banners. Uses CLI error grammar, prompt structures, and fallback command probes.
/// </summary>
public static class NetworkDeviceDetector
{
    // Regex patterns for vendor-specific prompt structure (ANSI-safe)
    // We use [^a-zA-Z0-9]*$ instead of \s*$ to tolerate leftover ANSI characters (like VT100 'ESC =' which leaves '=')
    private static readonly Regex HuaweiPromptRegex = new(@"(?:<(?<host>[A-Za-z0-9_.\-]+)>|\[(?<host>[A-Za-z0-9_.\-]+)(?:-[^\]]+)?\])[^a-zA-Z0-9]*$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex MikroTikPromptRegex = new(@"\[(?<user>[^@]+)@(?<host>[^\]]+)\]\s*>[^a-zA-Z0-9]*$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex JuniperPromptRegex = new(@"(?:(?<user>[A-Za-z0-9_.\-]+)@(?<host>[A-Za-z0-9_.\-]+)[>%#][^a-zA-Z0-9]*$)|(?:\[edit[^\s]*\])", RegexOptions.Compiled | RegexOptions.Multiline);
    // Cisco/Aruba prompt: hostname followed by optional mode in parens, then > or #
    // MUST NOT match Linux (user@host:path$) or Juniper (user@host#) — both contain '@'
    // Requires: no '@' before the '#'/'>', hostname ≥ 2 chars, alphanumeric with hyphens/underscores/dots
    private static readonly Regex CiscoPromptRegex = new(@"(?:^|\r|\n)?\s*(?!.*@)(?<host>[A-Za-z0-9][A-Za-z0-9_.\-]{1,})(?:\([^)]{1,20}\))?[>#]\s*[^a-zA-Z0-9]*$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex LinuxPromptRegex = new(@"(?<user>[A-Za-z0-9_.\-]+)@(?<host>[A-Za-z0-9_.\-]+):(?<path>[^$#\n\r]*)[$#][^a-zA-Z0-9]*$", RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>
    /// Parses and identifies an operating system or network equipment from command execution outputs.
    /// </summary>
    public static RemoteDeviceDetectionResult AnalyzeResponses(
        string? unixProbeResult,
        string? showVersionResult,
        string? displayVersionResult,
        string? mikrotikResult,
        string? promptSample,
        string? serverVersion = null)
    {
        var result = new RemoteDeviceDetectionResult();

        // ─────────────────────────────────────────────────────────────
        // 1. Check Unix / Linux Probe first (if standard Linux probe succeeded)
        // ─────────────────────────────────────────────────────────────
        if (!string.IsNullOrWhiteSpace(unixProbeResult) && unixProbeResult.Contains("Linux", StringComparison.OrdinalIgnoreCase))
        {
            return ParseLinuxProbe(unixProbeResult);
        }

        if (!string.IsNullOrWhiteSpace(unixProbeResult) &&
            (unixProbeResult.Contains("FreeBSD", StringComparison.OrdinalIgnoreCase) || unixProbeResult.Contains("OpenBSD", StringComparison.OrdinalIgnoreCase)))
        {
            result.Family = OsFamily.FreeBsd;
            result.Name = unixProbeResult.Contains("OpenBSD", StringComparison.OrdinalIgnoreCase) ? "OpenBSD" : "FreeBSD";
            result.Version = ExtractFirstWordAfter(unixProbeResult, result.Name) ?? "";
            return result;
        }

        // ─────────────────────────────────────────────────────────────
        // 2. Analyze "show version" response (Cisco / Juniper / Arista / Fortinet / VyOS)
        // ─────────────────────────────────────────────────────────────
        if (!string.IsNullOrWhiteSpace(showVersionResult))
        {
            string sv = showVersionResult;

            // Cisco IOS / IOS-XE
            if (sv.Contains("Cisco IOS Software", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Cisco Internetwork Operating System", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("IOS (tm)", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("IOS-XE Software", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("C9404", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Catalyst", StringComparison.OrdinalIgnoreCase) ||
                (sv.Contains("cisco", StringComparison.OrdinalIgnoreCase) && sv.Contains("processor", StringComparison.OrdinalIgnoreCase)))
            {
                result.Family = OsFamily.CiscoIos;
                result.Name = sv.Contains("IOS-XE", StringComparison.OrdinalIgnoreCase) || sv.Contains("C94", StringComparison.OrdinalIgnoreCase)
                    ? "Cisco IOS-XE"
                    : "Cisco IOS";
                result.Version = ExtractCiscoVersion(sv);
                result.KernelOrBuild = ExtractCiscoModel(sv);
                result.Hostname = ExtractCiscoHostname(sv) ?? ExtractHostnameFromPrompt(promptSample) ?? string.Empty;
                return result;
            }

            // Cisco NX-OS
            if (sv.Contains("Nexus Operating System", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Cisco NX-OS", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("system: version", StringComparison.OrdinalIgnoreCase) && sv.Contains("nx-os", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.CiscoNxOs;
                result.Name = "Cisco NX-OS";
                result.Version = ExtractNxOsVersion(sv);
                return result;
            }

            // Cisco IOS-XR
            if (sv.Contains("Cisco IOS XR", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.CiscoXr;
                result.Name = "Cisco IOS-XR";
                result.Version = ExtractCiscoVersion(sv);
                return result;
            }

            // Juniper Junos
            if (sv.Contains("JUNOS Software", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Junos:", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("JUNOS Base OS", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.JuniperJunos;
                result.Name = "Juniper Junos";
                result.Version = ExtractJunosVersion(sv);
                result.KernelOrBuild = ExtractJunosModel(sv);
                return result;
            }

            // Arista EOS
            if (sv.Contains("Arista Networks EOS", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Software image version:", StringComparison.OrdinalIgnoreCase) && sv.Contains("Arista", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.AristaEos;
                result.Name = "Arista EOS";
                result.Version = ExtractAristaVersion(sv);
                return result;
            }

            // VyOS
            if (sv.Contains("VyOS", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.VyOS;
                result.Name = "VyOS";
                result.Version = ExtractVyOsVersion(sv);
                return result;
            }

            // Fortinet FortiOS
            if (sv.Contains("FortiOS", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("FortiGate", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.FortiOS;
                result.Name = "Fortinet FortiOS";
                result.Version = ExtractFortiOSVersion(sv);
                return result;
            }

            // HP ProCurve / ArubaOS-Switch
            if (sv.Contains("ProCurve", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("ArubaOS", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Hewlett-Packard", StringComparison.OrdinalIgnoreCase) ||
                sv.Contains("Hewlett Packard", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.ArubaOS;
                result.Name = "ArubaOS / HP ProCurve";
                result.Hostname = ExtractCiscoHostname(sv) ?? ExtractHostnameFromPrompt(promptSample) ?? string.Empty;
                return result;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // 3. Analyze "display version" response (Huawei VRP / H3C Comware)
        // ─────────────────────────────────────────────────────────────
        if (!string.IsNullOrWhiteSpace(displayVersionResult))
        {
            string dv = displayVersionResult;
            if (dv.Contains("Huawei Versatile Routing Platform", StringComparison.OrdinalIgnoreCase) ||
                dv.Contains("VRP (R) Software", StringComparison.OrdinalIgnoreCase) ||
                dv.Contains("VRP software", StringComparison.OrdinalIgnoreCase) ||
                dv.Contains("Huawei Technologies Co., Ltd.", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.HuaweiVrp;
                result.Name = "Huawei VRP";
                result.Version = ExtractHuaweiVersion(dv);
                result.KernelOrBuild = ExtractHuaweiModel(dv);
                return result;
            }

            if (dv.Contains("H3C Comware", StringComparison.OrdinalIgnoreCase) ||
                dv.Contains("H3C Technologies", StringComparison.OrdinalIgnoreCase))
            {
                result.Family = OsFamily.HuaweiVrp;
                result.Name = "H3C Comware";
                result.Version = ExtractHuaweiVersion(dv);
                return result;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // 4. Analyze MikroTik RouterOS output
        // ─────────────────────────────────────────────────────────────
        if (!string.IsNullOrWhiteSpace(mikrotikResult))
        {
            if (mikrotikResult.Contains("MikroTik", StringComparison.OrdinalIgnoreCase) ||
                mikrotikResult.Contains("RouterOS", StringComparison.OrdinalIgnoreCase) ||
                (mikrotikResult.Contains("factory-software", StringComparison.OrdinalIgnoreCase) && mikrotikResult.Contains("version:", StringComparison.OrdinalIgnoreCase)))
            {
                result.Family = OsFamily.MikroTik;
                result.Name = "MikroTik RouterOS";
                result.Version = ExtractMikroTikVersion(mikrotikResult);
                return result;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // 5. Behavioral CLI Error & Grammar Analysis (Discerning Vendor syntax errors)
        // ─────────────────────────────────────────────────────────────
        // If "show version" gave an error typical of Huawei VRP:
        // "% Unrecognized command found at '^' position." or "% Ambiguous command found"
        if (!string.IsNullOrWhiteSpace(showVersionResult) &&
            (showVersionResult.Contains("Unrecognized command found at", StringComparison.OrdinalIgnoreCase) ||
             showVersionResult.Contains("Ambiguous command found at", StringComparison.OrdinalIgnoreCase) ||
             showVersionResult.Contains("Wrong parameter found at", StringComparison.OrdinalIgnoreCase)))
        {
            result.Family = OsFamily.HuaweiVrp;
            result.Name = "Huawei VRP";
            return result;
        }

        // If "display version" gave an error typical of Cisco IOS:
        // "% Invalid input detected at '^' marker."
        if (!string.IsNullOrWhiteSpace(displayVersionResult) &&
            (displayVersionResult.Contains("Invalid input detected at", StringComparison.OrdinalIgnoreCase) ||
             displayVersionResult.Contains("% Unknown command", StringComparison.OrdinalIgnoreCase)))
        {
            result.Family = OsFamily.CiscoIos;
            result.Name = "Cisco IOS";
            return result;
        }

        // ─────────────────────────────────────────────────────────────
        // 6. Prompt Grammar Fallback (When commands are restricted/permission denied)
        // ─────────────────────────────────────────────────────────────
        if (!string.IsNullOrWhiteSpace(promptSample))
        {
            if (HuaweiPromptRegex.IsMatch(promptSample))
            {
                var match = HuaweiPromptRegex.Match(promptSample);
                result.Family = OsFamily.HuaweiVrp;
                result.Name = "Huawei VRP";
                result.Hostname = match.Groups["host"].Value;
                return result;
            }

            if (MikroTikPromptRegex.IsMatch(promptSample))
            {
                var match = MikroTikPromptRegex.Match(promptSample);
                result.Family = OsFamily.MikroTik;
                result.Name = "MikroTik RouterOS";
                result.Username = match.Groups["user"].Value;
                result.Hostname = match.Groups["host"].Value;
                return result;
            }

            if (JuniperPromptRegex.IsMatch(promptSample))
            {
                var match = JuniperPromptRegex.Match(promptSample);
                result.Family = OsFamily.JuniperJunos;
                result.Name = "Juniper Junos";
                if (match.Groups["host"].Success)
                {
                    result.Hostname = match.Groups["host"].Value;
                }

                if (match.Groups["user"].Success)
                {
                    result.Username = match.Groups["user"].Value;
                }

                return result;
            }

            if (LinuxPromptRegex.IsMatch(promptSample))
            {
                var match = LinuxPromptRegex.Match(promptSample);
                result.Family = OsFamily.Linux;
                result.Name = "Linux";
                result.Username = match.Groups["user"].Value;
                result.Hostname = match.Groups["host"].Value;
                return result;
            }

            if (CiscoPromptRegex.IsMatch(promptSample))
            {
                var match = CiscoPromptRegex.Match(promptSample);
                result.Hostname = match.Groups["host"].Value;
                string hostLower = result.Hostname.ToLowerInvariant();

                bool isArubaHost = hostLower.Contains("2530") || hostLower.Contains("2920") || hostLower.Contains("2930") ||
                                   hostLower.Contains("5406") || hostLower.Contains("aruba") || hostLower.Contains("procurve") ||
                                   hostLower.Contains("provision") || hostLower.Contains("hpe") || hostLower.Contains("hp-");

                bool isOpenSshDaemon = !string.IsNullOrWhiteSpace(serverVersion) &&
                                       (serverVersion.Contains("OpenSSH", StringComparison.OrdinalIgnoreCase) || serverVersion.Contains("dropbear", StringComparison.OrdinalIgnoreCase));

                // Detect Aruba or HP ProCurve switch
                if (isArubaHost || isOpenSshDaemon)
                {
                    result.Family = OsFamily.ArubaOS;
                    result.Name = "ArubaOS / HP ProCurve";
                }
                // Detect other vendors by server version
                else if (!string.IsNullOrWhiteSpace(serverVersion) &&
                         (serverVersion.Contains("VRP", StringComparison.OrdinalIgnoreCase) || serverVersion.Contains("HUAWEI", StringComparison.OrdinalIgnoreCase)))
                {
                    result.Family = OsFamily.HuaweiVrp;
                    result.Name = "Huawei VRP";
                }
                else if (!string.IsNullOrWhiteSpace(serverVersion) && serverVersion.Contains("ROSSH", StringComparison.OrdinalIgnoreCase))
                {
                    result.Family = OsFamily.MikroTik;
                    result.Name = "MikroTik RouterOS";
                }
                else
                {
                    // Default for standard Cisco / Cisco-like prompt
                    result.Family = OsFamily.CiscoIos;
                    result.Name = "Cisco Device";
                }
                return result;
            }
        }

        result.Family = OsFamily.Unknown;
        result.Name = "Système distant";
        return result;
    }

    private static RemoteDeviceDetectionResult ParseLinuxProbe(string rawResult)
    {
        var result = new RemoteDeviceDetectionResult
        {
            Family = OsFamily.Linux,
            Name = "Linux"
        };

        var lines = rawResult.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        int state = 0; // 0 = OS-release, 1 = Kernel, 2 = Hostname, 3 = User

        foreach (var line in lines)
        {
            if (line.Equals("---KERNEL---", StringComparison.OrdinalIgnoreCase)) { state = 1; continue; }
            if (line.Equals("---HOSTNAME---", StringComparison.OrdinalIgnoreCase)) { state = 2; continue; }
            if (line.Equals("---USER---", StringComparison.OrdinalIgnoreCase)) { state = 3; continue; }

            if (state == 0)
            {
                if (line.StartsWith("NAME=", StringComparison.OrdinalIgnoreCase))
                {
                    result.Name = line.Substring(5).Trim('"');
                }
                else if (line.StartsWith("VERSION=", StringComparison.OrdinalIgnoreCase))
                {
                    result.Version = line.Substring(8).Trim('"');
                }
                else if (string.IsNullOrEmpty(result.Version) && line.StartsWith("VERSION_ID=", StringComparison.OrdinalIgnoreCase))
                {
                    result.Version = line.Substring(11).Trim('"');
                }
            }
            else if (state == 1)
            {
                result.KernelOrBuild = line.Trim();
            }
            else if (state == 2)
            {
                result.Hostname = line.Trim();
            }
            else if (state == 3)
            {
                result.Username = line.Trim();
            }
        }

        return result;
    }

    private static string? ExtractCiscoHostname(string text)
    {
        var m = Regex.Match(text, @"^([A-Za-z0-9_.\-]+)\s+uptime\s+is", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        if (m.Success)
        {
            return m.Groups[1].Value.Trim();
        }

        var m2 = Regex.Match(text, @"cisco\s+[A-Za-z0-9\-]+\s+\([^\)]+\)\s+processor.*?\s+with.*?\n([A-Za-z0-9_.\-]+)#", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (m2.Success)
        {
            return m2.Groups[1].Value.Trim();
        }

        return null;
    }

    private static string? ExtractHostnameFromPrompt(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return null;
        }

        var mCisco = Regex.Match(prompt, @"(?:^|\n|\r)\s*([A-Za-z0-9_.\-]+)(?:\([^)]+\))?[>#]\s*$", RegexOptions.Multiline);
        if (mCisco.Success)
        {
            return mCisco.Groups[1].Value.Trim();
        }

        var mHuawei = Regex.Match(prompt, @"(?:<|\[)([A-Za-z0-9_.\-]+)(?:-[^\]]+)?(?:>|\])");
        if (mHuawei.Success)
        {
            return mHuawei.Groups[1].Value.Trim();
        }

        return null;
    }

    private static string ExtractCiscoVersion(string text)
    {
        var m = Regex.Match(text, @"Version\s+([0-9a-zA-Z\(\)\.\:\-]+),", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string ExtractCiscoModel(string text)
    {
        var m = Regex.Match(text, @"cisco\s+([A-Za-z0-9\-]+)\s+\([^\)]+\)\s+processor", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return m.Groups[1].Value;
        }

        var m2 = Regex.Match(text, @"Model number\s*:\s*([A-Za-z0-9\-]+)", RegexOptions.IgnoreCase);
        return m2.Success ? m2.Groups[1].Value : string.Empty;
    }

    private static string ExtractNxOsVersion(string text)
    {
        var m = Regex.Match(text, @"system:\s+version\s+([0-9a-zA-Z\.\(\)]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string ExtractJunosVersion(string text)
    {
        var m = Regex.Match(text, @"Junos:\s*([0-9a-zA-Z\.\-R]+)", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return m.Groups[1].Value;
        }

        var m2 = Regex.Match(text, @"JUNOS\s+([0-9a-zA-Z\.\-R]+)", RegexOptions.IgnoreCase);
        return m2.Success ? m2.Groups[1].Value : string.Empty;
    }

    private static string ExtractJunosModel(string text)
    {
        var m = Regex.Match(text, @"Model:\s*([A-Za-z0-9\-]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string ExtractHuaweiVersion(string text)
    {
        var m = Regex.Match(text, @"VRP\s*\(R\)\s*software,\s*Version\s*([0-9a-zA-Z\.\(\)\-_ ]+?)(?:\r|\n|$)", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return m.Groups[1].Value.Trim();
        }

        var m2 = Regex.Match(text, @"Version\s+([0-9a-zA-Z\.\(\)\-_ ]+?)(?:\r|\n|$)", RegexOptions.IgnoreCase);
        return m2.Success ? m2.Groups[1].Value.Trim() : string.Empty;
    }

    private static string ExtractHuaweiModel(string text)
    {
        var m = Regex.Match(text, @"HUAWEI\s+([A-Za-z0-9\-]+)\s+uptime", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            return m.Groups[1].Value;
        }

        var m2 = Regex.Match(text, @"Quidway\s+([A-Za-z0-9\-]+)", RegexOptions.IgnoreCase);
        return m2.Success ? m2.Groups[1].Value : string.Empty;
    }

    private static string ExtractMikroTikVersion(string text)
    {
        var m = Regex.Match(text, @"version:\s*([0-9a-zA-Z\.\-]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string ExtractAristaVersion(string text)
    {
        var m = Regex.Match(text, @"Software image version:\s*([0-9a-zA-Z\.\-]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string ExtractVyOsVersion(string text)
    {
        var m = Regex.Match(text, @"VyOS\s+([0-9a-zA-Z\.\-]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string ExtractFortiOSVersion(string text)
    {
        var m = Regex.Match(text, @"v([0-9a-zA-Z\.\,]+build[0-9]+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    private static string? ExtractFirstWordAfter(string text, string marker)
    {
        int idx = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            return null;
        }

        var sub = text.Substring(idx + marker.Length).Trim();
        var parts = sub.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[0] : null;
    }

    /// <summary>
    /// Quick check: does the stream contain unmistakable network OS keywords?
    /// </summary>
    public static bool ContainsNetworkKeywords(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains("Cisco IOS", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("IOS-XE", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Cisco NX-OS", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Cisco Nexus", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Cisco XR", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Catalyst", StringComparison.OrdinalIgnoreCase) ||
               (text.Contains("cisco", StringComparison.OrdinalIgnoreCase) && text.Contains("processor", StringComparison.OrdinalIgnoreCase)) ||
               text.Contains("Huawei Versatile Routing Platform", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("VRP (R) Software", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Juniper Networks", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("JUNOS", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Arista Networks", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("MikroTik", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("RouterOS", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("FortiGate", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("FortiOS", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("ArubaOS", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("ProCurve", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Hewlett-Packard", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Hewlett Packard", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sniffs a live stream chunk for network device prompts or banners.
    /// </summary>
    public static RemoteDeviceDetectionResult? SniffFromStream(string cleanText, string? serverVersion = null)
    {
        if (string.IsNullOrWhiteSpace(cleanText))
        {
            return null;
        }

        // Pass 1: unmistakable network keywords in banner / text (e.g. "Cisco IOS", "Catalyst", "Huawei VRP", "ArubaOS")
        if (ContainsNetworkKeywords(cleanText))
        {
            var full = AnalyzeResponses(null, cleanText, cleanText, null, cleanText, serverVersion);
            if (full.Family != OsFamily.Unknown && full.Family != OsFamily.Linux)
            {
                return full;
            }
        }

        // Pass 2: prompt structure (when no banner is present, e.g. connected switch prompt)
        var promptOnly = AnalyzeResponses(null, null, null, null, cleanText, serverVersion);
        if (promptOnly.Family != OsFamily.Unknown && promptOnly.Family != OsFamily.Linux)
        {
            return promptOnly;
        }

        return null;
    }

    /// <summary>
    /// Determines whether a command category should be displayed given the detected distro and device type.
    /// </summary>
    public static bool IsCategoryAllowed(string category, string detectedDistro, bool isNetworkDevice)
    {
        if (string.IsNullOrWhiteSpace(category))
        {
            return true;
        }

        if (string.IsNullOrEmpty(detectedDistro))
        {
            // If OS not determined yet, hide specific vendor network submenus
            return !category.Contains("Réseau (", StringComparison.OrdinalIgnoreCase);
        }

        if (category.Contains("Paquets", StringComparison.OrdinalIgnoreCase))
        {
            if (isNetworkDevice)
            {
                return false;
            }

            bool isDebian = detectedDistro.Contains("debian") || detectedDistro.Contains("ubuntu") || detectedDistro.Contains("mint") || detectedDistro.Contains("proxmox") || detectedDistro.Contains("kali") || detectedDistro.Contains("raspbian") || detectedDistro.Contains("pop");
            bool isRhel = detectedDistro.Contains("rhel") || detectedDistro.Contains("red hat") || detectedDistro.Contains("centos") || detectedDistro.Contains("fedora") || detectedDistro.Contains("rocky") || detectedDistro.Contains("alma") || detectedDistro.Contains("oracle") || detectedDistro.Contains("amazon");
            bool isArch = detectedDistro.Contains("arch") || detectedDistro.Contains("manjaro") || detectedDistro.Contains("endeavour") || detectedDistro.Contains("garuda");
            bool isSuse = detectedDistro.Contains("suse") || detectedDistro.Contains("opensuse") || detectedDistro.Contains("sles");
            bool isAlpine = detectedDistro.Contains("alpine");

            if (category.Contains("APT", StringComparison.OrdinalIgnoreCase) && !isDebian)
            {
                return false;
            }

            if (category.Contains("DNF", StringComparison.OrdinalIgnoreCase) && !isRhel)
            {
                return false;
            }

            if (category.Contains("Pacman", StringComparison.OrdinalIgnoreCase) && !isArch)
            {
                return false;
            }

            if (category.Contains("Zypper", StringComparison.OrdinalIgnoreCase) && !isSuse)
            {
                return false;
            }

            if (category.Contains("APK", StringComparison.OrdinalIgnoreCase) && !isAlpine)
            {
                return false;
            }

            return true;
        }

        if (category.Contains("Réseau (", StringComparison.OrdinalIgnoreCase))
        {
            bool isCisco = detectedDistro.Contains("cisco");
            bool isHuawei = detectedDistro.Contains("huawei") || detectedDistro.Contains("vrp") || detectedDistro.Contains("h3c");
            bool isJunos = detectedDistro.Contains("juniper") || detectedDistro.Contains("junos");
            bool isMikroTik = detectedDistro.Contains("mikrotik") || detectedDistro.Contains("routeros");
            bool isAruba = detectedDistro.Contains("aruba") || detectedDistro.Contains("procurve") || detectedDistro.Contains("hp") || detectedDistro.Contains("provision") || detectedDistro.Contains("hewlett packard");
            bool isFortinet = detectedDistro.Contains("fortinet") || detectedDistro.Contains("fortios") || detectedDistro.Contains("fortigate");
            bool isArista = detectedDistro.Contains("arista") || detectedDistro.Contains("eos");

            if (category.Contains("Cisco", StringComparison.OrdinalIgnoreCase) && !isCisco)
            {
                return false;
            }

            if (category.Contains("Huawei", StringComparison.OrdinalIgnoreCase) && !isHuawei)
            {
                return false;
            }

            if (category.Contains("Juniper", StringComparison.OrdinalIgnoreCase) && !isJunos)
            {
                return false;
            }

            if (category.Contains("MikroTik", StringComparison.OrdinalIgnoreCase) && !isMikroTik)
            {
                return false;
            }

            if ((category.Contains("Aruba", StringComparison.OrdinalIgnoreCase) || category.Contains("HP", StringComparison.OrdinalIgnoreCase) || category.Contains("ProCurve", StringComparison.OrdinalIgnoreCase)) && !isAruba)
            {
                return false;
            }

            if (category.Contains("Fortinet", StringComparison.OrdinalIgnoreCase) && !isFortinet)
            {
                return false;
            }

            if (category.Contains("Arista", StringComparison.OrdinalIgnoreCase) && !isArista)
            {
                return false;
            }

            return true;
        }

        if (category.Contains("Sécurité", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("Fichiers", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("Docker", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("Services", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("Monitoring", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("Système", StringComparison.OrdinalIgnoreCase) ||
            category.Contains("Réseau & Connectivité", StringComparison.OrdinalIgnoreCase))
        {
            if (isNetworkDevice)
            {
                return false;
            }
        }

        return true;
    }
}
