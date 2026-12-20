// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: RdpConstants.cs
// Layer: Infrastructure
// Responsibility: Constants and default values for RDP sessions.
// =====================================================================

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Contains constants for RDP session configuration options and default values.
/// </summary>
public static class RdpConstants
{
    /// <summary>Option key for dynamic resolution.</summary>
    public const string OptionDynamicResolution = "RdpDynamicResolution";
    /// <summary>Option key for drive redirection.</summary>
    public const string OptionRedirectDrives = "RdpRedirectDrives";
    /// <summary>Option key for printer redirection.</summary>
    public const string OptionRedirectPrinters = "RdpRedirectPrinters";
    /// <summary>Option key for clipboard redirection.</summary>
    public const string OptionRedirectClipboard = "RdpRedirectClipboard";
    /// <summary>Option key for NLA enablement.</summary>
    public const string OptionEnableNla = "RdpEnableNla";
    /// <summary>Option key for administrator/console mode.</summary>
    public const string OptionAdminMode = "RdpAdminMode";
    /// <summary>Option key for ignoring certificate errors.</summary>
    public const string OptionIgnoreCertErrors = "RdpIgnoreCertErrors";

    /// <summary>Default value for dynamic resolution.</summary>
    public const bool DefaultDynamicResolution = true;
    /// <summary>Default value for drive redirection.</summary>
    public const bool DefaultRedirectDrives = false;
    /// <summary>Default value for printer redirection.</summary>
    public const bool DefaultRedirectPrinters = false;
    /// <summary>Default value for clipboard redirection.</summary>
    public const bool DefaultRedirectClipboard = true;
    /// <summary>Default value for NLA enablement.</summary>
    public const bool DefaultEnableNla = true;
    /// <summary>Default value for administrator mode.</summary>
    public const bool DefaultAdminMode = false;
    /// <summary>Default value for ignoring certificate errors.</summary>
    public const bool DefaultIgnoreCertErrors = true;

    /// <summary>RDP Native Authentication Levels.</summary>
    public static class AuthenticationLevel
    {
        /// <summary>No authentication of the server.</summary>
        public const int NoAuthentication = 0;
        /// <summary>Require authentication of the server.</summary>
        public const int RequireAuthentication = 2;
    }
}
