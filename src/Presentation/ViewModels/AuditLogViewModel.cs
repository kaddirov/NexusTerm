using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using NexusTerm.Application.Interfaces;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

public enum AuditVerificationState
{
    NotVerified,
    Valid,
    Tampered,
    Error
}

public sealed class AuditLogEntryViewModel
{
    private readonly AuditLogRecord _record;

    public AuditLogEntryViewModel(AuditLogRecord record)
    {
        _record = record ?? throw new ArgumentNullException(nameof(record));
    }

    public DateTime Timestamp => _record.Timestamp;
    public string FormattedTimestamp => _record.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);
    public string EventType => _record.EventType;
    public string Details => _record.Details;
    public string SourceFile => _record.SourceFile;
    public bool? IsIntegrityValid => _record.IsIntegrityValid;

    public string IntegrityLabel => _record.IsIntegrityValid switch
    {
        true => "Valide",
        false => "Altéré",
        null => "Non vérifié"
    };

    public string IntegrityState => _record.IsIntegrityValid switch
    {
        true => "Valid",
        false => "Invalid",
        null => "Unknown"
    };
}

public sealed class AuditLogViewModel : ViewModelBase
{
    private const string AllEventTypesLabel = "Tous";
    private const int DefaultMaxEntries = 500;

    private readonly ISecureAuditLogger _auditLogger;
    private readonly List<AuditLogEntryViewModel> _allEntries = new();

    private string _searchText = string.Empty;
    private string _selectedEventType = AllEventTypesLabel;
    private bool _isLoading;
    private AuditVerificationState _verificationState = AuditVerificationState.NotVerified;
    private string _verificationBadgeText = "Non vérifié";
    private string _verificationDetailText = "Cliquez sur « Vérifier HMAC » pour contrôler l'intégrité des entrées.";
    private int _validCount;
    private int _invalidCount;
    private string _errorMessage = string.Empty;

