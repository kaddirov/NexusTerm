// ======================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: NewSessionViewModel.cs
// Layer: Presentation
// Responsibility: ViewModel for the New/Edit Session dialog.
// =====================================================================

using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using NexusTerm.Application.DTOs;
using NexusTerm.Application.UseCases;
using NexusTerm.Application.Interfaces;
using NexusTerm.Domain.Enums;
using NexusTerm.Presentation.Core;
using NexusTerm.Presentation.Services;
using System.Collections.Generic;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// ViewModel for creating or editing a session with host, port, protocol selection,
/// and optional credential binding.
/// </summary>
public sealed class NewSessionViewModel : ViewModelBase
{
    private readonly GetCredentialForProtocolUseCase _getCredentialUseCase;
    private readonly ISettingsRepository _settingsRepository;

    private string _sessionName = string.Empty;
    private string _host = string.Empty;
    private int _port = 22;
    private ProtocolType _selectedProtocol = ProtocolType.SSH;
    private CredentialSummaryDto? _selectedCredential;
    private string _errorMessage = string.Empty;
    private bool _isBusy;
    private string _iconKey = string.Empty;
    private string _selectedTabColor = string.Empty;
    private string _selectedEnvironmentBadge = string.Empty;

    public string TabColorHex
    {
        get => _selectedTabColor;
        set
        {
            if (SetProperty(ref _selectedTabColor, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(HasCustomTabColor));
            }
        }
    }

    public bool HasCustomTabColor => !string.IsNullOrWhiteSpace(_selectedTabColor);

    public string EnvironmentBadgeText
    {
        get => _selectedEnvironmentBadge;
        set => SetProperty(ref _selectedEnvironmentBadge, value ?? string.Empty);
    }

    public ICommand PickTabColorCommand { get; }
    public ICommand ClearTabColorCommand { get; }

    // Edit mode fields
    private bool _isEditMode;
    private Guid? _editingSessionId;
    private Guid? _pendingCredentialId;

    public string FolderPath { get; set; } = string.Empty;

    public string IconKey
    {
        get => _iconKey;
        set
        {
            if (SetProperty(ref _iconKey, value))
            {
                OnPropertyChanged(nameof(IconImage));
            }
        }
    }

    public ImageSource? IconImage
    {
        get
        {
            var key = !string.IsNullOrEmpty(IconKey) ? IconKey : IconRegistry.GetProtocolIconKey(SelectedProtocol);
            return SessionTreeNodeViewModel.ResolveIconImage(key);
        }
    }

    private readonly IEventAggregator _eventAggregator;
    private readonly IDialogService _dialogService;
    private readonly Func<AddCredentialViewModel> _addCredentialFactory;
    private readonly ISerialPortDiscoveryService _serialDiscoveryService;
    private readonly ILocalizationService _localizationService;

    // ── Serial-specific options ──
    private ObservableCollection<SerialPortInfoDto> _availableSerialPorts = new();
    private SerialPortInfoDto? _selectedSerialPort;
    private int _serialBaudRate = 9600;
    private int _serialDataBits = 8;
    private System.IO.Ports.Parity _serialParity = System.IO.Ports.Parity.None;
    private System.IO.Ports.StopBits _serialStopBits = System.IO.Ports.StopBits.One;
    private System.IO.Ports.Handshake _serialFlowControl = System.IO.Ports.Handshake.None;

