using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.Utility;

namespace DiffViewer.ViewModels;

/// <summary>Checks for updates and runs the user's selected update action.</summary>
public sealed partial class UpdateNotificationViewModel : ObservableObject, IDisposable
{
    private readonly IUpdateService _updates;
    private readonly Func<AutoUpdateMode> _getMode;
    private readonly Func<UpdateCheckCadence> _getCadence;
    private readonly Func<string?> _getSkippedVersion;
    private readonly Action<string?> _setSkippedVersion;
    private readonly SemaphoreSlim _checkGate = new(1, 1);
    private readonly SemaphoreSlim _updateGate = new(1, 1);
    private readonly HashSet<string> _promptedVersions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _appliedVersions = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _lifetimeCts = new();

    private UpdateCheckResult? _pending;
    private DispatcherTimer? _timer;
    private bool _actionInProgress;
    private bool _isDisposed;
    private string? _failedVersion;

    public UpdateNotificationViewModel(
        IUpdateService updates,
        Func<AutoUpdateMode> getMode,
        Func<UpdateCheckCadence> getCadence,
        Func<string?> getSkippedVersion,
        Action<string?> setSkippedVersion)
    {
        _updates = updates ?? throw new ArgumentNullException(nameof(updates));
        _getMode = getMode ?? throw new ArgumentNullException(nameof(getMode));
        _getCadence = getCadence ?? throw new ArgumentNullException(nameof(getCadence));
        _getSkippedVersion = getSkippedVersion ?? throw new ArgumentNullException(nameof(getSkippedVersion));
        _setSkippedVersion = setSkippedVersion ?? throw new ArgumentNullException(nameof(setSkippedVersion));
    }

    /// <summary>Raised once per available version that needs user approval.</summary>
    public event EventHandler? UpdatePromptRequested;

    public string PromptDescription => _updates.CanAutoApply
        ? $"Version {PendingVersion} is ready. Choose Update now to download it, Later to decide another time, or Skip this version to hide this release."
        : $"Version {PendingVersion} is ready. Update now opens the release page in your browser. Later leaves this release available, or skip this version to hide it.";

    [ObservableProperty] private bool _isBannerVisible;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private string _pendingVersion = string.Empty;

    partial void OnPendingVersionChanged(string value) => OnPropertyChanged(nameof(PromptDescription));

    /// <summary>Checks for an update, then prompts or applies it according to settings.</summary>
    public async Task StartAsync(CancellationToken ct)
    {
        if (_isDisposed) return;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetimeCts.Token);
        var checkToken = linkedCts.Token;
        try
        {
            await _checkGate.WaitAsync(checkToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (checkToken.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var mode = _getMode();
            if (mode == AutoUpdateMode.Disabled)
            {
                ScheduleNextRecheck();
                return;
            }

            UpdateCheckResult result;
            try
            {
                result = await _updates.CheckAsync(checkToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (checkToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                if (_isDisposed) return;
                IsBannerVisible = true;
                StatusText = $"Could not check for updates: {error.Message}. DiffViewer will check again later.";
                ScheduleNextRecheck();
                return;
            }

            if (_isDisposed) return;
            if (!result.IsAvailable || string.IsNullOrWhiteSpace(result.Version))
            {
                ScheduleNextRecheck();
                return;
            }

            if (_actionInProgress)
            {
                ScheduleNextRecheck();
                return;
            }

            if (string.Equals(_getSkippedVersion(), result.Version, StringComparison.Ordinal))
            {
                ScheduleNextRecheck();
                return;
            }

            _pending = result;
            PendingVersion = result.Version;
            if (_appliedVersions.Contains(result.Version))
            {
                ScheduleNextRecheck();
                return;
            }
            var effectiveMode = mode;
            if (effectiveMode == AutoUpdateMode.Automatic && !_updates.CanAutoApply)
                effectiveMode = AutoUpdateMode.NotifyOnly;

            if (effectiveMode == AutoUpdateMode.Automatic)
            {
                try
                {
                    await DownloadAndApplyAsync(result, checkToken).ConfigureAwait(true);
                    _appliedVersions.Add(result.Version);
                }
                catch (OperationCanceledException) when (checkToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception error)
                {
                    ShowFailure(result, error);
                }
            }
            else if (_promptedVersions.Add(result.Version))
            {
                if (!string.Equals(_failedVersion, result.Version, StringComparison.Ordinal))
                {
                    IsBannerVisible = false;
                    StatusText = string.Empty;
                }
                UpdatePromptRequested?.Invoke(this, EventArgs.Empty);
            }

            ScheduleNextRecheck();
        }
        finally
        {
            _checkGate.Release();
        }
    }

    /// <summary>Downloads the update after the user selects Update now.</summary>
    [RelayCommand]
    private async Task UpdateNowAsync()
    {
        if (_pending is null || _actionInProgress) return;
        var pending = _pending;
        _actionInProgress = true;
        IsBannerVisible = true;
        StatusText = $"Downloading update v{pending.Version}...";
        try
        {
            await DownloadAndApplyAsync(pending, _lifetimeCts.Token).ConfigureAwait(true);
            if (pending.Version is not null)
                _appliedVersions.Add(pending.Version);
        }
        catch (OperationCanceledException) when (_lifetimeCts.IsCancellationRequested)
        {
            // App shutdown cancels update work without reporting an error.
        }
        catch (Exception error)
        {
            ShowFailure(pending, error);
        }
        finally
        {
            _actionInProgress = false;
        }
    }

    /// <summary>Closes the prompt without changing saved settings.</summary>
    [RelayCommand]
    private void Later()
    {
        IsBannerVisible = false;
    }

    /// <summary>Suppresses the currently offered version across future launches.</summary>
    [RelayCommand]
    private void SkipVersion()
    {
        if (_pending?.Version is null) return;
        _setSkippedVersion(_pending.Version);
        IsBannerVisible = false;
    }

    private async Task DownloadAndApplyAsync(UpdateCheckResult update, CancellationToken ct)
    {
        await _updateGate.WaitAsync(ct).ConfigureAwait(true);
        try
        {
            IsBannerVisible = true;
            StatusText = $"Downloading update v{update.Version}...";
            await _updates.DownloadAsync(update, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            await _updates.ApplyOnNextLaunchAsync(update, ct).ConfigureAwait(true);
            ct.ThrowIfCancellationRequested();
            StatusText = _updates.CanAutoApply
                ? $"Update v{update.Version} ready. It will install on next launch."
                : $"Release page opened for v{update.Version}.";
        }
        finally
        {
            _updateGate.Release();
        }
    }

    private void ShowFailure(UpdateCheckResult update, Exception error)
    {
        if (update.Version is not null)
            _promptedVersions.Remove(update.Version);
        IsBannerVisible = true;
        _failedVersion = update.Version;
        StatusText = $"Could not update to v{update.Version}: {error.Message}. DiffViewer will check again later.";
    }

    private void ScheduleNextRecheck()
    {
        if (_isDisposed) return;
        _timer?.Stop();
        var interval = _getCadence().ToInterval();
        if (interval is null) return;
        _timer = new DispatcherTimer { Interval = interval.Value };
        _timer.Tick += OnTimerTick;
        _timer.Start();
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_timer is null) return;
        _timer.Stop();
        await StartAsync(CancellationToken.None);
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            _timer = null;
        }
        _lifetimeCts.Cancel();
    }
}
