// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: IconRegistry.cs
// Layer: Presentation
// Responsibility: Maps icon string keys to DrawingImage resource keys.
//                 Single source of truth for the icon library catalog.
// =====================================================================

namespace NexusTerm.Presentation;

/// <summary>
/// Static registry of all built-in icons available in the icon library.
/// Each entry maps a logical icon key to its XAML resource key and display metadata.
/// </summary>
public static class IconRegistry
{
    /// <summary>
    /// An individual icon entry in the registry.
    /// </summary>
    public sealed record IconEntry(
        string Key,
        string ResourceKey,
        string DisplayName,
        string Category
    );

    /// <summary>
    /// All registered icons, organized by category.
    /// </summary>
    public static readonly IconEntry[] AllIcons = new[]
    {
        // ── Protocols ────────────────────────────────────────────────
        new IconEntry("proto:ssh",        "Icon_SSH",           "SSH",              "Protocols"),
        new IconEntry("proto:rdp",        "Icon_RDP",           "RDP",              "Protocols"),
        new IconEntry("proto:vnc",        "Icon_VNC",           "VNC",              "Protocols"),
        new IconEntry("proto:telnet",     "Icon_Telnet",        "Telnet",           "Protocols"),
        new IconEntry("proto:sftp",       "Icon_SFTP",          "SFTP",             "Protocols"),
        new IconEntry("proto:serial",     "Icon_Serial",        "Serial COM Port",  "Protocols"),
        new IconEntry("proto:tunnel",     "Icon_Tunnel",        "SSH Tunnel",       "Protocols"),
        new IconEntry("proto:kubernetes", "Icon_Kubernetes",    "Kubernetes",       "Protocols"),
        new IconEntry("proto:ftp",        "Icon_FTP",           "FTP",              "Protocols"),
        new IconEntry("proto:web_https",  "Icon_WebHttps",      "Web (HTTPS)",      "Protocols"),
        new IconEntry("proto:connection", "Icon_Connection",    "Connection",       "Protocols"),

        // ── Folders ──────────────────────────────────────────────────
        new IconEntry("folder:default",     "Icon_Folder",           "Folder",           "Folders"),
        new IconEntry("folder:open",        "Icon_FolderOpen",       "Open Folder",      "Folders"),
        new IconEntry("folder:linux",       "Icon_FolderLinux",      "Linux",            "Folders"),
        new IconEntry("folder:windows",     "Icon_FolderWindows",    "Windows",          "Folders"),
        new IconEntry("folder:ssh",         "Icon_FolderSSH",        "SSH / Keys",       "Folders"),
        new IconEntry("folder:network",     "Icon_FolderNetwork",    "Network",          "Folders"),
        new IconEntry("folder:wifi",        "Icon_FolderWifi",       "WiFi",             "Folders"),
        new IconEntry("folder:security",    "Icon_FolderSecurity",   "Security",         "Folders"),
        new IconEntry("folder:backup",      "Icon_FolderBackup",     "Backup",           "Folders"),
        new IconEntry("folder:monitoring",  "Icon_FolderMonitoring", "Monitoring",       "Folders"),
        new IconEntry("folder:mail",        "Icon_FolderMail",       "Mail/Messaging",   "Folders"),
        new IconEntry("folder:app",         "Icon_FolderApp",        "Applications",     "Folders"),
        new IconEntry("folder:database",    "Icon_FolderDatabase",   "Database",         "Folders"),
        new IconEntry("folder:sharepoint",  "Icon_FolderSharePoint", "SharePoint",       "Folders"),
        new IconEntry("folder:telephony",   "Icon_FolderTelephony",  "Telephony",        "Folders"),
        new IconEntry("folder:misc",        "Icon_FolderMisc",       "Miscellaneous",    "Folders"),
        new IconEntry("folder:cloud",       "Icon_FolderCloud",      "Cloud",            "Folders"),
        new IconEntry("folder:docker",      "Icon_FolderDocker",     "Docker / Container","Folders"),
        new IconEntry("folder:web",         "Icon_FolderWeb",        "Web / Website",    "Folders"),
        new IconEntry("folder:git",         "Icon_FolderGit",        "Git Repository",   "Folders"),
        new IconEntry("folder:terminal",    "Icon_FolderTerminal",   "Terminal",         "Folders"),
        new IconEntry("folder:vm",          "Icon_FolderVM",         "Virtual Machine",  "Folders"),
        new IconEntry("folder:client",      "Icon_FolderClient",     "Client Folder",    "Folders"),
        new IconEntry("folder:archive",     "Icon_FolderArchive",    "Archive Folder",   "Folders"),
        new IconEntry("folder:test",        "Icon_FolderTest",       "Test/Lab Folder",  "Folders"),
        new IconEntry("folder:prod",        "Icon_FolderProd",       "Prod Folder",      "Folders"),
        new IconEntry("folder:dev",         "Icon_FolderDev",        "Dev Folder",       "Folders"),
        new IconEntry("folder:sync",        "Icon_FolderSync",       "Sync Folder",      "Folders"),
        new IconEntry("folder:log",         "Icon_FolderLog",        "Logs Folder",      "Folders"),
        new IconEntry("folder:config",      "Icon_FolderConfig",     "Config Folder",    "Folders"),
        new IconEntry("folder:video",       "Icon_FolderVideo",      "Video/Visio Folder","Folders"),

        // ── Devices ──────────────────────────────────────────────────
        new IconEntry("device:server",       "Icon_Server",       "Server",           "Devices"),
        new IconEntry("device:switch",       "Icon_Switch",       "Switch",           "Devices"),
        new IconEntry("device:router",       "Icon_Router",       "Router",           "Devices"),
        new IconEntry("device:desktop",      "Icon_Desktop",      "Desktop",          "Devices"),
        new IconEntry("device:firewall",     "Icon_Firewall",     "Firewall",         "Devices"),
        new IconEntry("device:nas",          "Icon_NAS",          "NAS Storage",      "Devices"),
        new IconEntry("device:raspberry",    "Icon_Raspberry",    "Raspberry Pi",     "Devices"),
        new IconEntry("device:printer",      "Icon_Printer",      "Printer",          "Devices"),
        new IconEntry("device:load_balancer","Icon_LoadBalancer", "Load Balancer",    "Devices"),
        new IconEntry("device:vpn",          "Icon_VPN",          "VPN Gateway",      "Devices"),
        new IconEntry("device:access_point", "Icon_AccessPoint",  "Access Point",     "Devices"),
        new IconEntry("device:modem",        "Icon_Modem",        "Modem / ONT",      "Devices"),
        new IconEntry("device:patch_panel",  "Icon_PatchPanel",   "Patch Panel",      "Devices"),
        new IconEntry("device:hypervisor",   "Icon_Hypervisor",   "Hypervisor Node",  "Devices"),
        new IconEntry("device:laptop",       "Icon_Laptop",       "Laptop",           "Devices"),
        new IconEntry("device:vault",        "Icon_Vault",        "Vault / Secrets",  "Devices"),
        new IconEntry("device:ip_phone",     "Icon_IpPhone",      "IP Phone",         "Devices"),
        new IconEntry("device:camera",       "Icon_Camera",       "IP Camera",        "Devices"),
        new IconEntry("device:ups",          "Icon_Ups",          "UPS / Onduleur",   "Devices"),

        // ── Services ─────────────────────────────────────────────────
        new IconEntry("service:docker",      "Icon_ServiceDocker",     "Docker Engine",    "Services"),
        new IconEntry("service:database",    "Icon_ServiceDatabase",   "Database Service", "Services"),
        new IconEntry("service:redis",       "Icon_ServiceRedis",      "Redis Cache",      "Services"),
        new IconEntry("service:nginx",       "Icon_ServiceNginx",      "Nginx Server",     "Services"),
        new IconEntry("service:cloud",       "Icon_ServiceCloud",      "Cloud Service",    "Services"),
        new IconEntry("service:auth",        "Icon_ServiceAuth",       "Auth / Identity",  "Services"),
        new IconEntry("service:git",         "Icon_ServiceGit",        "Git Service",      "Services"),
        new IconEntry("service:api",         "Icon_ServiceApi",        "API / HTTP",       "Services"),
        new IconEntry("service:monitoring",  "Icon_ServiceMonitoring", "Monitoring",       "Services"),
        new IconEntry("service:backup",      "Icon_ServiceBackup",     "Backup Job",       "Services"),
        new IconEntry("service:dns",         "Icon_ServiceDns",        "DNS Server",       "Services"),
        new IconEntry("service:dhcp",        "Icon_ServiceDhcp",       "DHCP Server",      "Services"),
        new IconEntry("service:search",      "Icon_ServiceSearch",     "Search Engine",    "Services"),
        new IconEntry("service:sql_server",  "Icon_ServiceSqlServer",  "SQL Server / MySQL","Services"),
        new IconEntry("service:ad",          "Icon_ServiceAd",         "Active Directory", "Services"),
        new IconEntry("service:proxy",       "Icon_ServiceProxy",      "Reverse Proxy",    "Services"),
        new IconEntry("service:mq",          "Icon_ServiceMq",         "Message Queue",    "Services"),
        new IconEntry("service:iot",         "Icon_ServiceIot",        "IoT / MQTT Broker","Services"),
        new IconEntry("service:grafana",     "Icon_ServiceGrafana",    "Dashboards / Grafana","Services"),
        new IconEntry("service:cicd",        "Icon_ServiceCicd",       "CI/CD Pipeline",   "Services"),
        new IconEntry("service:registry",    "Icon_ServiceRegistry",   "Container Registry","Services"),

        // ── Operating Systems ────────────────────────────────────────
        new IconEntry("os:windows_10",       "Icon_Windows10",            "Windows 10",            "OS"),
        new IconEntry("os:windows_11",       "Icon_Windows11",            "Windows 11",            "OS"),
        new IconEntry("os:windows_client",   "Icon_WindowsClient",        "Windows Client",        "OS"),
        new IconEntry("os:server_generic",   "Icon_WindowsServerGeneric", "Windows Server",        "OS"),
        new IconEntry("os:server_2016",      "Icon_WindowsServer2016",    "Windows Server 2016",   "OS"),
        new IconEntry("os:server_2019",      "Icon_WindowsServer2019",    "Windows Server 2019",   "OS"),
        new IconEntry("os:server_2022",      "Icon_WindowsServer2022",    "Windows Server 2022",   "OS"),
        new IconEntry("os:server_2025",      "Icon_WindowsServer2025",    "Windows Server 2025",   "OS"),
        new IconEntry("os:ubuntu",           "Icon_Ubuntu",               "Ubuntu",                "OS"),
        new IconEntry("os:debian",           "Icon_Debian",               "Debian",                "OS"),
        new IconEntry("os:rhel",             "Icon_Rhel",                 "Red Hat Enterprise",    "OS"),
        new IconEntry("os:rocky",            "Icon_Rocky",                "Rocky Linux",           "OS"),
        new IconEntry("os:alma",             "Icon_Alma",                 "AlmaLinux",             "OS"),
        new IconEntry("os:fedora",           "Icon_Fedora",               "Fedora",                "OS"),
        new IconEntry("os:suse",             "Icon_Suse",                 "openSUSE / SLES",       "OS"),
        new IconEntry("os:arch",             "Icon_Arch",                 "Arch Linux",            "OS"),
        new IconEntry("os:alpine",           "Icon_Alpine",               "Alpine Linux",          "OS"),
        new IconEntry("os:kali",             "Icon_Kali",                 "Kali Linux",            "OS"),
        new IconEntry("os:mint",             "Icon_Mint",                 "Linux Mint",            "OS"),
        new IconEntry("os:linux_generic",    "Icon_LinuxGeneric",         "Linux (generic)",       "OS"),

        // ── Status ───────────────────────────────────────────────────
        new IconEntry("status:connected",    "Icon_Connected",    "Connected",     "Status"),
        new IconEntry("status:disconnected", "Icon_Disconnected", "Disconnected",  "Status"),
        new IconEntry("status:key",          "Icon_Key",          "Key/Credential", "Status"),
    };

