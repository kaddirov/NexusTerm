using System;
using NexusTerm.Application.Services;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class LinuxServerMetricsParserTests
{
    private const string SampleRawProcOutput = 
@"cpu  10000 200 3000 80000 500 100 200 0 0 0
===MEM===
MemTotal:       16384000 kB
MemFree:         4096000 kB
MemAvailable:   12288000 kB
Buffers:          500000 kB
Cached:          6000000 kB
===NET===
Inter-|   Receive                                                |  Transmit
 face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs drop fifo colls carrier compressed
    lo: 1234567   1234    0    0    0     0          0         0  1234567   1234    0    0    0     0       0          0
  eth0: 100000000 10000   0    0    0     0          0         0 50000000   5000    0    0    0     0       0          0
";

    private const string SecondSampleRawProcOutput = 
@"cpu  11000 200 3500 82000 500 100 200 0 0 0
===MEM===
MemTotal:       16384000 kB
MemFree:         4096000 kB
MemAvailable:   12288000 kB
Buffers:          500000 kB
Cached:          6000000 kB
===NET===
Inter-|   Receive                                                |  Transmit
 face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs drop fifo colls carrier compressed
    lo: 1234567   1234    0    0    0     0          0         0  1234567   1234    0    0    0     0       0          0
  eth0: 101000000 10100   0    0    0     0          0         0 50500000   5050    0    0    0     0       0          0
";

    [Fact]
    public void Parse_WithValidProcfsOutput_ParsesCpuAndRamCorrectly()
    {
        var parser = new LinuxServerMetricsParser();
        var metrics = parser.Parse(SampleRawProcOutput);

        Assert.NotNull(metrics);
        Assert.True(metrics.CpuPercent >= 0 && metrics.CpuPercent <= 100);
        Assert.Equal(15.62, metrics.RamTotalGb); // 16384000 / 1048576 = 15.625 GB -> 15.62 GB with MidpointRounding.ToEven
        Assert.Equal(3.91, metrics.RamUsedGb);   // (16384000 - 12288000) / 1048576 = ~3.906 GB -> 3.91 GB
        Assert.True(metrics.RamPercent > 0);
        Assert.Contains("GB", metrics.RamText);
    }

    [Fact]
    public void Parse_WithTwoConsecutiveSamples_CalculatesDeltaCpuAccurately()
    {
        var parser = new LinuxServerMetricsParser();
        
        // First sample establishes baseline
        var first = parser.Parse(SampleRawProcOutput);
        Assert.NotNull(first);

        // Second sample with higher CPU delta:
        // Delta total = (11000-10000) + (3500-3000) + (82000-80000) = 1000 + 500 + 2000 = 3500
        // Delta idle = (82000 - 80000) = 2000
        // CPU % = (1 - 2000/3500) * 100 = (1 - 0.5714) * 100 = ~42.9%
        var second = parser.Parse(SecondSampleRawProcOutput);
        Assert.NotNull(second);
        Assert.InRange(second.CpuPercent, 42.0, 43.5);
    }

    [Fact]
    public void Parse_WithOldKernelWithoutMemAvailable_UsesFreeBuffersCachedFallback()
    {
        var parser = new LinuxServerMetricsParser();
        const string oldKernelOutput = 
@"cpu  5000 0 1000 20000 0 0 0 0 0 0
===MEM===
MemTotal:       8388608 kB
MemFree:        2097152 kB
Buffers:         524288 kB
Cached:         2097152 kB
===NET===
Inter-|   Receive
 face |bytes
  eth0: 1000 0 0 0 0 0 0 0 2000 0 0 0 0 0 0 0
";
        var metrics = parser.Parse(oldKernelOutput);

        Assert.NotNull(metrics);
        Assert.Equal(8.00, metrics.RamTotalGb);
        // Total - (Free + Buffers + Cached) = 8388608 - (2097152 + 524288 + 2097152) = 3670016 kB = 3.50 GB
        Assert.Equal(3.50, metrics.RamUsedGb);
        Assert.Equal(43.8, metrics.RamPercent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Command not found: /proc/stat")]
    [InlineData("Cisco IOS Software, C2960 Software")]
    public void Parse_WithInvalidOrEmptyOutput_ReturnsNull(string? input)
    {
        var parser = new LinuxServerMetricsParser();
        var metrics = parser.Parse(input);

        Assert.Null(metrics);
    }

    [Fact]
    public void FormatSpeed_FormatsCorrectlyAcrossMagnitudes()
    {
        Assert.Equal("500 b/s", LinuxServerMetricsParser.FormatSpeed(500.0));
        Assert.Equal("10.0 Kb/s", LinuxServerMetricsParser.FormatSpeed(10_000.0));
        Assert.Equal("1.50 Mb/s", LinuxServerMetricsParser.FormatSpeed(1_500_000.0));
    }

    [Fact]
    public void Parse_WithOsReleaseSection_ParsesDistributionAndMetadataCorrectly()
    {
        const string rawOutput = @"cpu  10000 100 3000 80000 400 50 150 0 0 0
===MEM===
MemTotal:       8000000 kB
MemAvailable:   4000000 kB
===NET===
eth0: 1000 10 0 0 0 0 0 0 2000 20 0 0 0 0 0 0
===OS===
NAME=""Ubuntu""
VERSION=""24.04 LTS (Noble Numbat)""
ID=ubuntu
---KERNEL---
6.8.0-40-generic
---HOSTNAME---
ubuntu-srv-01
---USER---
ubuntu
";
        var parser = new LinuxServerMetricsParser();
        var metrics = parser.Parse(rawOutput);

        Assert.NotNull(metrics);
        Assert.Equal("Ubuntu", metrics.OsName);
        Assert.Equal("24.04 LTS (Noble Numbat)", metrics.OsVersion);
        Assert.Equal("6.8.0-40-generic", metrics.Kernel);
        Assert.Equal("ubuntu-srv-01", metrics.Hostname);
        Assert.Equal("ubuntu", metrics.Username);
    }
}
