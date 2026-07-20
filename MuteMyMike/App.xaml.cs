using System.Windows;
using System.Windows.Media.Imaging;
using Hardcodet.Wpf.TaskbarNotification;
using MuteMyMike.Models;
using MuteMyMike.Services;
using MuteMyMike.Views;

namespace MuteMyMike;

public partial class App : Application
{
    private const string MutexName = "MuteMyMike.SingleInstance.v1";

    private Mutex? _mutex;
    private LogService? _log;
    private ConfigService? _configService;
    private AudioMuteService? _audio;
    private HotkeyService? _hotkeys;
    private ChromeGateService? _chromeGate;
    private StartupService? _startup;
    private AppConfig? _config;
    private StatusOverlay? _overlay;
    private SettingsWindow? _settings;
    private TaskbarIcon? _tray;
    private BitmapImage? _mutedIcon;
    private BitmapImage? _liveIcon;
    private DateTime _lastChromeHintUtc = DateTime.MinValue;
    private volatile bool _shuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "MuteMyMike is already running.\nCheck the system tray.",
                "MuteMyMike",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            _log?.Error("Unhandled UI exception", args.Exception);
            _audio?.FailClosed();
            args.Handled = true;
            _shuttingDown = true;
            Shutdown();
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                _log?.Error("Unhandled domain exception", ex);
            }

            _audio?.FailClosed();
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _log?.Error("Unobserved task exception", args.Exception);
            _audio?.FailClosed();
            args.SetObserved();
        };

        try
        {
            Bootstrap();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"MuteMyMike failed to start:\n\n{ex.Message}",
                "MuteMyMike",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }

    private void Bootstrap()
    {
        _log = new LogService();
        _log.Info("=== MuteMyMike starting ===");

        _configService = new ConfigService(_log);
        _config = _configService.Load();
        _chromeGate = new ChromeGateService(_log) { OnlyWhenChromeRunning = _config.ChromeGateEnabled };
        _startup = new StartupService(_log);

        // Keep config and OS startup folder in sync.
        if (_config.LaunchAtStartup != _startup.IsEnabled())
        {
            try
            {
                _startup.SetEnabled(_config.LaunchAtStartup);
            }
            catch
            {
                _config.LaunchAtStartup = _startup.IsEnabled();
            }
        }

        _mutedIcon = LoadIcon("muted.ico");
        _liveIcon = LoadIcon("live.ico");

        _tray = (TaskbarIcon)FindResource("TrayIcon");
        _tray.IconSource = _mutedIcon;
        _tray.TrayLeftMouseUp += (_, _) => OpenSettings();

        _overlay = new StatusOverlay();
        _overlay.SetCorner(_config.OverlayCorner);
        if (_config.ShowOverlay)
        {
            _overlay.Show();
            _overlay.SetMutedState(true);
        }

        _audio = new AudioMuteService(_log);
        _audio.MuteChanged += OnMuteChanged;
        _audio.Initialize();

        _hotkeys = new HotkeyService(_log);
        _hotkeys.Initialize();
        _hotkeys.Pressed += OnPttPressed;
        _hotkeys.Released += OnPttReleased;

        if (!_hotkeys.TryRegister(_config, out var hotkeyError))
        {
            _log.Warn($"Initial PTT hotkey failed: {hotkeyError}");
            _overlay.ShowHint("Hotkey unavailable");
            // Still open settings so the user can pick another key.
            Dispatcher.BeginInvoke(OpenSettings);
        }

        UpdateTrayTooltip(muted: true);
        _log.Info("Ready");
    }

    private void OnPttPressed(object? sender, EventArgs e)
    {
        if (_shuttingDown || _config is null || _audio is null || _chromeGate is null)
        {
            return;
        }

        _chromeGate.OnlyWhenChromeRunning = _config.ChromeGateEnabled;
        if (!_chromeGate.AllowUnmute(out var reason))
        {
            _log?.Info($"PTT blocked: {reason}");
            MaybeShowChromeHint(reason ?? "Chrome is not running");
            return;
        }

        _audio.SetMuted(false);
    }

    private void OnPttReleased(object? sender, EventArgs e)
    {
        if (_shuttingDown)
        {
            return;
        }

        _audio?.SetMuted(true);
    }

    private void MaybeShowChromeHint(string message)
    {
        if (_overlay is null || _config is not { ShowOverlay: true })
        {
            return;
        }

        if (DateTime.UtcNow - _lastChromeHintUtc < TimeSpan.FromSeconds(4))
        {
            return;
        }

        _lastChromeHintUtc = DateTime.UtcNow;
        _overlay.ShowHint(message);
    }

    private void OnMuteChanged(object? sender, bool muted)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_tray is not null)
            {
                _tray.IconSource = muted ? _mutedIcon : _liveIcon;
            }

            UpdateTrayTooltip(muted);

            if (_overlay is not null && _config is { ShowOverlay: true })
            {
                if (!_overlay.IsVisible)
                {
                    _overlay.Show();
                }

                _overlay.SetMutedState(muted);
            }
        });
    }

    private void UpdateTrayTooltip(bool muted)
    {
        if (_tray is null || _config is null)
        {
            return;
        }

        var state = muted ? "muted" : "LIVE";
        _tray.ToolTipText = $"MuteMyMike — {state}\nHold {_config.HotkeyDisplay} to talk";
    }

    private void ApplyConfig(AppConfig config)
    {
        _config = config;
        if (_configService is not null && !_configService.Save(config))
        {
            MessageBox.Show(
                "Could not save settings to disk. Check the log in %AppData%\\MuteMyMike.",
                "MuteMyMike",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        if (_chromeGate is not null)
        {
            _chromeGate.OnlyWhenChromeRunning = config.ChromeGateEnabled;
        }

        if (_startup is not null)
        {
            try
            {
                if (_startup.IsEnabled() != config.LaunchAtStartup)
                {
                    _startup.SetEnabled(config.LaunchAtStartup);
                }
            }
            catch (Exception ex)
            {
                _log?.Error("Startup toggle failed", ex);
                MessageBox.Show(
                    $"Could not update startup shortcut:\n{ex.Message}",
                    "MuteMyMike",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                config.LaunchAtStartup = _startup.IsEnabled();
            }
        }

        if (_overlay is not null)
        {
            _overlay.SetCorner(config.OverlayCorner);
            if (config.ShowOverlay)
            {
                if (!_overlay.IsVisible)
                {
                    _overlay.Show();
                }

                _overlay.SetMutedState(_audio?.IsMuted ?? true);
            }
            else
            {
                _overlay.Hide();
            }
        }

        UpdateTrayTooltip(_audio?.IsMuted ?? true);
    }

    private string? TryApplyHotkey(AppConfig draft)
    {
        if (_hotkeys is null)
        {
            return "Hotkey service is not ready.";
        }

        if (!_hotkeys.TryRegister(draft, out var error))
        {
            // Re-apply previous config hotkey.
            if (_config is not null)
            {
                _hotkeys.TryRegister(_config, out _);
            }

            return error;
        }

        return null;
    }

    private void OpenSettings()
    {
        if (_config is null)
        {
            return;
        }

        if (_settings is { IsVisible: true })
        {
            _settings.Activate();
            return;
        }

        _settings = new SettingsWindow(_config, ApplyConfig, TryApplyHotkey);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
    }

    private void TraySettings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void TrayExit_Click(object sender, RoutedEventArgs e) => Shutdown();

    private static BitmapImage LoadIcon(string fileName)
    {
        var uri = new Uri($"pack://application:,,,/Assets/{fileName}", UriKind.Absolute);
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = uri;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shuttingDown = true;
        try
        {
            if (_hotkeys is not null)
            {
                _hotkeys.Pressed -= OnPttPressed;
                _hotkeys.Released -= OnPttReleased;
            }

            if (_audio is not null)
            {
                _audio.MuteChanged -= OnMuteChanged;
            }

            _hotkeys?.Dispose();
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            _audio?.FailClosed();
            _audio?.Dispose();
            _overlay?.Close();
            _tray?.Dispose();
            _log?.Info("=== MuteMyMike stopped ===");
        }
        catch
        {
            // best-effort shutdown
        }
        finally
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
                // ignored
            }

            _mutex?.Dispose();
        }

        base.OnExit(e);
    }
}
