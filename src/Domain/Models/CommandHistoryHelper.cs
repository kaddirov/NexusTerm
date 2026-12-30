using System.Text.Json;
using NexusTerm.Domain.Security;

namespace NexusTerm.Domain.Models;

/// <summary>
/// Represents a single ranked autocomplete suggestion with its display source metadata.
/// </summary>
public sealed record CommandSuggestion(string Command, string SourceLabel, bool IsFromHistory);

/// <summary>
/// Manages per-session MRU command history (with secret exclusion), OS-profile filtering,
/// ranked autocomplete suggestions, and JSON persistence.
/// </summary>
public static class CommandHistoryHelper
{
    private const string RedactedPlaceholder = "[REDACTED]";
    private const string HistorySourceLabel = "Historique";
    private const string DefaultLibrarySourceLabel = "Bibliothèque";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly string[] PasswordPromptMarkers =
    [
        "password",
        "passphrase",
        "pin:",
        "[sudo]"
    ];

    /// <summary>
    /// Records <paramref name="command"/> at the front of <paramref name="history"/> (MRU),
    /// removing any case-insensitive duplicate and trimming entries past <paramref name="maxItems"/>.
    /// Null/whitespace commands and commands containing redacted secrets are skipped.
    /// </summary>
    public static void RecordCommand(IList<string> history, string command, int maxItems = 100)
    {
        ArgumentNullException.ThrowIfNull(history);

        if (maxItems <= 0 || string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        string trimmed = command.Trim();
        if (ContainsSecret(trimmed))
        {
            return;
        }

        for (int i = history.Count - 1; i >= 0; i--)
        {
            if (string.Equals(history[i], trimmed, StringComparison.OrdinalIgnoreCase))
            {
                history.RemoveAt(i);
            }
        }

        history.Insert(0, trimmed);

        while (history.Count > maxItems)
        {
            history.RemoveAt(history.Count - 1);
        }
    }

    /// <summary>
    /// Returns up to <paramref name="maxResults"/> deduplicated command suggestions ranked by
    /// history prefix, library prefix, history substring, then library substring (case-insensitive).
    /// When <paramref name="query"/> is null or whitespace, returns top entries from history then library.
    /// </summary>
    public static IReadOnlyList<string> Suggest(
        string? query,
        IEnumerable<string> history,
        IEnumerable<string> libraryCommands,
        int maxResults = 8)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(libraryCommands);

        if (maxResults <= 0)
        {
            return [];
        }

        var results = new List<string>(maxResults);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(query))
        {
            AddDistinct(results, seen, history, maxResults);
            AddDistinct(results, seen, libraryCommands, maxResults);
            return results;
        }

        string needle = query.Trim();
        var historySubstrings = new List<string>();
        var librarySubstrings = new List<string>();

        CollectMatches(history, needle, results, seen, historySubstrings, maxResults);
        if (results.Count < maxResults)
        {
            CollectMatches(libraryCommands, needle, results, seen, librarySubstrings, maxResults);
        }

        AddDistinct(results, seen, historySubstrings, maxResults);
        AddDistinct(results, seen, librarySubstrings, maxResults);

