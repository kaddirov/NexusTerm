using NexusTerm.Domain.Exceptions;
using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class AppSettingsTests
{
    [Fact]
    public void Validate_WithDefaultSettings_Passes()
    {
        var settings = new AppSettings();
        settings.Validate(); // must not throw
    }

    [Fact]
    public void Validate_WithEmptyTheme_Throws()
    {
        var settings = new AppSettings { Theme = "  " };
        Assert.Throws<DomainValidationException>(() => settings.Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(301)]
    public void Validate_WithOutOfRangeConnectionTimeout_Throws(int timeout)
    {
        var settings = new AppSettings { ConnectionTimeout = timeout };
        Assert.Throws<DomainValidationException>(() => settings.Validate());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(300)]
    public void Validate_WithBoundaryConnectionTimeout_Passes(int timeout)
    {
        var settings = new AppSettings { ConnectionTimeout = timeout };
        settings.Validate();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1441)]
    public void Validate_WithOutOfRangeInactivityTimeout_Throws(int timeout)
    {
        var settings = new AppSettings { InactivityTimeout = timeout };
        Assert.Throws<DomainValidationException>(() => settings.Validate());
    }

    [Fact]
    public void Validate_WithZeroInactivityTimeout_DisabledModePasses()
    {
        var settings = new AppSettings { InactivityTimeout = 0 };
        settings.Validate();
    }

    [Theory]
    [InlineData(5)]
    [InlineData(73)]
    [InlineData(0)]
    public void Validate_WithOutOfRangeFontSize_Throws(int fontSize)
    {
        var settings = new AppSettings();
        settings.Ssh.FontSize = fontSize;
        Assert.Throws<DomainValidationException>(() => settings.Validate());
    }

    [Theory]
    [InlineData(6)]
    [InlineData(72)]
    public void Validate_WithBoundaryFontSize_Passes(int fontSize)
    {
        var settings = new AppSettings();
        settings.Ssh.FontSize = fontSize;
        settings.Validate();
    }

    [Theory]
    [InlineData(99)]
    [InlineData(2_000_001)]
    public void Validate_WithOutOfRangeScrollback_Throws(int scrollback)
    {
        var settings = new AppSettings();
        settings.Ssh.Scrollback = scrollback;
        Assert.Throws<DomainValidationException>(() => settings.Validate());
    }

    [Theory]
    [InlineData("0D1117")]       // missing '#'
    [InlineData("#12345")]       // too short
    [InlineData("#GGHHII")]      // non-hex chars
    [InlineData("red")]          // not a color
    [InlineData("")]
    public void Validate_WithInvalidBackgroundColor_Throws(string color)
    {
        var settings = new AppSettings();
        settings.Ssh.BackgroundColor = color;
        Assert.Throws<DomainValidationException>(() => settings.Validate());
    }

    [Theory]
    [InlineData("#0D1117")]
    [InlineData("#FF0D1117")]
    [InlineData("#c9d1d9")]
    public void Validate_WithValidColors_Passes(string foreground)
    {
        var settings = new AppSettings();
        settings.Ssh.ForegroundColor = foreground;
        settings.Validate();
    }
}