    public AuditLogViewModel(ISecureAuditLogger auditLogger)
    {
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));

        Entries = new ObservableCollection<AuditLogEntryViewModel>();
        EventTypes = new ObservableCollection<string> { AllEventTypesLabel };

        RefreshCommand = new AsyncRelayCommand<object>(_ => LoadAsync(verifyIntegrity: false));
        VerifyHmacCommand = new AsyncRelayCommand<object>(_ => LoadAsync(verifyIntegrity: true));
    }

    public ObservableCollection<AuditLogEntryViewModel> Entries { get; }
    public ObservableCollection<string> EventTypes { get; }

    public ICommand RefreshCommand { get; }
    public ICommand VerifyHmacCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilters();
            }
        }
    }

    public string SelectedEventType
    {
        get => _selectedEventType;
        set
        {
            if (SetProperty(ref _selectedEventType, string.IsNullOrEmpty(value) ? AllEventTypesLabel : value))
            {
                ApplyFilters();
            }
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public AuditVerificationState VerificationState
    {
        get => _verificationState;
        private set
        {
            if (SetProperty(ref _verificationState, value))
            {
                OnPropertyChanged(nameof(VerificationStateName));
            }
        }
    }

    public string VerificationStateName => VerificationState.ToString();

    public string VerificationBadgeText
    {
        get => _verificationBadgeText;
        private set => SetProperty(ref _verificationBadgeText, value);
    }

    public string VerificationDetailText
    {
        get => _verificationDetailText;
        private set => SetProperty(ref _verificationDetailText, value);
    }

    public int ValidCount
    {
        get => _validCount;
        private set => SetProperty(ref _validCount, value);
    }

    public int InvalidCount
    {
        get => _invalidCount;
        private set => SetProperty(ref _invalidCount, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    public string EntryCountSummary =>
        Entries.Count == _allEntries.Count
            ? $"{Entries.Count} entrée(s)"
            : $"{Entries.Count} / {_allEntries.Count} entrée(s)";

    public bool HasNoEntries => !IsLoading && Entries.Count == 0;

    public async Task LoadAsync(bool verifyIntegrity, CancellationToken cancellationToken = default)
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        ErrorMessage = string.Empty;
        OnPropertyChanged(nameof(HasNoEntries));

        try
        {
            var records = await _auditLogger
                .ReadAuditLogAsync(verifyIntegrity, DefaultMaxEntries, cancellationToken)
                .ConfigureAwait(true);

            _allEntries.Clear();
            foreach (var record in records)
            {
                _allEntries.Add(new AuditLogEntryViewModel(record));
            }

            UpdateEventTypes();
            ApplyFilters();
            UpdateVerificationSummary(verifyIntegrity);
        }
        catch (OperationCanceledException)
        {
            // Ignored when window closes or load is cancelled.
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            VerificationState = AuditVerificationState.Error;
            VerificationBadgeText = "Erreur";
            VerificationDetailText = $"Impossible de lire le journal d'audit : {ex.Message}";
            ValidCount = 0;
            InvalidCount = 0;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasNoEntries));
        }
    }

    private void UpdateEventTypes()
    {
        var previousSelection = SelectedEventType;
        var distinctTypes = _allEntries
            .Select(e => e.EventType)
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        EventTypes.Clear();
        EventTypes.Add(AllEventTypesLabel);
        foreach (var type in distinctTypes)
        {
            EventTypes.Add(type);
        }

        var match = EventTypes.FirstOrDefault(t => string.Equals(t, previousSelection, StringComparison.OrdinalIgnoreCase));
        _selectedEventType = match ?? AllEventTypesLabel;
        OnPropertyChanged(nameof(SelectedEventType));
    }

    private void ApplyFilters()
    {
        var query = _searchText?.Trim() ?? string.Empty;
        var filterByType = !string.Equals(_selectedEventType, AllEventTypesLabel, StringComparison.OrdinalIgnoreCase);

        Entries.Clear();
        foreach (var entry in _allEntries)
        {
            if (filterByType && !string.Equals(entry.EventType, _selectedEventType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (query.Length > 0 && !MatchesSearch(entry, query))
            {
                continue;
            }

            Entries.Add(entry);
        }

        OnPropertyChanged(nameof(EntryCountSummary));
        OnPropertyChanged(nameof(HasNoEntries));
    }

    private static bool MatchesSearch(AuditLogEntryViewModel entry, string query)
    {
        return entry.FormattedTimestamp.Contains(query, StringComparison.OrdinalIgnoreCase)
            || entry.EventType.Contains(query, StringComparison.OrdinalIgnoreCase)
            || entry.Details.Contains(query, StringComparison.OrdinalIgnoreCase)
            || entry.IntegrityLabel.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateVerificationSummary(bool verified)
    {
        if (!verified)
        {
            ValidCount = 0;
            InvalidCount = 0;
            VerificationState = AuditVerificationState.NotVerified;
            VerificationBadgeText = "Non vérifié";
            VerificationDetailText = _allEntries.Count == 0
                ? "Aucune entrée d'audit trouvée."
                : "Cliquez sur « Vérifier HMAC » pour contrôler l'intégrité des entrées.";
            return;
        }

        int valid = 0;
        int invalid = 0;
        foreach (var entry in _allEntries)
        {
            if (entry.IsIntegrityValid == true)
            {
                valid++;
            }
            else if (entry.IsIntegrityValid == false)
            {
                invalid++;
            }
        }

        ValidCount = valid;
        InvalidCount = invalid;

        if (_allEntries.Count == 0)
        {
            VerificationState = AuditVerificationState.Valid;
            VerificationBadgeText = "Valide";
            VerificationDetailText = "Aucune entrée à vérifier (0 valide, 0 altérée).";
        }
        else if (invalid > 0)
        {
            VerificationState = AuditVerificationState.Tampered;
            VerificationBadgeText = "Altéré";
            VerificationDetailText = $"{valid} valide(s) • {invalid} altérée(s)";
        }
        else
        {
            VerificationState = AuditVerificationState.Valid;
            VerificationBadgeText = "Valide";
            VerificationDetailText = $"{valid} valide(s) • 0 altérée";
        }
    }
}
