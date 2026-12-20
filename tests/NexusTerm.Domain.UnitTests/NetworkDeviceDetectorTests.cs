using NexusTerm.Application.Services;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public class NetworkDeviceDetectorTests
{
    [Fact]
    public void Detects_StandardLinux_FromUnameAndOsRelease()
    {
        string unixProbe = "Linux\nNAME=\"Ubuntu\"\nVERSION=\"22.04.3 LTS\"\n---KERNEL---\n5.15.0-generic\n---HOSTNAME---\nsrv-prod-01\n---USER---\nubuntu";

        var result = NetworkDeviceDetector.AnalyzeResponses(unixProbe, null, null, null, null);

        Assert.Equal(OsFamily.Linux, result.Family);
        Assert.Equal("Ubuntu", result.Name);
        Assert.Equal("22.04.3 LTS", result.Version);
        Assert.Equal("srv-prod-01", result.Hostname);
        Assert.Equal("ubuntu", result.Username);
        Assert.False(result.IsNetworkEquipment);
        Assert.Equal("🐧", result.IconEmoji);
    }

    [Fact]
    public void Detects_CiscoIos_FromShowVersion()
    {
        string showVer = @"Cisco IOS Software, C2960 Software (C2960-LANBASEK9-M), Version 15.0(2)SE4, RELEASE SOFTWARE (fc1)
Technical Support: http://www.cisco.com/techsupport
Copyright (c) 1986-2013 by Cisco Systems, Inc.
Compiled Wed 26-Jun-13 02:49 by prod_rel_team

cisco WS-C2960-24TT-L (PowerPC405) processor (revision B0) with 65536K bytes of memory.";

        var result = NetworkDeviceDetector.AnalyzeResponses(null, showVer, null, null, null);

        Assert.Equal(OsFamily.CiscoIos, result.Family);
        Assert.Equal("Cisco IOS", result.Name);
        Assert.Equal("15.0(2)SE4", result.Version);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("🌐", result.IconEmoji);
    }

    [Fact]
    public void Detects_HuaweiVrp_WhenShowVersionFails_AndDisplayVersionSucceeds()
    {
        string showVerFail = "% Unrecognized command found at '^' position.";
        string displayVer = @"Huawei Versatile Routing Platform Software
VRP (R) software, Version 5.170 (V200R003C00SPC300)
Copyright (C) 2000-2016 HUAWEI TECH Co., Ltd.
HUAWEI Quidway S5700 uptime is 120 days";

        var result = NetworkDeviceDetector.AnalyzeResponses(null, showVerFail, displayVer, null, null);

        Assert.Equal(OsFamily.HuaweiVrp, result.Family);
        Assert.Equal("Huawei VRP", result.Name);
        Assert.Equal("5.170 (V200R003C00SPC300)", result.Version);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("📡", result.IconEmoji);
    }

    [Fact]
    public void Detects_HuaweiVrp_FromCliSyntaxError_WithoutBannerTrust()
    {
        // Banner could say "Welcome to Linux Server", but prompt and syntax error prove it is Huawei
        string showVerFail = "% Unrecognized command found at '^' position.";
        string prompt = "<SW-CORE-01>";

        var result = NetworkDeviceDetector.AnalyzeResponses(null, showVerFail, null, null, prompt);

        Assert.Equal(OsFamily.HuaweiVrp, result.Family);
        Assert.Equal("Huawei VRP", result.Name);
        Assert.True(result.IsNetworkEquipment);
    }

    [Fact]
    public void Detects_JuniperJunos_FromShowVersion()
    {
        string showVer = @"Hostname: srx-branch-01
Model: srx300
Junos: 21.4R1.12
JUNOS Software Release [21.4R1.12]";

        var result = NetworkDeviceDetector.AnalyzeResponses(null, showVer, null, null, null);

        Assert.Equal(OsFamily.JuniperJunos, result.Family);
        Assert.Equal("Juniper Junos", result.Name);
        Assert.Equal("21.4R1.12", result.Version);
        Assert.Equal("srx300", result.KernelOrBuild);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("🔀", result.IconEmoji);
    }

    [Fact]
    public void Detects_MikroTik_FromResourcePrint()
    {
        string mkOutput = @"             uptime: 4w2d18h
            version: 7.12.1 (stable)
         build-time: Dec/01/2023 11:22:33
   factory-software: 6.48";

        var result = NetworkDeviceDetector.AnalyzeResponses(null, null, null, mkOutput, null);

        Assert.Equal(OsFamily.MikroTik, result.Family);
        Assert.Equal("MikroTik RouterOS", result.Name);
        Assert.Equal("7.12.1", result.Version);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("📶", result.IconEmoji);
    }

    [Fact]
    public void Fallback_PromptAnalysis_Detects_Huawei_And_MikroTik()
    {
        var huaweiPrompt = NetworkDeviceDetector.AnalyzeResponses(null, null, null, null, "<Huawei-Router>");
        Assert.Equal(OsFamily.HuaweiVrp, huaweiPrompt.Family);
        Assert.Equal("Huawei-Router", huaweiPrompt.Hostname);

        var mikrotikPrompt = NetworkDeviceDetector.AnalyzeResponses(null, null, null, null, "[admin@MikroTik-GW] > ");
        Assert.Equal(OsFamily.MikroTik, mikrotikPrompt.Family);
        Assert.Equal("admin", mikrotikPrompt.Username);
        Assert.Equal("MikroTik-GW", mikrotikPrompt.Hostname);
    }

    [Fact]
    public void DelimitedString_RoundTripSerialization_PreservesAllFields()
    {
        var original = new RemoteDeviceDetectionResult
        {
            Family = OsFamily.CiscoIos,
            Name = "Cisco IOS",
            Version = "15.2(4)M",
            KernelOrBuild = "C2900",
            Hostname = "RTR-PARIS",
            Username = "cisco_admin"
        };

        string serialized = original.ToDelimitedString();
        var restored = RemoteDeviceDetectionResult.FromDelimitedString(serialized);

        Assert.Equal(original.Family, restored.Family);
        Assert.Equal(original.Name, restored.Name);
        Assert.Equal(original.Version, restored.Version);
        Assert.Equal(original.KernelOrBuild, restored.KernelOrBuild);
        Assert.Equal(original.Hostname, restored.Hostname);
        Assert.Equal(original.Username, restored.Username);
        Assert.True(restored.IsNetworkEquipment);
    }

    [Theory]
    [InlineData("Paquets (Debian / Ubuntu - APT)", "ubuntu", false, true)]
    [InlineData("Paquets (RHEL / CentOS - DNF)", "ubuntu", false, false)]
    [InlineData("Paquets (Arch Linux - Pacman)", "arch", false, true)]
    [InlineData("Paquets (Debian / Ubuntu - APT)", "cisco", true, false)]
    [InlineData("Réseau (Cisco IOS)", "cisco", true, true)]
    [InlineData("Réseau (Huawei VRP)", "cisco", true, false)]
    [InlineData("Système & Monitoring", "cisco", true, false)]
    [InlineData("Système & Monitoring", "ubuntu", false, true)]
    public void IsCategoryAllowed_CorrectlyFiltersCategories(string category, string detectedDistro, bool isNetworkDev, bool expectedAllowed)
    {
        bool allowed = NetworkDeviceDetector.IsCategoryAllowed(category, detectedDistro, isNetworkDev);
        Assert.Equal(expectedAllowed, allowed);
    }

    [Fact]
    public void SniffFromStream_DetectsCiscoFromBannerKeywords()
    {
        string banner = "Welcome to Cisco IOS Software, Catalyst 3850 Series\r\nSwitch-01#";
        var result = NetworkDeviceDetector.SniffFromStream(banner);

        Assert.NotNull(result);
        Assert.Equal(OsFamily.CiscoIos, result!.Family);
        Assert.True(result.IsNetworkEquipment);
    }

    [Fact]
    public void SniffFromStream_DetectsArubaSwitch_FromPrompt()
    {
        string prompt = "SW-HMD-FRG-NEWBLOC-2530-01#";
        var result = NetworkDeviceDetector.SniffFromStream(prompt);

        Assert.NotNull(result);
        Assert.Equal(OsFamily.ArubaOS, result!.Family);
        Assert.Equal("ArubaOS / HP ProCurve", result.Name);
        Assert.Equal("SW-HMD-FRG-NEWBLOC-2530-01", result.Hostname);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("🌴", result.IconEmoji);
    }

    [Fact]
    public void SniffFromStream_DetectsArubaSwitch_WithTrailingWhitespace()
    {
        string prompt = "SW-HMD-FRG-NEWBLOC-2530-01# \r\n";
        var result = NetworkDeviceDetector.SniffFromStream(prompt);

        Assert.NotNull(result);
        Assert.Equal(OsFamily.ArubaOS, result!.Family);
        Assert.Equal("ArubaOS / HP ProCurve", result.Name);
        Assert.True(result.IsNetworkEquipment);
    }

    [Fact]
    public void SniffFromStream_DetectsHuawei_FromAngleBracketsPrompt()
    {
        string prompt = "<HUAWEI-CORE-S5700>";
        var result = NetworkDeviceDetector.SniffFromStream(prompt);

        Assert.NotNull(result);
        Assert.Equal(OsFamily.HuaweiVrp, result!.Family);
        Assert.Equal("Huawei VRP", result.Name);
        Assert.Equal("HUAWEI-CORE-S5700", result.Hostname);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("📡", result.IconEmoji);
    }

    [Fact]
    public void SniffFromStream_DetectsCisco_FromStandardPrompt()
    {
        string prompt = "R1-CORE# ";
        var result = NetworkDeviceDetector.SniffFromStream(prompt);

        Assert.NotNull(result);
        Assert.Equal(OsFamily.CiscoIos, result!.Family);
        Assert.Equal("Cisco Device", result.Name);
        Assert.Equal("R1-CORE", result.Hostname);
        Assert.True(result.IsNetworkEquipment);
        Assert.Equal("🌐", result.IconEmoji);
    }
}
