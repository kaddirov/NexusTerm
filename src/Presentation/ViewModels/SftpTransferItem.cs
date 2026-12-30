using System;
using NexusTerm.Presentation.Core;

namespace NexusTerm.Presentation.ViewModels;

/// <summary>
/// Represents a file transfer item in the SFTP transfer queue with real-time progress, speed and ETA.
/// </summary>
public sealed class SftpTransferItem : ViewModelBase, IDisposable
{
    private long _transferredBytes;
    private double _progress;
    private string _status = "En attente";
    private string _errorMessage = string.Empty;
    private string _speedText = string.Empty;
    private string _etaText = string.Empty;
    private readonly System.Diagnostics.Stopwatch _stopwatch;
    private long _lastBytesSample;
    private double _lastSampleTimeSeconds;

    public string FileName { get; }
    public bool IsUpload { get; }
    public string SourcePath { get; }
    public string DestinationPath { get; }
    public long TotalBytes { get; }

    private System.Threading.CancellationTokenSource _cts = new();
    public System.Threading.CancellationToken CancellationToken => _cts.Token;
    public System.Windows.Input.ICommand CancelCommand { get; }
    public System.Windows.Input.ICommand ResumeCommand { get; }

    public SftpTransferItem(string fileName, bool isUpload, string sourcePath, string destinationPath, long totalBytes, Action<SftpTransferItem>? onResume = null)
    {
        FileName = fileName;
        IsUpload = isUpload;
        SourcePath = sourcePath;
        DestinationPath = destinationPath;
        TotalBytes = totalBytes;
        _stopwatch = new System.Diagnostics.Stopwatch();

        CancelCommand = new RelayCommand(_ => CancelTransfer(), _ => CanCancel);
        ResumeCommand = new RelayCommand(_ => onResume?.Invoke(this), _ => CanResume);
    }

    public bool CanCancel => Status == "En cours" || Status == "En attente";
    public bool CanResume => TotalBytes > 0 && (Status == "Échoué" || Status == "Annulé");

    public void ResetCancellationToken()
    {
        _cts.Dispose();
        _cts = new System.Threading.CancellationTokenSource();
    }

    public void CancelTransfer()
    {
        if (CanCancel)
        {
            try
            {
                _cts.Cancel();
            }
            catch { }
            Status = "Annulé";
        }
    }

    public void StartTracking()
    {
        _stopwatch.Restart();
        _lastBytesSample = 0;
        _lastSampleTimeSeconds = 0;
        SpeedText = string.Empty;
        EtaText = string.Empty;
    }

    public long TransferredBytes
    {
        get => _transferredBytes;
        set
        {
            if (SetProperty(ref _transferredBytes, value))
            {
                if (TotalBytes > 0)
                {
                    Progress = Math.Min(100.0, (double)value / TotalBytes * 100.0);
                }

                OnPropertyChanged(nameof(ProgressSummary));
                UpdateSpeedAndEta(value);
            }
        }
    }

    private void UpdateSpeedAndEta(long currentTransferred)
    {
        if (!_stopwatch.IsRunning)
        {
            _stopwatch.Start();
            return;
        }

        double elapsedSeconds = _stopwatch.Elapsed.TotalSeconds;
        double sampleInterval = elapsedSeconds - _lastSampleTimeSeconds;

        if (sampleInterval >= 0.5) // update speed every 500ms to avoid UI flickering
        {
            long bytesDelta = currentTransferred - _lastBytesSample;
            double speedBytesPerSec = bytesDelta / sampleInterval;

            SpeedText = FormatBytes(speedBytesPerSec) + "/s";

            if (TotalBytes > 0 && speedBytesPerSec > 0)
            {
                long remainingBytes = Math.Max(0, TotalBytes - currentTransferred);
                double remainingSeconds = remainingBytes / speedBytesPerSec;

                if (remainingSeconds < 60)
                {
                    EtaText = $"{(int)remainingSeconds}s";
                }
                else if (remainingSeconds < 3600)
                {
                    EtaText = $"{remainingSeconds / 60:F0}m";
                }
                else
                {
                    EtaText = $"{remainingSeconds / 3600:F1}h";
                }
            }
            else
            {
                EtaText = string.Empty;
            }

            _lastBytesSample = currentTransferred;
            _lastSampleTimeSeconds = elapsedSeconds;
        }
    }

    public string SpeedText
    {
        get => _speedText;
        private set => SetProperty(ref _speedText, value);
    }

    public string EtaText
    {
        get => _etaText;
        private set => SetProperty(ref _etaText, value);
    }

    public string ProgressSummary
    {
        get
        {
            if (TotalBytes <= 0)
            {
                return FormatBytes(_transferredBytes);
            }

            return $"{FormatBytes(_transferredBytes)} / {FormatBytes(TotalBytes)} ({Progress:F0}%)";
        }
    }

    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    public string Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(CanResume));
                if (value == "Terminé" || value == "Échoué" || value == "Annulé")
                {
                    _stopwatch.Stop();
                    SpeedText = string.Empty;
                    EtaText = string.Empty;
                }
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set => SetProperty(ref _errorMessage, value);
    }

    private static string FormatBytes(double bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        int i = 0;
        while (bytes >= 1024 && i < units.Length - 1)
        {
            bytes /= 1024;
            i++;
        }
        return $"{bytes:0.#} {units[i]}";
    }

    public void Dispose()
    {
        _cts.Dispose();
    }
}
