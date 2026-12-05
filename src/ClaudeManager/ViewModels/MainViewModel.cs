using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ClaudeManager.Core.Config;
using ClaudeManager.Core.Models;
using ClaudeManager.Core.Network;
using ClaudeManager.Core.Orchestration;

namespace ClaudeManager.ViewModels;

public sealed class AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
{
    private bool _isExecuting;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_isExecuting && (canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        _isExecuting = true;
        RaiseCanExecuteChanged();
        try
        {
            await execute();
        }
        finally
        {
            _isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => execute();
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private static readonly IBrush EmeraldBg = new SolidColorBrush(Color.Parse("#0D2F24"));
    private static readonly IBrush EmeraldBorder = new SolidColorBrush(Color.Parse("#10B981"));
    private static readonly IBrush EmeraldAccent = new SolidColorBrush(Color.Parse("#34D399"));

    private static readonly IBrush SkyBg = new SolidColorBrush(Color.Parse("#0E2235"));
    private static readonly IBrush SkyBorder = new SolidColorBrush(Color.Parse("#38BDF8"));
    private static readonly IBrush SkyAccent = new SolidColorBrush(Color.Parse("#7DD3FC"));

    private static readonly IBrush AmberBg = new SolidColorBrush(Color.Parse("#2D210B"));
    private static readonly IBrush AmberBorder = new SolidColorBrush(Color.Parse("#F59E0B"));
    private static readonly IBrush AmberAccent = new SolidColorBrush(Color.Parse("#FBBF24"));

    private static readonly IBrush DangerBg = new SolidColorBrush(Color.Parse("#351016"));
    private static readonly IBrush DangerBorder = new SolidColorBrush(Color.Parse("#EF4444"));
    private static readonly IBrush DangerAccent = new SolidColorBrush(Color.Parse("#FCA5A5"));

    private readonly ClaudeManagerService _manager;
    private readonly WatchGuardService _watchGuard;
    private CancellationTokenSource? _watchCts;
    private TaskCompletionSource<BusyAction>? _busyTcs;

    private OverallSafetyState _currentState = OverallSafetyState.SafeForVpnOff;
    private string _headline = "Checking network & Claude status...";
    private string _guidance = "Verifying VPN adapter, ipcheck.ing Geo-IP, and background services.";
    private IBrush _heroBackground = SkyBg;
    private IBrush _heroBorder = SkyBorder;
    private IBrush _heroAccent = SkyAccent;

    private string _countryHeadline = "Checking...";
    private string _publicIpDisplay = "—";
    private string _geoProviderDisplay = "ipcheck.ing";
    private string _vpnAdapterDisplay = "Checking adapters...";
    private string _ipv6StatusDisplay = "Checking IPv6...";
    private string _networkWarningText = string.Empty;
    private bool _hasNetworkWarning;

    private string _claudeProcessDisplay = "Checking...";
    private string _serviceStatusDisplay = "Checking...";
    private bool _hasAutoStartRisk;
    private string _autoStartWarningText = string.Empty;

    private string _activityDisplay = "Idle";
    private string _watchStatusText = "Watch Guard Off";
    private bool _isWatchEnabled;
    private bool _isBusy;
    private string _lastActionMessage = "Ready.";
    private bool _showDetails;

    private bool _isBusyOverlayVisible;
    private string _busySummaryText = string.Empty;

    private bool _isSettingsVisible;
    private bool _isBlocklistMode = true;
    private string _blockedCountriesText = string.Empty;
    private string _allowedCountriesText = string.Empty;
    private bool _requireAdapterOrProxy = true;
    private bool _allowProxyOnlyMode = true;
    private bool _checkIpv6Leak = true;
    private string _watchIntervalText = "5";
    private bool _watchForceCloseOnDrop = true;
    private bool _minimizeToTrayOnWatch = true;

    public MainViewModel() : this(ClaudeManagerService.CreateDefault())
    {
    }

    public MainViewModel(ClaudeManagerService manager)
    {
        _manager = manager;
        _watchGuard = new WatchGuardService(manager);

        RefreshCommand = new AsyncRelayCommand(() => RefreshAsync(sampleJobs: true));
        OpenSafelyCommand = new AsyncRelayCommand(OpenSafelyAsync, () => !_isBusy);
        SafeCloseCommand = new AsyncRelayCommand(SafeCloseAsync, () => !_isBusy);
        HardenStartupCommand = new AsyncRelayCommand(HardenStartupAsync, () => !_isBusy);
        CheckJobsCommand = new AsyncRelayCommand(() => RefreshAsync(sampleJobs: true), () => !_isBusy);

        WaitAndRecheckCommand = new RelayCommand(() => _busyTcs?.TrySetResult(BusyAction.WaitAndRecheck));
        ForceCloseAnywayCommand = new RelayCommand(() => _busyTcs?.TrySetResult(BusyAction.ForceClose));
        CancelBusyCommand = new RelayCommand(() => _busyTcs?.TrySetResult(BusyAction.Cancel));

        OpenSettingsCommand = new AsyncRelayCommand(LoadSettingsAndOpenAsync);
        SaveSettingsCommand = new AsyncRelayCommand(SaveSettingsAsync);
        CloseSettingsCommand = new RelayCommand(() => IsSettingsVisible = false);
        ToggleDetailsCommand = new RelayCommand(() => ShowDetails = !ShowDetails);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<OverallSafetyState, string>? TrayStatusChanged;

    public ObservableCollection<string> BusySignals { get; } = [];
    public ObservableCollection<string> EventLogs { get; } = [];

    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand OpenSafelyCommand { get; }
    public AsyncRelayCommand SafeCloseCommand { get; }
    public AsyncRelayCommand HardenStartupCommand { get; }
    public AsyncRelayCommand CheckJobsCommand { get; }
    public RelayCommand WaitAndRecheckCommand { get; }
    public RelayCommand ForceCloseAnywayCommand { get; }
    public RelayCommand CancelBusyCommand { get; }
    public AsyncRelayCommand OpenSettingsCommand { get; }
    public AsyncRelayCommand SaveSettingsCommand { get; }
    public RelayCommand CloseSettingsCommand { get; }
    public RelayCommand ToggleDetailsCommand { get; }

    public OverallSafetyState CurrentState
    {
        get => _currentState;
        private set => SetField(ref _currentState, value);
    }

    public string Headline { get => _headline; private set => SetField(ref _headline, value); }
    public string Guidance { get => _guidance; private set => SetField(ref _guidance, value); }
    public IBrush HeroBackground { get => _heroBackground; private set => SetField(ref _heroBackground, value); }
    public IBrush HeroBorder { get => _heroBorder; private set => SetField(ref _heroBorder, value); }
    public IBrush HeroAccent { get => _heroAccent; private set => SetField(ref _heroAccent, value); }

    public string CountryHeadline { get => _countryHeadline; private set => SetField(ref _countryHeadline, value); }
    public string PublicIpDisplay { get => _publicIpDisplay; private set => SetField(ref _publicIpDisplay, value); }
    public string GeoProviderDisplay { get => _geoProviderDisplay; private set => SetField(ref _geoProviderDisplay, value); }
    public string VpnAdapterDisplay { get => _vpnAdapterDisplay; private set => SetField(ref _vpnAdapterDisplay, value); }
    public string Ipv6StatusDisplay { get => _ipv6StatusDisplay; private set => SetField(ref _ipv6StatusDisplay, value); }
    public string NetworkWarningText { get => _networkWarningText; private set => SetField(ref _networkWarningText, value); }
    public bool HasNetworkWarning { get => _hasNetworkWarning; private set => SetField(ref _hasNetworkWarning, value); }

    public string ClaudeProcessDisplay { get => _claudeProcessDisplay; private set => SetField(ref _claudeProcessDisplay, value); }
    public string ServiceStatusDisplay { get => _serviceStatusDisplay; private set => SetField(ref _serviceStatusDisplay, value); }
    public bool HasAutoStartRisk { get => _hasAutoStartRisk; private set => SetField(ref _hasAutoStartRisk, value); }
    public string AutoStartWarningText { get => _autoStartWarningText; private set => SetField(ref _autoStartWarningText, value); }

    public string ActivityDisplay { get => _activityDisplay; private set => SetField(ref _activityDisplay, value); }
    public string WatchStatusText { get => _watchStatusText; private set => SetField(ref _watchStatusText, value); }
    public bool IsBusy { get => _isBusy; private set { if (SetField(ref _isBusy, value)) NotifyCommands(); } }
    public string LastActionMessage { get => _lastActionMessage; private set => SetField(ref _lastActionMessage, value); }
    public bool ShowDetails { get => _showDetails; set => SetField(ref _showDetails, value); }

    public bool IsBusyOverlayVisible { get => _isBusyOverlayVisible; private set => SetField(ref _isBusyOverlayVisible, value); }
    public string BusySummaryText { get => _busySummaryText; private set => SetField(ref _busySummaryText, value); }

    public bool IsSettingsVisible { get => _isSettingsVisible; set => SetField(ref _isSettingsVisible, value); }
    public bool IsBlocklistMode { get => _isBlocklistMode; set => SetField(ref _isBlocklistMode, value); }
    public string BlockedCountriesText { get => _blockedCountriesText; set => SetField(ref _blockedCountriesText, value); }
    public string AllowedCountriesText { get => _allowedCountriesText; set => SetField(ref _allowedCountriesText, value); }
    public bool RequireAdapterOrProxy { get => _requireAdapterOrProxy; set => SetField(ref _requireAdapterOrProxy, value); }
    public bool AllowProxyOnlyMode { get => _allowProxyOnlyMode; set => SetField(ref _allowProxyOnlyMode, value); }
    public bool CheckIpv6Leak { get => _checkIpv6Leak; set => SetField(ref _checkIpv6Leak, value); }
    public string WatchIntervalText { get => _watchIntervalText; set => SetField(ref _watchIntervalText, value); }
    public bool WatchForceCloseOnDrop { get => _watchForceCloseOnDrop; set => SetField(ref _watchForceCloseOnDrop, value); }
    public bool MinimizeToTrayOnWatch { get => _minimizeToTrayOnWatch; set => SetField(ref _minimizeToTrayOnWatch, value); }

    public bool IsWatchEnabled
    {
        get => _isWatchEnabled;
        set
        {
            if (!SetField(ref _isWatchEnabled, value)) return;
            if (value) StartWatch();
            else StopWatch();
        }
    }

    public async Task InitializeAsync()
    {
        var cfg = await _manager.ConfigStore.LoadAsync();
        MinimizeToTrayOnWatch = cfg.UiPolicy.MinimizeToTray;
        await RefreshAsync(sampleJobs: true);
        if (cfg.UiPolicy.StartWatchOnLaunch)
        {
            IsWatchEnabled = true;
        }
    }

    public async Task RefreshAsync(bool sampleJobs)
    {
        IsBusy = true;
        try
        {
            var snap = await _manager.GetStatusAsync(sampleJobs: sampleJobs);
            ApplySnapshot(snap);
            AddLog($"Refreshed: {snap.Headline}");
        }
        catch (Exception ex)
        {
            LastActionMessage = $"Refresh failed: {ex.Message}";
            AddLog(LastActionMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task OpenSafelyAsync()
    {
        IsBusy = true;
        LastActionMessage = "Running VPN & ipcheck.ing safety verification...";
        try
        {
            var outcome = await _manager.OpenSafelyAsync();
            if (outcome.Status is not null) ApplySnapshot(outcome.Status);
            LastActionMessage = $"{outcome.Title}: {outcome.Message}";
            AddLog(LastActionMessage);
        }
        catch (Exception ex)
        {
            LastActionMessage = $"Open failed: {ex.Message}";
            AddLog(LastActionMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SafeCloseAsync()
    {
        IsBusy = true;
        LastActionMessage = "Checking for active Claude jobs before shutting down...";
        try
        {
            var outcome = await _manager.CloseSafelyAsync(force: false, onBusy: AskUserBusyDecisionAsync);
            if (outcome.Status is not null) ApplySnapshot(outcome.Status);
            LastActionMessage = $"{outcome.Title}: {outcome.Message}";
            AddLog(LastActionMessage);
        }
        catch (Exception ex)
        {
            LastActionMessage = $"Safe Close failed: {ex.Message}";
            AddLog(LastActionMessage);
        }
        finally
        {
            IsBusyOverlayVisible = false;
            IsBusy = false;
        }
    }

    public async Task HardenStartupAsync()
    {
        IsBusy = true;
        try
        {
            var outcome = await _manager.HardenStartupAsync();
            if (outcome.Status is not null) ApplySnapshot(outcome.Status);
            LastActionMessage = $"{outcome.Title}: {outcome.Message}";
            AddLog(LastActionMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<BusyAction> AskUserBusyDecisionAsync(ActivityReport report)
    {
        _busyTcs = new TaskCompletionSource<BusyAction>();
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            BusySignals.Clear();
            foreach (var s in report.Signals)
            {
                BusySignals.Add($"[{s.Category}] {s.Description}");
            }
            BusySummaryText = report.Summary;
            IsBusyOverlayVisible = true;
        });

        var result = await _busyTcs.Task;
        await Dispatcher.UIThread.InvokeAsync(() => IsBusyOverlayVisible = false);
        return result;
    }

    private void StartWatch()
    {
        StopWatch();
        _watchCts = new CancellationTokenSource();
        WatchStatusText = "Watch Guard Active";
        AddLog("Watch Guard enabled.");
        var token = _watchCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await _watchGuard.RunLoopAsync(async tick =>
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        ApplySnapshot(tick.Status);
                        WatchStatusText = tick.EmergencyTriggered
                            ? $"EMERGENCY CLOSE @ {DateTime.Now:HH:mm:ss}"
                            : $"Guard OK @ {DateTime.Now:HH:mm:ss}";
                        if (tick.EmergencyTriggered)
                        {
                            LastActionMessage = tick.Note;
                            AddLog(tick.Note);
                        }
                    });
                }, cancellationToken: token);
            }
            catch (OperationCanceledException)
            {
                // Normal cancellation
            }
        }, token);
    }

    private void StopWatch()
    {
        if (_watchCts is not null)
        {
            _watchCts.Cancel();
            _watchCts.Dispose();
            _watchCts = null;
        }
        WatchStatusText = "Watch Guard Off";
    }

    private async Task LoadSettingsAndOpenAsync()
    {
        var cfg = await _manager.ConfigStore.LoadAsync();
        IsBlocklistMode = cfg.CountryPolicy.Mode == CountryPolicyMode.Blocklist;
        BlockedCountriesText = string.Join(", ", cfg.CountryPolicy.BlockedCountries);
        AllowedCountriesText = string.Join(", ", cfg.CountryPolicy.AllowedCountries);
        RequireAdapterOrProxy = cfg.NetworkPolicy.RequireAdapterOrProxy;
        AllowProxyOnlyMode = cfg.NetworkPolicy.AllowProxyOnlyMode;
        CheckIpv6Leak = cfg.NetworkPolicy.CheckIpv6Leak;
        WatchIntervalText = cfg.ClaudePolicy.WatchIntervalSeconds.ToString();
        WatchForceCloseOnDrop = cfg.ClaudePolicy.WatchForceCloseOnDrop;
        MinimizeToTrayOnWatch = cfg.UiPolicy.MinimizeToTray;
        IsSettingsVisible = true;
    }

    private async Task SaveSettingsAsync()
    {
        var current = await _manager.ConfigStore.LoadAsync();
        var interval = int.TryParse(WatchIntervalText, out var v) ? v : current.ClaudePolicy.WatchIntervalSeconds;

        var updated = current with
        {
            CountryPolicy = current.CountryPolicy with
            {
                Mode = IsBlocklistMode ? CountryPolicyMode.Blocklist : CountryPolicyMode.Allowlist,
                BlockedCountries = SplitCodes(BlockedCountriesText),
                AllowedCountries = SplitCodes(AllowedCountriesText)
            },
            NetworkPolicy = current.NetworkPolicy with
            {
                RequireAdapterOrProxy = RequireAdapterOrProxy,
                AllowProxyOnlyMode = AllowProxyOnlyMode,
                CheckIpv6Leak = CheckIpv6Leak
            },
            ClaudePolicy = current.ClaudePolicy with
            {
                WatchIntervalSeconds = interval,
                WatchForceCloseOnDrop = WatchForceCloseOnDrop
            },
            UiPolicy = current.UiPolicy with
            {
                MinimizeToTray = MinimizeToTrayOnWatch
            }
        };

        await _manager.ConfigStore.SaveAsync(updated);
        IsSettingsVisible = false;
        LastActionMessage = "Settings saved.";
        AddLog($"Saved config to {ConfigStore.ResolvePath()}");
        await RefreshAsync(sampleJobs: false);
    }

    private void ApplySnapshot(ManagerStatusSnapshot snap)
    {
        CurrentState = snap.OverallState;
        Headline = snap.Headline;
        Guidance = snap.Guidance;

        (HeroBackground, HeroBorder, HeroAccent) = snap.OverallState switch
        {
            OverallSafetyState.RunningProtected => (EmeraldBg, EmeraldBorder, EmeraldAccent),
            OverallSafetyState.SafeToOpen => (EmeraldBg, EmeraldBorder, EmeraldAccent),
            OverallSafetyState.SafeForVpnOff => (SkyBg, SkyBorder, SkyAccent),
            OverallSafetyState.BlockedToOpen => (AmberBg, AmberBorder, AmberAccent),
            OverallSafetyState.UnsafeExposeRisk => (DangerBg, DangerBorder, DangerAccent),
            _ => (SkyBg, SkyBorder, SkyAccent)
        };

        if (snap.Safety.Verdict == SafetyVerdict.SafeWithWarnings &&
            snap.OverallState is OverallSafetyState.SafeToOpen or OverallSafetyState.RunningProtected)
        {
            (HeroBackground, HeroBorder, HeroAccent) = (AmberBg, AmberBorder, AmberAccent);
        }

        var code = snap.Safety.CountryCode ?? "??";
        var cname = snap.Safety.CountryName ?? "Unknown Location";
        CountryHeadline = snap.Safety.Verdict == SafetyVerdict.Blocked
            ? $"{code} — BLOCKED"
            : $"{code} • {cname}";
        PublicIpDisplay = snap.Safety.PublicIpv4 ?? "Unavailable";
        GeoProviderDisplay = snap.Safety.UsedFallback
            ? $"Fallback ({snap.Safety.PrimaryProvider ?? "Failed"})"
            : $"Primary: {snap.Safety.PrimaryProvider ?? "ipcheck.ing"}";

        var adapters = snap.Safety.Network.ActiveVpnAdapters;
        VpnAdapterDisplay = adapters.Count > 0
            ? string.Join(", ", adapters.Select(a => a.Name))
            : snap.Safety.Network.SystemProxy.IsEnabled
                ? $"Proxy Only ({snap.Safety.Network.SystemProxy.Source})"
                : "No Active VPN or Proxy";

        Ipv6StatusDisplay = snap.Safety.Ipv6Check.Status switch
        {
            Ipv6LeakStatus.NoLeak => "IPv6: No Leak",
            Ipv6LeakStatus.SafeRouted => $"IPv6: Safe ({snap.Safety.Ipv6Check.CountryCode})",
            Ipv6LeakStatus.BlockedLeak => $"IPv6 LEAK ({snap.Safety.Ipv6Check.CountryCode})",
            Ipv6LeakStatus.CountryMismatch => $"IPv6 MISMATCH ({snap.Safety.Ipv6Check.CountryCode})",
            _ => $"IPv6: {snap.Safety.Ipv6Check.Status}"
        };

        var notes = snap.Safety.BlockReasons.Concat(snap.Safety.Warnings).ToArray();
        HasNetworkWarning = notes.Length > 0;
        NetworkWarningText = string.Join(" ", notes);

        ClaudeProcessDisplay = snap.Runtime.RunningProcesses.Count == 0
            ? "0 processes running"
            : $"{snap.Runtime.RunningProcesses.Count} running ({string.Join(", ", snap.Runtime.RunningProcesses.Select(p => p.Name).Distinct().Take(3))})";

        if (snap.Runtime.BackgroundServices.Count == 0)
        {
            ServiceStatusDisplay = snap.Runtime.HasNamedPipeActive
                ? "No OS service • Named pipe active"
                : "No background services active";
        }
        else
        {
            ServiceStatusDisplay = string.Join(", ",
                snap.Runtime.BackgroundServices.Select(s => $"{s.Name}: {s.Status} ({s.StartupMode})"));
        }

        HasAutoStartRisk = snap.Runtime.HasAutoStartRisk;
        AutoStartWarningText = snap.Runtime.HasAutoStartRisk
            ? "Starts automatically at boot before your VPN."
            : string.Empty;

        ActivityDisplay = snap.Activity is null
            ? (snap.Runtime.RunningProcesses.Count == 0 ? "Idle — safe for VPN off" : "Click 'Check Jobs' or Safe Close")
            : (snap.Activity.IsBusy ? $"Busy: {snap.Activity.Summary}" : "Idle — safe to close");

        TrayStatusChanged?.Invoke(snap.OverallState, $"{snap.Headline} | {CountryHeadline}");
    }

    private void AddLog(string msg)
    {
        var entry = $"{DateTime.Now:HH:mm:ss}  {msg}";
        EventLogs.Insert(0, entry);
        while (EventLogs.Count > 30) EventLogs.RemoveAt(EventLogs.Count - 1);
    }

    private static string[] SplitCodes(string raw) =>
        raw.Split([',', ';', ' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
           .Select(s => s.Trim().ToUpperInvariant())
           .ToArray();

    private void NotifyCommands()
    {
        OpenSafelyCommand.RaiseCanExecuteChanged();
        SafeCloseCommand.RaiseCanExecuteChanged();
        HardenStartupCommand.RaiseCanExecuteChanged();
        CheckJobsCommand.RaiseCanExecuteChanged();
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
        return true;
    }

    public void Dispose()
    {
        StopWatch();
    }
}