    public NewSessionViewModel(
        GetCredentialForProtocolUseCase getCredentialUseCase,
        ISettingsRepository settingsRepository,
        IEventAggregator eventAggregator,
        IDialogService dialogService,
        Func<AddCredentialViewModel> addCredentialFactory,
        ISerialPortDiscoveryService serialDiscoveryService,
        ILocalizationService localizationService)
    {
        _getCredentialUseCase = getCredentialUseCase ?? throw new ArgumentNullException(nameof(getCredentialUseCase));
        _settingsRepository = settingsRepository ?? throw new ArgumentNullException(nameof(settingsRepository));
        _eventAggregator = eventAggregator ?? throw new ArgumentNullException(nameof(eventAggregator));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _addCredentialFactory = addCredentialFactory ?? throw new ArgumentNullException(nameof(addCredentialFactory));
        _serialDiscoveryService = serialDiscoveryService ?? throw new ArgumentNullException(nameof(serialDiscoveryService));
        _localizationService = localizationService ?? throw new ArgumentNullException(nameof(localizationService));

        ConnectCommand = new AsyncRelayCommand(DoConnectAsync, CanConnect);
        SaveOnlyCommand = new AsyncRelayCommand(DoSaveOnlyAsync, CanConnect);
        CancelCommand = new RelayCommand(() => _eventAggregator.Publish(new CloseNewSessionMessage(false)));
        ChooseIconCommand = new AsyncRelayCommand(ChooseIconAsync);
        PickTabColorCommand = new RelayCommand(PickTabColor);
        ClearTabColorCommand = new RelayCommand(() => TabColorHex = string.Empty);
        AddCredentialCommand = new RelayCommand(ExecuteOpenAddCredential);
        RefreshSerialPortsCommand = new RelayCommand(RefreshSerialPorts);

        Protocols = new ObservableCollection<ProtocolOption>
        {
            new("SSH",    ProtocolType.SSH,    22),
            new("RDP",    ProtocolType.RDP,    3389),
            new("Serial", ProtocolType.Serial, 9600)
        };

        // Load defaults from settings
        var settings = _settingsRepository.LoadSettings();
        if (settings.Rdp != null)
        {
            _useLegacyMode = settings.Rdp.UseLegacyMode;
            _redirectDrives = settings.Rdp.RedirectDrives;
            _redirectPrinters = settings.Rdp.RedirectPrinters;
            _redirectClipboard = settings.Rdp.RedirectClipboard;
            _smartSizing = settings.Rdp.SmartSizing;
            _adminMode = settings.Rdp.AdminMode;
            _rdpEnableNla = settings.Rdp.EnableNla;
            _rdpDynamicResolution = settings.Rdp.DynamicResolution;
            _rdpIgnoreCertErrors = settings.Rdp.IgnoreCertErrors;
        }

        if (settings.Ssh != null)
        {
            _sshLegacyAlgorithms = settings.Ssh.DefaultUseLegacyAlgorithms;
            _sshStrictHostKeyChecking = settings.Ssh.DefaultStrictHostKeyChecking;
            if (_selectedProtocol == ProtocolType.SSH)
            {
                _useLegacyMode = _sshLegacyAlgorithms;
            }
        }

        _localizationService.LanguageChanged += _ =>
        {
            OnPropertyChanged(nameof(DialogTitle));
            OnPropertyChanged(nameof(DialogTitleText));
            OnPropertyChanged(nameof(SubmitButtonText));
            OnPropertyChanged(nameof(SubmitButtonTextText));
        };
    }

    // ─────────────────────────────────────────────────────────────────
    // Edit Mode
    // ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Whether the dialog is in edit mode (true) or create mode (false).
    /// </summary>
    public bool IsEditMode
    {
        get => _isEditMode;
        private set
        {
            SetProperty(ref _isEditMode, value);
            OnPropertyChanged(nameof(DialogTitle));
            OnPropertyChanged(nameof(DialogSubtitle));
            OnPropertyChanged(nameof(SubmitButtonText));
        }
    }

    /// <summary>
    /// The ID of the session being edited, if in edit mode.
    /// </summary>

    public Guid? EditingSessionId
    {
        get => _editingSessionId;
        private set => SetProperty(ref _editingSessionId, value);
    }

    public string DialogTitle => IsEditMode
        ? $"✏️ {_localizationService.GetString("Dialog_EditSessionTitle", "Edit Session")}"
        : $"🖥️ {_localizationService.GetString("Dialog_NewSessionTitle", "New Session")}";
    public string DialogTitleText => IsEditMode
        ? _localizationService.GetString("Dialog_EditSessionTitle", "Edit Session")
        : _localizationService.GetString("Dialog_NewSessionTitle", "New Session");
    public string DialogSubtitle => IsEditMode
        ? _localizationService.GetString("Dialog_EditSubtitle", "Modify session settings")
        : _localizationService.GetString("Dialog_SessionSubtitle", "Connect to a remote host");
    public string SubmitButtonText => IsEditMode
        ? $"💾 {_localizationService.GetString("Dialog_SaveOnly", "Save")}"
        : $"🔗 {_localizationService.GetString("Dialog_SaveAndConnect", "Save & Connect")}";
    public string SubmitButtonTextText => IsEditMode
        ? _localizationService.GetString("Dialog_SaveOnly", "Save")
        : _localizationService.GetString("Dialog_SaveAndConnect", "Save & Connect");

