using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public class CommandHistoryHelperTests
{
    [Theory]
    [InlineData("<HUAWEI>display ntp sessions", "display ntp sessions")]
    [InlineData("[HUAWEI-GigabitEthernet0/0/1]undo shutdown", "undo shutdown")]
    [InlineData("Router#show ip interface brief", "show ip interface brief")]
    [InlineData("user@host:~$ ls -la", "ls -la")]
    [InlineData("root@server:~# systemctl restart nginx", "systemctl restart nginx")]
    [InlineData("PS D:\\> git status", "git status")]
    [InlineData("<HUAWEI>display ntp ?", null)]
    [InlineData("Password: secret", null)]
    [InlineData("[sudo] password for user:", null)]
    [InlineData("<HUAWEI>", null)]
    public void ExtractCommandFromPromptLine_HandlesCommonPrompts(string promptLine, string? expected)
    {
        Assert.Equal(expected, CommandHistoryHelper.ExtractCommandFromPromptLine(promptLine));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t  ")]
    public void RecordCommand_NullOrWhitespace_IsIgnored(string? command)
    {
        var history = new List<string> { "ls -la" };

        CommandHistoryHelper.RecordCommand(history, command!);

        Assert.Equal(["ls -la"], history);
    }

    [Fact]
    public void RecordCommand_DeduplicatesCaseInsensitivelyAndMovesToFront()
    {
        var history = new List<string> { "git status", "ls -la", "PWD" };

        CommandHistoryHelper.RecordCommand(history, "  pwd  ");

        Assert.Equal(["pwd", "git status", "ls -la"], history);
    }

    [Fact]
    public void RecordCommand_TrimsTailPastMaxItems()
    {
        var history = new List<string>();

        CommandHistoryHelper.RecordCommand(history, "cmd1", maxItems: 3);
        CommandHistoryHelper.RecordCommand(history, "cmd2", maxItems: 3);
        CommandHistoryHelper.RecordCommand(history, "cmd3", maxItems: 3);
        CommandHistoryHelper.RecordCommand(history, "cmd4", maxItems: 3);

        Assert.Equal(["cmd4", "cmd3", "cmd2"], history);
    }

    [Theory]
    [InlineData("mysql -u root password=supersecret")]
    [InlineData("curl -H \"Authorization: Bearer my-token\" https://example.com")]
    [InlineData("export GH_TOKEN=ghp_1234567890abcdefghij")]
    [InlineData("echo api_key=sk_live_987654321")]
    public void RecordCommand_WithSecret_IsSkipped(string command)
    {
        var history = new List<string>();

        CommandHistoryHelper.RecordCommand(history, command);

        Assert.Empty(history);
    }

    [Fact]
    public void Suggest_EmptyOrWhitespaceQuery_ReturnsHistoryThenLibraryDeduplicatedAndCapped()
    {
        var history = new[] { "ls -la", "df -h", "ls -la" };
        var library = new[] { "DF -H", "top", "uname -a", "whoami" };

        var suggestions = CommandHistoryHelper.Suggest("   ", history, library, maxResults: 4);

        Assert.Equal(["ls -la", "df -h", "top", "uname -a"], suggestions);
    }

    [Fact]
    public void Suggest_QueryRanksPrefixOverSubstringAndHistoryOverLibrary()
    {
        var history = new[]
        {
            "echo docker info",
            "docker ps",
            "ls -la"
        };
        var library = new[]
        {
            "sudo docker restart",
            "Docker Compose Up",
            "DOCKER PS",
            "systemctl status"
        };

        var suggestions = CommandHistoryHelper.Suggest("docker", history, library, maxResults: 8);

        Assert.Equal(
            [
                "docker ps",
                "Docker Compose Up",
                "echo docker info",
                "sudo docker restart"
            ],
            suggestions);
    }

    [Fact]
    public void Suggest_RespectsMaxResults()
    {
        var history = new[] { "git status", "git pull", "git push" };
        var library = new[] { "git log", "git diff" };

        var suggestions = CommandHistoryHelper.Suggest("git", history, library, maxResults: 2);

        Assert.Equal(["git status", "git pull"], suggestions);
    }

    [Theory]
    [InlineData(null, "generic")]
    [InlineData("", "generic")]
    [InlineData("Ubuntu 24.04 LTS", "debian")]
    [InlineData("Debian GNU/Linux 12 (bookworm)", "debian")]
    [InlineData("Rocky Linux 9.3", "rhel")]
    [InlineData("Fedora 40", "rhel")]
    [InlineData("CentOS Stream 9", "rhel")]
    [InlineData("Cisco IOS XE", "cisco")]
    [InlineData("Huawei VRP 8.0", "huawei")]
    [InlineData("MikroTik RouterOS 7", "mikrotik")]
    [InlineData("Juniper Junos 23.2", "juniper")]
    [InlineData("Windows Server 2022", "windows")]
    [InlineData("Alpine Linux 3.19", "linux")]
    [InlineData("Unknown Appliance", "generic")]
    public void ResolveOsProfile_MapsKnownDistributions(string? remoteDist, string expected)
    {
        Assert.Equal(expected, CommandHistoryHelper.ResolveOsProfile(remoteDist));
    }

    [Theory]
    [InlineData("Système & Monitoring", "debian", true)]
    [InlineData("Système & Monitoring", "rhel", true)]
    [InlineData("Système & Monitoring", "linux", true)]
    [InlineData("Système & Monitoring", "generic", true)]
    [InlineData("Système & Monitoring", "cisco", false)]
    [InlineData("Paquets (Debian / Ubuntu - APT)", "debian", true)]
    [InlineData("Paquets (Debian / Ubuntu - APT)", "rhel", false)]
    [InlineData("Paquets (Debian / Ubuntu - APT)", "cisco", false)]
    [InlineData("Paquets (RHEL / Fedora - DNF)", "rhel", true)]
    [InlineData("Paquets (RHEL / Fedora - DNF)", "debian", false)]
    [InlineData("Paquets (RHEL / Fedora - DNF)", "cisco", false)]
    [InlineData("Réseau (Cisco IOS)", "cisco", true)]
    [InlineData("Réseau (Cisco IOS)", "huawei", false)]
    [InlineData("Réseau (Cisco IOS)", "debian", false)]
    [InlineData("Réseau (Huawei VRP)", "huawei", true)]
    [InlineData("Réseau (Huawei VRP)", "cisco", false)]
    [InlineData("Réseau (MikroTik)", "mikrotik", true)]
    [InlineData("Réseau (MikroTik)", "linux", false)]
    [InlineData("Réseau (Juniper Junos)", "juniper", true)]
    [InlineData("Réseau (Juniper Junos)", "mikrotik", false)]
    [InlineData("Réseau (Arista EOS)", "cisco", false)]
    public void MatchesCategory_FiltersByOsProfile(string category, string osProfile, bool expected)
    {
        Assert.Equal(expected, CommandHistoryHelper.MatchesCategory(category, osProfile));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("user@host:~$ ", false)]
    [InlineData("Password: ", true)]
    [InlineData("Enter passphrase for key '/root/.ssh/id_ed25519': ", true)]
    [InlineData("PIN: ", true)]
    [InlineData("[sudo] password for admin: ", true)]
    public void IsLikelyPasswordPrompt_DetectsCredentialPrompts(string? prompt, bool expected)
    {
        Assert.Equal(expected, CommandHistoryHelper.IsLikelyPasswordPrompt(prompt));
    }

    [Fact]
    public void SuggestDetailed_RanksFiltersAndLabelsCorrectly()
    {
        var history = new[] { "echo show status", "show version", "df -hT" };
        var library = new[]
        {
            ("show ip interface brief", "Réseau (Cisco IOS)"),
            ("display ip interface brief", "Réseau (Huawei VRP)"),
            ("sudo show something", "Réseau (Cisco IOS)"),
            ("SHOW VERSION", "Réseau (Cisco IOS)"),
            ("sudo apt update", "Paquets (Debian / Ubuntu - APT)")
        };

        var results = CommandHistoryHelper.SuggestDetailed("show", history, library, "cisco", maxResults: 12);

        Assert.Equal(
            [
                new CommandSuggestion("show version", "Historique", true),
                new CommandSuggestion("show ip interface brief", "Réseau (Cisco IOS)", false),
                new CommandSuggestion("echo show status", "Historique", true),
                new CommandSuggestion("sudo show something", "Réseau (Cisco IOS)", false)
            ],
            results);
    }

    [Fact]
    public void SuggestDetailed_EmptyQuery_ReturnsHistoryThenMatchingLibrary()
    {
        var history = new[] { "htop", "sudo apt update" };
        var library = new[]
        {
            ("sudo dnf upgrade -y", "Paquets (RHEL / Fedora - DNF)"),
            ("df -hT", "Système & Monitoring"),
            ("sudo apt upgrade -y", "Paquets (Debian / Ubuntu - APT)"),
            ("HTOP", "Système & Monitoring")
        };

        var results = CommandHistoryHelper.SuggestDetailed("   ", history, library, "debian", maxResults: 4);

        Assert.Equal(
            [
                new CommandSuggestion("htop", "Historique", true),
                new CommandSuggestion("sudo apt update", "Historique", true),
                new CommandSuggestion("df -hT", "Système & Monitoring", false),
                new CommandSuggestion("sudo apt upgrade -y", "Paquets (Debian / Ubuntu - APT)", false)
            ],
            results);
    }

    [Fact]
    public void SaveAndLoadHistoryFromFile_RoundTripsAndStripsSecrets()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"nexusterm-history-{Guid.NewGuid():N}");
        string filePath = Path.Combine(tempDir, "command_history.json");

        try
        {
            var data = new Dictionary<string, List<string>>
            {
                ["debian"] = ["sudo apt update", "mysql password=supersecret", "df -hT", "DF -HT"],
                ["cisco"] = ["show ip route", "export GH_TOKEN=ghp_1234567890abcdefghij"]
            };

            CommandHistoryHelper.SaveHistoryToFile(filePath, data);
            string rawJson = File.ReadAllText(filePath);
            Assert.DoesNotContain("supersecret", rawJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ghp_1234567890abcdefghij", rawJson, StringComparison.OrdinalIgnoreCase);

            var loaded = CommandHistoryHelper.LoadHistoryFromFile(filePath);
            Assert.Equal(["sudo apt update", "df -hT"], loaded["debian"]);
            Assert.Equal(["show ip route"], loaded["cisco"]);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void LoadHistoryFromFile_MissingOrCorruptFile_ReturnsEmptyDictionary()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"nexusterm-history-{Guid.NewGuid():N}");
        string missingPath = Path.Combine(tempDir, "does-not-exist.json");
        string corruptPath = Path.Combine(tempDir, "corrupt.json");

        try
        {
            Assert.Empty(CommandHistoryHelper.LoadHistoryFromFile(missingPath));

            Directory.CreateDirectory(tempDir);
            File.WriteAllText(corruptPath, "{ invalid json");

            Assert.Empty(CommandHistoryHelper.LoadHistoryFromFile(corruptPath));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