        return results;
    }

    /// <summary>
    /// Extracts the executed command from an echoed terminal prompt line
    /// (e.g. "&lt;HUAWEI&gt;display ntp sessions" -&gt; "display ntp sessions",
    /// "user@host:~$ ls -la" -&gt; "ls -la", "Router#show ver" -&gt; "show ver").
    /// Returns null for password prompts, help queries ending in '?', or empty commands.
    /// </summary>
    public static string? ExtractCommandFromPromptLine(string? promptLine)
    {
        if (string.IsNullOrWhiteSpace(promptLine) || IsLikelyPasswordPrompt(promptLine))
        {
            return null;
        }

        string line = promptLine.Trim();
        int sepIndex = -1;

        int gtIndex = line.IndexOf('>');
        int hashIndex = line.IndexOf('#');
        int dollarIndex = line.IndexOf('$');
        int bracketIndex = line.StartsWith('[') ? line.IndexOf(']') : -1;

        if (bracketIndex > 0)
        {
            sepIndex = bracketIndex;
        }
        else if (gtIndex > 0 && (line.StartsWith('<') || line.StartsWith("PS ", StringComparison.OrdinalIgnoreCase) || !line.Contains(" > ")))
        {
            sepIndex = gtIndex;
        }

        if (sepIndex < 0)
        {
            if (dollarIndex >= 0 && hashIndex >= 0)
            {
                sepIndex = Math.Min(dollarIndex, hashIndex);
            }
            else if (dollarIndex >= 0)
            {
                sepIndex = dollarIndex;
            }
            else if (hashIndex >= 0)
            {
                sepIndex = hashIndex;
            }
        }

        string command = sepIndex >= 0 ? line[(sepIndex + 1)..].Trim() : string.Empty;
        if (command.Length < 2 || command.EndsWith('?'))
        {
            return null;
        }

        return command;
    }

    /// <summary>
    /// Maps a detected <c>RemoteDist</c> string to a normalized OS profile key:
    /// <c>"debian"</c>, <c>"rhel"</c>, <c>"cisco"</c>, <c>"huawei"</c>, <c>"mikrotik"</c>,
    /// <c>"juniper"</c>, <c>"windows"</c>, <c>"linux"</c>, or <c>"generic"</c>.
    /// </summary>
    public static string ResolveOsProfile(string? remoteDist)
    {
        if (string.IsNullOrWhiteSpace(remoteDist))
        {
            return "generic";
        }

        string lower = remoteDist.Trim().ToLowerInvariant();

        if (ContainsAny(lower, "cisco", "ios-xe", "ios-xr", "nx-os", "nxos", "ios"))
        {
            return "cisco";
        }

        if (ContainsAny(lower, "huawei", "vrp"))
        {
            return "huawei";
        }

        if (ContainsAny(lower, "mikrotik", "routeros"))
        {
            return "mikrotik";
        }

        if (ContainsAny(lower, "juniper", "junos"))
        {
            return "juniper";
        }

        if (ContainsAny(lower, "windows", "powershell", "microsoft"))
        {
            return "windows";
        }

        if (ContainsAny(lower, "debian", "ubuntu", "kali", "mint", "pop!_os", "popos", "raspbian", "proxmox", "apt"))
        {
            return "debian";
        }

        if (ContainsAny(lower, "rhel", "red hat", "redhat", "centos", "fedora", "rocky", "alma", "oracle linux", "amazon linux", "dnf", "yum"))
        {
            return "rhel";
        }

        if (ContainsAny(lower, "linux", "arch", "manjaro", "alpine", "opensuse", "suse", "sles", "gentoo", "nixos", "void", "wsl", "unix", "freebsd"))
        {
            return "linux";
        }

        return "generic";
    }

    /// <summary>
    /// Determines whether a command library <paramref name="category"/> is compatible with
    /// the given normalized <paramref name="osProfile"/>.
    /// </summary>
    public static bool MatchesCategory(string? category, string osProfile)
    {
        string profile = string.IsNullOrWhiteSpace(osProfile)
            ? "generic"
            : osProfile.Trim().ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(category))
        {
            return true;
        }

        string catLower = category.Trim().ToLowerInvariant();

        // Vendor-specific network categories: e.g. "Réseau (Cisco IOS)", "Réseau (Huawei VRP)".
        if (catLower.StartsWith("réseau (", StringComparison.Ordinal) ||
            catLower.StartsWith("reseau (", StringComparison.Ordinal))
        {
            return MatchesVendorNetworkCategory(catLower, profile);
        }

        // Distro-specific package manager categories: e.g. "Paquets (Debian / Ubuntu - APT)".
        if (catLower.StartsWith("paquets (", StringComparison.Ordinal))
        {
            return MatchesPackageCategory(catLower, profile);
        }

        // Network appliances and Windows should not receive generic Linux system categories.
        if (profile is "cisco" or "huawei" or "mikrotik" or "juniper")
        {
            return false;
        }

        if (profile == "windows")
        {
            return ContainsAny(catLower, "windows", "powershell");
        }

        // Generic categories (Système & Monitoring, Services & Logs, Réseau & Connectivité, etc.)
        // are allowed for Debian, RHEL, generic Linux, and generic profiles.
        return true;
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="prompt"/> looks like a credential prompt
    /// whose input must never be captured into command history.
    /// </summary>
    public static bool IsLikelyPasswordPrompt(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return false;
        }

        foreach (string marker in PasswordPromptMarkers)
        {
            if (prompt.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns up to <paramref name="maxResults"/> deduplicated, OS-filtered command suggestions
    /// ranked by: (1) history prefix, (2) matching-category library prefix,
    /// (3) history substring, (4) matching-category library substring.
    /// For an empty or whitespace query, returns top history items followed by matching library items.
    /// </summary>
    public static IReadOnlyList<CommandSuggestion> SuggestDetailed(
        string? query,
        IEnumerable<string> profileHistory,
        IEnumerable<(string Command, string Category)> libraryCommands,
        string osProfile,
        int maxResults = 12)
    {
        ArgumentNullException.ThrowIfNull(profileHistory);
        ArgumentNullException.ThrowIfNull(libraryCommands);

        if (maxResults <= 0)
        {
            return [];
        }

        var results = new List<CommandSuggestion>(maxResults);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(query))
        {
            AddDistinctHistory(results, seen, profileHistory, maxResults);
            AddDistinctLibrary(results, seen, libraryCommands, osProfile, maxResults);
            return results;
        }

        string needle = query.Trim();
        var historySubstrings = new List<CommandSuggestion>();
        var librarySubstrings = new List<CommandSuggestion>();

        CollectHistoryMatches(profileHistory, needle, results, seen, historySubstrings, maxResults);
        if (results.Count < maxResults)
        {
            CollectLibraryMatches(libraryCommands, osProfile, needle, results, seen, librarySubstrings, maxResults);
        }

        AddDistinctSuggestions(results, seen, historySubstrings, maxResults);
        AddDistinctSuggestions(results, seen, librarySubstrings, maxResults);

        return results;
    }

    /// <summary>
    /// Loads per-profile command history from a JSON file, returning an empty dictionary
    /// if the file is missing or corrupt. Entries containing secrets are skipped.
    /// </summary>
    public static Dictionary<string, List<string>> LoadHistoryFromFile(string filePath)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return result;
        }

        try
        {
            string json = File.ReadAllText(filePath);
            var raw = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, JsonOptions);
            if (raw is null)
            {
                return result;
            }

            foreach (var (profile, commands) in raw)
            {
                if (string.IsNullOrWhiteSpace(profile) || commands is null)
                {
                    continue;
                }

                string normalizedProfile = profile.Trim().ToLowerInvariant();
                result[normalizedProfile] = SanitizeCommandList(commands);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }

        return result;
    }

    /// <summary>
    /// Persists per-profile command history to a JSON file, re-filtering every entry through
    /// <see cref="SecretRedactor.Redact"/> so no secrets are ever written to disk.
    /// </summary>
    public static void SaveHistoryToFile(string filePath, IDictionary<string, List<string>> historyByProfile)
    {
        ArgumentNullException.ThrowIfNull(historyByProfile);

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        var sanitized = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (profile, commands) in historyByProfile)
        {
            if (string.IsNullOrWhiteSpace(profile) || commands is null)
            {
                continue;
            }

            List<string> cleanCommands = SanitizeCommandList(commands);
            if (cleanCommands.Count > 0)
            {
                sanitized[profile.Trim().ToLowerInvariant()] = cleanCommands;
            }
        }

        try
        {
            string? directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(sanitized, JsonOptions);
            File.WriteAllText(filePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // History persistence is best-effort and must not disrupt terminal usage.
        }
    }

    private static bool ContainsSecret(string value)
    {
        string redacted = SecretRedactor.Redact(value);
        return redacted.Contains(RedactedPlaceholder, StringComparison.Ordinal);
    }

    private static bool ContainsAny(string value, params string[] terms)
    {
        foreach (string term in terms)
        {
            if (value.Contains(term, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesVendorNetworkCategory(string categoryLower, string profile)
    {
        return profile switch
        {
            "cisco" => categoryLower.Contains("cisco", StringComparison.Ordinal),
            "huawei" => categoryLower.Contains("huawei", StringComparison.Ordinal),
            "mikrotik" => categoryLower.Contains("mikrotik", StringComparison.Ordinal),
            "juniper" => categoryLower.Contains("juniper", StringComparison.Ordinal),
            _ => false
        };
    }

    private static bool MatchesPackageCategory(string categoryLower, string profile)
    {
        return profile switch
        {
            "debian" => categoryLower.Contains("debian", StringComparison.Ordinal) ||
                        categoryLower.Contains("ubuntu", StringComparison.Ordinal) ||
                        categoryLower.Contains("apt", StringComparison.Ordinal),
            "rhel" => categoryLower.Contains("rhel", StringComparison.Ordinal) ||
                      categoryLower.Contains("fedora", StringComparison.Ordinal) ||
                      categoryLower.Contains("dnf", StringComparison.Ordinal),
            _ => false
        };
    }

    private static List<string> SanitizeCommandList(IEnumerable<string> commands)
    {
        var clean = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string command in commands)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                continue;
            }

            string trimmed = command.Trim();
            if (!ContainsSecret(trimmed) && seen.Add(trimmed))
            {
                clean.Add(trimmed);
            }
        }

        return clean;
    }

    private static void CollectMatches(
        IEnumerable<string> source,
        string needle,
        List<string> results,
        HashSet<string> seen,
        List<string> substrings,
        int maxResults)
    {
        foreach (string item in source)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            if (item.StartsWith(needle, StringComparison.OrdinalIgnoreCase))
            {
                if (results.Count < maxResults && seen.Add(item))
                {
                    results.Add(item);
                }
            }
            else if (item.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                substrings.Add(item);
            }
        }
    }

    private static void AddDistinct(
        List<string> results,
        HashSet<string> seen,
        IEnumerable<string> source,
        int maxResults)
    {
        foreach (string item in source)
        {
            if (results.Count >= maxResults)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(item) && seen.Add(item))
            {
                results.Add(item);
            }
        }
    }

    private static void CollectHistoryMatches(
        IEnumerable<string> history,
        string needle,
        List<CommandSuggestion> results,
        HashSet<string> seen,
        List<CommandSuggestion> substrings,
        int maxResults)
    {
        foreach (string item in history)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            if (item.StartsWith(needle, StringComparison.OrdinalIgnoreCase))
            {
                if (results.Count < maxResults && seen.Add(item))
                {
                    results.Add(new CommandSuggestion(item, HistorySourceLabel, true));
                }
            }
            else if (item.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                substrings.Add(new CommandSuggestion(item, HistorySourceLabel, true));
            }
        }
    }

    private static void CollectLibraryMatches(
        IEnumerable<(string Command, string Category)> libraryCommands,
        string osProfile,
        string needle,
        List<CommandSuggestion> results,
        HashSet<string> seen,
        List<CommandSuggestion> substrings,
        int maxResults)
    {
        foreach (var (command, category) in libraryCommands)
        {
            if (string.IsNullOrWhiteSpace(command) || !MatchesCategory(category, osProfile))
            {
                continue;
            }

            string sourceLabel = string.IsNullOrWhiteSpace(category)
                ? DefaultLibrarySourceLabel
                : category.Trim();

            if (command.StartsWith(needle, StringComparison.OrdinalIgnoreCase))
            {
                if (results.Count < maxResults && seen.Add(command))
                {
                    results.Add(new CommandSuggestion(command, sourceLabel, false));
                }
            }
            else if (command.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                substrings.Add(new CommandSuggestion(command, sourceLabel, false));
            }
        }
    }

    private static void AddDistinctHistory(
        List<CommandSuggestion> results,
        HashSet<string> seen,
        IEnumerable<string> history,
        int maxResults)
    {
        foreach (string item in history)
        {
            if (results.Count >= maxResults)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(item) && seen.Add(item))
            {
                results.Add(new CommandSuggestion(item, HistorySourceLabel, true));
            }
        }
    }

    private static void AddDistinctLibrary(
        List<CommandSuggestion> results,
        HashSet<string> seen,
        IEnumerable<(string Command, string Category)> libraryCommands,
        string osProfile,
        int maxResults)
    {
        foreach (var (command, category) in libraryCommands)
        {
            if (results.Count >= maxResults)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(command) || !MatchesCategory(category, osProfile))
            {
                continue;
            }

            if (seen.Add(command))
            {
                string sourceLabel = string.IsNullOrWhiteSpace(category)
                    ? DefaultLibrarySourceLabel
                    : category.Trim();
                results.Add(new CommandSuggestion(command, sourceLabel, false));
            }
        }
    }

    private static void AddDistinctSuggestions(
        List<CommandSuggestion> results,
        HashSet<string> seen,
        IEnumerable<CommandSuggestion> source,
        int maxResults)
    {
        foreach (CommandSuggestion item in source)
        {
            if (results.Count >= maxResults)
            {
                return;
            }

            if (seen.Add(item.Command))
            {
                results.Add(item);
            }
        }
    }
}