    /// <summary>
    /// Pre-populates the dialog with an existing session's data for editing.
    /// </summary>

    public void LoadForEdit(Guid sessionId, string name, string host, int port,
                            ProtocolType protocol, Guid? credentialId, bool useLegacyMode, IReadOnlyDictionary<string, string>? options, string iconKey)
    {
        IsEditMode = true;
        EditingSessionId = sessionId;
        SessionName = name;
        Host = host;
        Port = port;
        UseLegacyMode = useLegacyMode;
        _pendingCredentialId = credentialId;
        IconKey = iconKey;

        _selectedProtocol = protocol;
        OnPropertyChanged(nameof(SelectedProtocolOption));
        OnPropertyChanged(nameof(SelectedProtocol));
        OnPropertyChanged(nameof(IsRdpProtocol));

        _ = LoadMatchingCredentialsAsync();

        if (options != null)
        {
            if (options.TryGetValue("RdpRedirectDrives", out var drives))
            {
                RedirectDrives = bool.Parse(drives);
            }

            if (options.TryGetValue("RdpRedirectPrinters", out var printers))
            {
                RedirectPrinters = bool.Parse(printers);
            }

            if (options.TryGetValue("RdpRedirectClipboard", out var clip))
            {
                RedirectClipboard = bool.Parse(clip);
            }

            if (options.TryGetValue("RdpSmartSizing", out var smart))
            {
                SmartSizing = bool.Parse(smart);
            }

            if (options.TryGetValue("RdpAdminMode", out var admin))
            {
                AdminMode = bool.Parse(admin);
            }

            if (options.TryGetValue("RdpEnableNla", out var nla))
            {
                RdpEnableNla = bool.Parse(nla);
            }

            if (options.TryGetValue("RdpDynamicResolution", out var dynamicRes))
            {
                RdpDynamicResolution = bool.Parse(dynamicRes);
            }

            if (options.TryGetValue("RdpIgnoreCertErrors", out var ignoreCerts))
            {
                RdpIgnoreCertErrors = bool.Parse(ignoreCerts);
            }
            // SSH options
            if (options.TryGetValue("SshLegacyAlgorithms", out var legacyAlgo))
            {
                SshLegacyAlgorithms = bool.Parse(legacyAlgo);
            }

            if (options.TryGetValue("SshStrictHostKeyChecking", out var strictKey))
            {
                SshStrictHostKeyChecking = bool.Parse(strictKey);
            }
            // Serial options
            if (options.TryGetValue("DataBits", out var db) && int.TryParse(db, out var dbVal))
            {
                SerialDataBits = dbVal;
            }

            if (options.TryGetValue("Parity", out var par) && Enum.TryParse<System.IO.Ports.Parity>(par, true, out var parVal))
            {
                SerialParity = parVal;
            }

            if (options.TryGetValue("StopBits", out var sb) && Enum.TryParse<System.IO.Ports.StopBits>(sb, true, out var sbVal))
            {
                SerialStopBits = sbVal;
            }

            if (options.TryGetValue("FlowControl", out var fc) && Enum.TryParse<System.IO.Ports.Handshake>(fc, true, out var fcVal))
            {
                SerialFlowControl = fcVal;
            }
            // Tab badge / color
            EnvironmentBadgeText = options.TryGetValue("env_badge", out var eb) ? eb : string.Empty;
            TabColorHex = options.TryGetValue("tab_color", out var tc) ? tc : string.Empty;
        }
        // Mirror useLegacyMode for SSH
        if (protocol == ProtocolType.SSH)
        {
            SshLegacyAlgorithms = useLegacyMode;
        }

        if (protocol == ProtocolType.Serial)
        {
            SerialBaudRate = port > 0 ? port : 9600;
            RefreshSerialPorts();
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Properties
    // ─────────────────────────────────────────────────────────────────

    private bool _useLegacyMode;
    private bool _redirectDrives;
    private bool _redirectPrinters;
    private bool _redirectClipboard = true; // Default true
    private bool _smartSizing = true;       // Default true
    private bool _adminMode;
    private bool _rdpEnableNla = true; // Default true
    private bool _rdpDynamicResolution = true; // Default true
    private bool _rdpIgnoreCertErrors = true; // Default true

    // ── SSH-specific options ──
    private bool _sshLegacyAlgorithms;
    private bool _sshStrictHostKeyChecking = true;

    public bool UseLegacyMode
    {
        get => _useLegacyMode;
        set => SetProperty(ref _useLegacyMode, value);
    }

    /// <summary>
    /// Allow legacy SSH algorithms (diffie-hellman-group-exchange-sha1, aes128-cbc, 3des-cbc).
    /// Required for old Cisco IOS, Huawei, and other legacy network equipment.
    /// </summary>
    public bool SshLegacyAlgorithms
    {
        get => _sshLegacyAlgorithms;
        set
        {
            SetProperty(ref _sshLegacyAlgorithms, value);
            // Mirror to UseLegacyMode so the domain/factory layer picks it up
            UseLegacyMode = value;
        }
    }

    /// <summary>
    /// When true (default), reject connections if the host key changed since last connection.
    /// Disable only for lab/dev environments.
    /// </summary>
    public bool SshStrictHostKeyChecking
    {
        get => _sshStrictHostKeyChecking;
        set => SetProperty(ref _sshStrictHostKeyChecking, value);
    }

    public bool RedirectDrives
    {
        get => _redirectDrives;
        set => SetProperty(ref _redirectDrives, value);
    }

    public bool RedirectPrinters
    {
        get => _redirectPrinters;
        set => SetProperty(ref _redirectPrinters, value);
    }

    public bool RedirectClipboard
    {
        get => _redirectClipboard;
        set => SetProperty(ref _redirectClipboard, value);
    }

    public bool SmartSizing
    {
        get => _smartSizing;
        set => SetProperty(ref _smartSizing, value);
    }

    public bool AdminMode
    {
        get => _adminMode;
        set => SetProperty(ref _adminMode, value);
    }

    public bool RdpEnableNla
    {
        get => _rdpEnableNla;
        set => SetProperty(ref _rdpEnableNla, value);
    }

    public bool RdpDynamicResolution
    {
        get => _rdpDynamicResolution;
        set => SetProperty(ref _rdpDynamicResolution, value);
    }

    public bool RdpIgnoreCertErrors
    {
        get => _rdpIgnoreCertErrors;
        set => SetProperty(ref _rdpIgnoreCertErrors, value);
    }

    /// <summary>
    /// Helper to show/hide RDP options.
    /// </summary>
    public bool IsRdpProtocol => SelectedProtocol == ProtocolType.RDP;

    /// <summary>
    /// Helper to show/hide SSH options.
    /// </summary>
    public bool IsSshProtocol => SelectedProtocol == ProtocolType.SSH;

    /// <summary>
    /// Helper to show/hide Serial options.
    /// </summary>
    public bool IsSerialProtocol => SelectedProtocol == ProtocolType.Serial;

    // ── Serial Properties ──
    public ObservableCollection<SerialPortInfoDto> AvailableSerialPorts
    {
        get => _availableSerialPorts;
        private set => SetProperty(ref _availableSerialPorts, value);
    }

    public SerialPortInfoDto? SelectedSerialPort
    {
        get => _selectedSerialPort;
        set
        {
            if (SetProperty(ref _selectedSerialPort, value) && value != null)
            {
                Host = value.PortName;
                Validate();
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int SerialBaudRate
    {
        get => _serialBaudRate;
        set
        {
            if (SetProperty(ref _serialBaudRate, value))
            {
                Port = value;
                Validate();
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int SerialDataBits
    {
        get => _serialDataBits;
        set => SetProperty(ref _serialDataBits, value);
    }

    public System.IO.Ports.Parity SerialParity
    {
        get => _serialParity;
        set => SetProperty(ref _serialParity, value);
    }

    public System.IO.Ports.StopBits SerialStopBits
    {
        get => _serialStopBits;
        set => SetProperty(ref _serialStopBits, value);
    }

    public System.IO.Ports.Handshake SerialFlowControl
    {
        get => _serialFlowControl;
        set => SetProperty(ref _serialFlowControl, value);
    }

    public IReadOnlyList<int> CommonBaudRates { get; } = new[]
    {
        300, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600
    };

    public IReadOnlyList<int> CommonDataBits { get; } = new[] { 5, 6, 7, 8 };

    public IReadOnlyList<System.IO.Ports.Parity> ParityOptions { get; } = new[]
    {
        System.IO.Ports.Parity.None,
        System.IO.Ports.Parity.Even,
        System.IO.Ports.Parity.Odd,
        System.IO.Ports.Parity.Mark,
        System.IO.Ports.Parity.Space
    };

    public IReadOnlyList<System.IO.Ports.StopBits> StopBitsOptions { get; } = new[]
    {
        System.IO.Ports.StopBits.One,
        System.IO.Ports.StopBits.OnePointFive,
        System.IO.Ports.StopBits.Two
    };

    public IReadOnlyList<System.IO.Ports.Handshake> FlowControlOptions { get; } = new[]
    {
        System.IO.Ports.Handshake.None,
        System.IO.Ports.Handshake.RequestToSend,
        System.IO.Ports.Handshake.XOnXOff,
        System.IO.Ports.Handshake.RequestToSendXOnXOff
    };

    public ICommand RefreshSerialPortsCommand { get; }

    public void RefreshSerialPorts()
    {
        try
        {
            var ports = _serialDiscoveryService.GetAvailablePorts();
            AvailableSerialPorts.Clear();
            foreach (var p in ports)
            {
                AvailableSerialPorts.Add(p);
            }

            if (!string.IsNullOrWhiteSpace(Host))
            {
                SelectedSerialPort = AvailableSerialPorts.FirstOrDefault(p => p.PortName.Equals(Host, StringComparison.OrdinalIgnoreCase));
            }
            if (SelectedSerialPort == null && AvailableSerialPorts.Count > 0)
            {
                SelectedSerialPort = AvailableSerialPorts[0];
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Erreur détection ports COM: {ex.Message}";
        }
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Host))
        {
            ErrorMessage = string.Empty;
            return;
        }

        if (SelectedProtocol != ProtocolType.Serial && SelectedCredential == null)
        {
            ErrorMessage = _localizationService.GetString("Msg_SelectCredentialRequired", "Vous devez choisir un identifiant. La valeur ne peut pas être vide.");
        }
        else
        {
            ErrorMessage = string.Empty;
        }
    }

    public string SessionName
    {
        get => _sessionName;
        set { SetProperty(ref _sessionName, value); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public string Host
    {
        get => _host;
        set { SetProperty(ref _host, value); Validate(); RelayCommand.RaiseCanExecuteChanged(); }
    }

    public int Port
    {
        get => _port;
        set { SetProperty(ref _port, value); Validate(); RelayCommand.RaiseCanExecuteChanged(); }
    }

    // ─────────────────────────────────────────────────────────────────
    // Commands & Events
    // ─────────────────────────────────────────────────────────────────

    public ICommand ConnectCommand { get; }
    public ICommand SaveOnlyCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ChooseIconCommand { get; }
    public ICommand AddCredentialCommand { get; }

    public ObservableCollection<ProtocolOption> Protocols { get; }
    public ObservableCollection<CredentialSummaryDto> MatchingCredentials { get; } = new();

    public static readonly CredentialSummaryDto NewCredentialSentinel = new()
    {
        Id = Guid.Empty,
        Name = LocalizationManager.GetString("Dialog_CreateNewCredentialSentinel", "➕ [Créer un nouvel identifiant...]"),
        Username = string.Empty,
        SupportedProtocols = ProtocolType.None,
        IconKey = "internal:connection",
        CreatedAt = DateTime.MinValue,
        LastUsedAt = null
    };

    public event Func<NewSessionConnectRequest, Task>? ConnectRequested;
    public event Func<NewSessionConnectRequest, Task>? SaveOnlyRequested;
    public event Func<SessionEditRequest, Task>? EditSaved;

    // ─────────────────────────────────────────────────────────────────
    // Properties
    // ─────────────────────────────────────────────────────────────────

    public ProtocolOption SelectedProtocolOption
    {
        get => Protocols.FirstOrDefault(p => p.Protocol == SelectedProtocol) ?? Protocols[0];
        set
        {
            if (value != null && value.Protocol != SelectedProtocol)
            {
                SelectedProtocol = value.Protocol;
                Port = value.DefaultPort;
                OnPropertyChanged();
                _ = LoadMatchingCredentialsAsync();
            }
        }
    }

    public ProtocolType SelectedProtocol
    {
        get => _selectedProtocol;
        set
        {
            if (SetProperty(ref _selectedProtocol, value))
            {
                // Auto-update port to default for the selected protocol
                var option = Protocols.FirstOrDefault(p => p.Protocol == value);
                if (option != null)
                {
                    Port = option.DefaultPort;
                }

                OnPropertyChanged(nameof(SelectedProtocolOption));
                OnPropertyChanged(nameof(IsRdpProtocol));
                OnPropertyChanged(nameof(IsSshProtocol));
                OnPropertyChanged(nameof(IsSerialProtocol));
                OnPropertyChanged(nameof(IconImage));

                if (value == ProtocolType.Serial)
                {
                    if (SerialBaudRate <= 0)
                    {
                        SerialBaudRate = 9600;
                    }

                    Port = SerialBaudRate;
                    OnPropertyChanged(nameof(SerialBaudRate));
                    RefreshSerialPorts();
                }
                else
                {
                    _ = LoadMatchingCredentialsAsync();
                }
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public CredentialSummaryDto? SelectedCredential
    {
        get => _selectedCredential;
        set
        {
            if (value != null && value.Id == Guid.Empty)
            {
                // User chose the "Create new credential" sentinel item in the dropdown
                ExecuteOpenAddCredential();
                return;
            }

            SetProperty(ref _selectedCredential, value);
            Validate();
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    // ─────────────────────────────────────────────────────────────────
    // Private Methods
    // ─────────────────────────────────────────────────────────────────

    private bool CanConnect(object? _)
    {
        if (string.IsNullOrWhiteSpace(Host) || Port <= 0 || IsBusy)
        {
            return false;
        }

        if (SelectedProtocol == ProtocolType.Serial)
        {
            return true;
        }

        return SelectedCredential != null && SelectedCredential.Id != Guid.Empty;
    }

    private void ExecuteOpenAddCredential()
    {
        var addVm = _addCredentialFactory();
        if (SelectedProtocol == ProtocolType.SSH)
        {
            addVm.SupportsSsh = true;
            addVm.SupportsRdp = false;
        }
        else if (SelectedProtocol == ProtocolType.RDP)
        {
            addVm.SupportsSsh = false;
            addVm.SupportsRdp = true;
        }

        addVm.CredentialSaved += async () =>
        {
            if (addVm.SavedCredentialId.HasValue)
            {
                _pendingCredentialId = addVm.SavedCredentialId.Value;
                await LoadMatchingCredentialsAsync();
            }
        };

        _eventAggregator.Publish(new ShowAddCredentialMessage(addVm));
    }

    private int _loadCredentialsCounter = 0;

    public async Task LoadMatchingCredentialsAsync()
    {
        var currentCounter = ++_loadCredentialsCounter;
        try
        {
            IsBusy = true;

            var credentials = await _getCredentialUseCase.ExecuteAsync(_selectedProtocol);

            if (currentCounter != _loadCredentialsCounter)
            {
                return;
            }

            MatchingCredentials.Clear();

            // Sentinel option at the very top of the list
            MatchingCredentials.Add(NewCredentialSentinel);

            foreach (var cred in credentials)
            {
                MatchingCredentials.Add(cred);
            }

            // If we have a pending credential ID, select it
            if (_pendingCredentialId.HasValue)
            {
                SelectedCredential = MatchingCredentials.FirstOrDefault(c => c.Id == _pendingCredentialId.Value);
                _pendingCredentialId = null;
            }
            else if (SelectedCredential == null || SelectedCredential.Id == Guid.Empty)
            {
                SelectedCredential = MatchingCredentials.FirstOrDefault(c => c.Id != Guid.Empty);
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load credentials: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ... (GetRdpOptions and DoConnect methods follow)

    private Dictionary<string, string> GetSessionOptions()
    {
        var opts = new Dictionary<string, string>
        {
            // RDP options
            ["RdpRedirectDrives"] = RedirectDrives.ToString(),
            ["RdpRedirectPrinters"] = RedirectPrinters.ToString(),
            ["RdpRedirectClipboard"] = RedirectClipboard.ToString(),
            ["RdpSmartSizing"] = SmartSizing.ToString(),
            ["RdpAdminMode"] = AdminMode.ToString(),
            ["RdpEnableNla"] = RdpEnableNla.ToString(),
            ["RdpDynamicResolution"] = RdpDynamicResolution.ToString(),
            ["RdpIgnoreCertErrors"] = RdpIgnoreCertErrors.ToString(),
            // SSH options
            ["SshLegacyAlgorithms"] = SshLegacyAlgorithms.ToString(),
            ["SshStrictHostKeyChecking"] = SshStrictHostKeyChecking.ToString(),
            // Serial options
            ["DataBits"] = SerialDataBits.ToString(),
            ["Parity"] = SerialParity.ToString(),
            ["StopBits"] = SerialStopBits.ToString(),
            ["FlowControl"] = SerialFlowControl.ToString()
        };

        if (!string.IsNullOrWhiteSpace(_selectedEnvironmentBadge))
        {
            opts["env_badge"] = _selectedEnvironmentBadge;
        }

        if (!string.IsNullOrWhiteSpace(_selectedTabColor))
        {
            opts["tab_color"] = _selectedTabColor;
        }

        return opts;
    }

    private void PickTabColor()
    {
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true
        };

        if (!string.IsNullOrWhiteSpace(_selectedTabColor))
        {
            try
            {
                var mediaColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_selectedTabColor);
                dialog.Color = System.Drawing.Color.FromArgb(mediaColor.A, mediaColor.R, mediaColor.G, mediaColor.B);
            }
            catch
            {
                // Ignore invalid existing color string
            }
        }

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            TabColorHex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        }
    }

    private async Task ChooseIconAsync(object? _)
    {
        var selectedKey = await _dialogService.ShowIconPickerDialogAsync();
        if (!string.IsNullOrEmpty(selectedKey))
        {
            IconKey = selectedKey;
        }
    }

    private async Task DoConnectAsync(object? _)
    {
        ErrorMessage = string.Empty;

        var name = string.IsNullOrWhiteSpace(SessionName)
            ? $"{Host}:{Port}"
            : SessionName.Trim();

        if (IsEditMode && EditingSessionId.HasValue)
        {
            // Edit mode — save changes
            var request = new SessionEditRequest
            {
                SessionId = EditingSessionId.Value,
                SessionName = name,
                Host = Host.Trim(),
                Port = Port,
                Protocol = SelectedProtocol,
                CredentialId = SelectedCredential?.Id,
                UseLegacyMode = UseLegacyMode,
                Options = GetSessionOptions(),
                IconKey = IconKey
            };

            if (EditSaved != null)
            {
                await EditSaved.Invoke(request);
            }
            _eventAggregator.Publish(new CloseNewSessionMessage(true));
        }
        else
        {
            // Create mode — connect
            var request = new NewSessionConnectRequest
            {
                SessionName = name,
                Host = Host.Trim(),
                Port = Port,
                Protocol = SelectedProtocol,
                CredentialId = SelectedCredential?.Id,
                CredentialName = SelectedCredential?.Name,
                Username = SelectedCredential?.Username ?? string.Empty,
                UseLegacyMode = UseLegacyMode,
                Options = GetSessionOptions(),
                IconKey = IconKey,
                FolderPath = FolderPath
            };

            if (ConnectRequested != null)
            {
                await ConnectRequested.Invoke(request);
            }
        }
    }

    private async Task DoSaveOnlyAsync(object? _)
    {
        ErrorMessage = string.Empty;

        var name = string.IsNullOrWhiteSpace(SessionName)
            ? $"{Host}:{Port}"
            : SessionName.Trim();

        var request = new NewSessionConnectRequest
        {
            SessionName = name,
            Host = Host.Trim(),
            Port = Port,
            Protocol = SelectedProtocol,
            CredentialId = SelectedCredential?.Id,
            CredentialName = SelectedCredential?.Name,
            Username = SelectedCredential?.Username ?? string.Empty,
            UseLegacyMode = UseLegacyMode,
            Options = GetSessionOptions(),
            IconKey = IconKey,
            FolderPath = FolderPath
        };

        if (SaveOnlyRequested != null)
        {
            await SaveOnlyRequested.Invoke(request);
        }
        _eventAggregator.Publish(new CloseNewSessionMessage(true));
    }
}

/// <summary>
/// Represents a protocol option for the combo box.
/// </summary>
public sealed class ProtocolOption
{
    public string DisplayName { get; }
    public ProtocolType Protocol { get; }
    public int DefaultPort { get; }

    public ProtocolOption(string displayName, ProtocolType protocol, int defaultPort)
    {
        DisplayName = displayName;
        Protocol = protocol;
        DefaultPort = defaultPort;
    }

    public override string ToString() => DisplayName;
}