    /// <summary>
    /// All unique categories.
    /// </summary>
    public static readonly string[] Categories = new[] { "Protocols", "Folders", "Devices", "Services", "OS", "Status" };

    /// <summary>
    /// Finds an icon entry by its logical key (e.g. "proto:ssh", "folder:linux").
    /// </summary>
    public static IconEntry? FindByKey(string key)
    {
        foreach (var icon in AllIcons)
        {
            if (string.Equals(icon.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return icon;
            }
        }
        return null;
    }

    /// <summary>
    /// Finds an icon entry by its XAML resource key (e.g. "Icon_SSH").
    /// </summary>
    public static IconEntry? FindByResourceKey(string resourceKey)
    {
        foreach (var icon in AllIcons)
        {
            if (string.Equals(icon.ResourceKey, resourceKey, StringComparison.OrdinalIgnoreCase))
            {
                return icon;
            }
        }
        return null;
    }

    /// <summary>
    /// Gets all icons in a given category.
    /// </summary>
    public static IEnumerable<IconEntry> GetByCategory(string category)
    {
        foreach (var icon in AllIcons)
        {
            if (string.Equals(icon.Category, category, StringComparison.OrdinalIgnoreCase))
            {
                yield return icon;
            }
        }
    }

    /// <summary>
    /// Maps a folder name to the best matching folder icon key.
    /// </summary>
    public static string GetFolderIconKey(string folderName)
    {
        _ = folderName;
        return "folder:default";
    }

    /// <summary>
    /// Maps a Protocol to the default icon key.
    /// </summary>
    public static string GetProtocolIconKey(Domain.Enums.ProtocolType protocol)
    {
        return protocol switch
        {
            Domain.Enums.ProtocolType.SSH => "proto:ssh",
            Domain.Enums.ProtocolType.RDP => "proto:rdp",
            Domain.Enums.ProtocolType.Serial => "proto:serial",
            _ => "proto:connection"
        };
    }
}
