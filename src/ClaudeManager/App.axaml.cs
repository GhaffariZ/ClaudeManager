using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using ClaudeManager.Core.Models;
using ClaudeManager.ViewModels;
using ClaudeManager.Views;

namespace ClaudeManager;

public partial class App : Application
{
    private readonly CancellationTokenSource _ipcCts = new();
    private MainViewModel? _vm;
    private MainWindow? _mainWindow;
    private TrayIcon? _trayIcon;
    private bool _allowExit;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _vm = new MainViewModel();
            _mainWindow = new MainWindow(_vm);
            desktop.MainWindow = _mainWindow;

            SetupTrayIcon(desktop);
            _vm.TrayStatusChanged += UpdateTrayIcon;

            SingleInstanceIpc.StartActivationListener(() =>
            {
                Dispatcher.UIThread.Post(ShowMainWindow);
            }, _ipcCts.Token);

            _mainWindow.Closing += (_, e) =>
            {
                if (!_allowExit && ShouldHideInsteadOfExit())
                {
                    e.Cancel = true;
                    _mainWindow.Hide();
                }
                else if (!_allowExit)
                {
                    ExitApp(desktop);
                }
            };

            _ = _vm.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private bool ShouldHideInsteadOfExit() =>
        _vm is not null && (_vm.IsWatchEnabled || _vm.MinimizeToTrayOnWatch);

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var openDashboard = new NativeMenuItem("Show ClaudeManager");
        openDashboard.Click += (_, _) => ShowMainWindow();

        var openClaude = new NativeMenuItem("Open Claude Safely");
        openClaude.Click += (_, _) => _ = _vm?.OpenSafelyAsync();

        var safeClose = new NativeMenuItem("Safe Close (For VPN Off)");
        safeClose.Click += (_, _) =>
        {
            ShowMainWindow();
            _ = _vm?.SafeCloseAsync();
        };

        var toggleWatch = new NativeMenuItem("Toggle Watch Guard");
        toggleWatch.Click += (_, _) =>
        {
            if (_vm is not null) _vm.IsWatchEnabled = !_vm.IsWatchEnabled;
        };

        var exitItem = new NativeMenuItem("Exit ClaudeManager");
        exitItem.Click += (_, _) => ExitApp(desktop);

        var menu = new NativeMenu();
        menu.Items.Add(openDashboard);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(openClaude);
        menu.Items.Add(safeClose);
        menu.Items.Add(toggleWatch);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = LoadTrayIcon("icon-idle.ico"),
            ToolTipText = "ClaudeManager — Checking status...",
            Menu = menu,
            IsVisible = true
        };
        _trayIcon.Clicked += (_, _) => ShowMainWindow();

        TrayIcon.SetIcons(this, [_trayIcon]);
    }

    private void UpdateTrayIcon(OverallSafetyState state, string tooltip)
    {
        if (_trayIcon is null) return;
        var iconFile = state switch
        {
            OverallSafetyState.RunningProtected or OverallSafetyState.SafeToOpen => "icon-safe.ico",
            OverallSafetyState.BlockedToOpen => "icon-warn.ico",
            OverallSafetyState.UnsafeExposeRisk => "icon-danger.ico",
            _ => "icon-idle.ico"
        };

        _trayIcon.Icon = LoadTrayIcon(iconFile);
        _trayIcon.ToolTipText = tooltip.Length > 120 ? tooltip[..120] : tooltip;
    }

    private static WindowIcon LoadTrayIcon(string fileName)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://ClaudeManager/Assets/{fileName}"));
        return new WindowIcon(stream);
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        if (!_mainWindow.IsVisible) _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
        {
            _mainWindow.WindowState = WindowState.Normal;
        }
        _mainWindow.Activate();
    }

    private void ExitApp(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _allowExit = true;
        _ipcCts.Cancel();
        _vm?.Dispose();
        if (_trayIcon is not null) _trayIcon.IsVisible = false;
        desktop.Shutdown();
    }
}
