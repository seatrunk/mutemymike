using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using MuteMyMike.Mac.Models;
using MuteMyMike.Mac.Native;
using MuteMyMike.Mac.Services;
using MuteMyMike.Mac.Views;

namespace MuteMyMike.Mac;

public partial class App : Application
{
    private LogService? _log;
    private ConfigService? _configService;
    private AudioMuteService? _audio;
    private HotkeyService? _hotkeys;
    private ChromeGateService? _chromeGate;
    private StartupService? _startup;
    private AppConfig? _config;
    private StatusOverlay? _overlay;
    private SettingsWindow? _settings;
    private TrayIcon? _tray;
    private NativeMenuItem? _settingsItem;
    private NativeMenuItem? _quitItem;
    private WindowIcon? _mutedIcon;
    private WindowIcon? _liveIcon;
    private DispatcherTimer? _hotkeyRetryTimer;
    private DateTime _lastChromeHintUtc = DateTime.MinValue;
    private volatile bool _shuttingDown;
    private static Mutex? _mutex;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _mutex = new Mutex(true, "MuteMyMike.Mac.SingleInstance.v1", out var createdNew);
            if (!createdNew)
            {
                // Keep this instance alive until the dialog is dismissed; calling
                // Shutdown() here would close the message before it is visible.
                ShowAlreadyRunningDialog(desktop);
                return;
            }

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

            Dispatcher.UIThread.UnhandledException += (_, args) =>
            {
                _log?.Error("Unhandled UI exception", args.Exception);
                _audio?.FailClosed();
                args.Handled = true;
                _shuttingDown = true;
                desktop.Shutdown();
            };

            desktop.Exit += (_, _) => Cleanup();

            try
            {
                Bootstrap(desktop);
            }
            catch (Exception ex)
            {
                _log?.Error("Startup failed", ex);
                _audio?.FailClosed();
                desktop.Shutdown();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Bootstrap(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _log = new LogService();
        _log.Info("=== MuteMyMike (macOS) starting ===");

        _configService = new ConfigService(_log);
        _config = _configService.Load();
        _chromeGate = new ChromeGateService(_log) { OnlyWhenChromeRunning = _config.ChromeGateEnabled };
        _startup = new StartupService(_log);

        // Refresh the LaunchAgent on every startup while it is enabled so a
        // moved/renamed .app does not keep launching the old path. When it is
        // disabled, remove any plist left behind.
        if (_config.LaunchAtStartup || _startup.IsEnabled())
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

        _mutedIcon = LoadIcon("muted.png");
        _liveIcon = LoadIcon("live.png");

        _settingsItem = new NativeMenuItem("Settings…");
        _settingsItem.Click += (_, _) => OpenSettings();
        _quitItem = new NativeMenuItem("Quit MuteMyMike");
        _quitItem.Click += (_, _) => desktop.Shutdown();

        var menu = new NativeMenu();
        menu.Add(_settingsItem);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(_quitItem);

        _tray = new TrayIcon
        {
            ToolTipText = "MuteMyMike — muted",
            Icon = _mutedIcon,
            IsVisible = true,
            Menu = menu
        };
        _tray.Clicked += (_, _) => OpenSettings();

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
            _log.Warn($"Initial PTT registration failed: {hotkeyError}");
            var accessibilityTrusted = CgEventNative.IsAccessibilityTrusted();
            _overlay.ShowHint(accessibilityTrusted ? "Hotkey unavailable" : "Allow Accessibility");
            Dispatcher.UIThread.Post(OpenSettings);
            if (!accessibilityTrusted)
            {
                StartHotkeyRetryTimer();
            }
        }

        UpdateTrayTooltip(muted: true);
        _log.Info("Ready (osx-arm64)");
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
        if (_shuttingDown || _overlay is null || _config is not { ShowOverlay: true })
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
        if (_shuttingDown)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_shuttingDown)
            {
                return;
            }

            if (_tray is not null)
            {
                _tray.Icon = muted ? _mutedIcon : _liveIcon;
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
            ShowMessage("MuteMyMike", "Could not save settings to disk. Check logs in Application Support.");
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
                config.LaunchAtStartup = _startup.IsEnabled();
                ShowMessage("MuteMyMike", $"Could not update login item:\n{ex.Message}");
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
            if (_config is not null)
            {
                _hotkeys.TryRegister(_config, out _);
            }

            // Permission may simply not be granted yet. Keep watching for the
            // TCC grant instead of requiring an app restart.
            if (!CgEventNative.IsAccessibilityTrusted())
            {
                StartHotkeyRetryTimer();
            }

            return error;
        }

        StopHotkeyRetryTimer();
        return null;
    }

    private void StartHotkeyRetryTimer()
    {
        if (_hotkeyRetryTimer is not null)
        {
            return;
        }

        _hotkeyRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _hotkeyRetryTimer.Tick += (_, _) => RetryHotkey();
        _hotkeyRetryTimer.Start();
    }

    private void RetryHotkey()
    {
        if (_shuttingDown || _hotkeys is null || _config is null)
        {
            StopHotkeyRetryTimer();
            return;
        }

        if (_hotkeys.IsRegistered)
        {
            StopHotkeyRetryTimer();
            return;
        }

        // Do not create (and re-prompt with) an event tap on every tick while
        // the user is still in System Settings. Poll the TCC state instead.
        if (!CgEventNative.IsAccessibilityTrusted())
        {
            return;
        }

        if (_hotkeys.TryRegister(_config, out var error))
        {
            _log?.Info("PTT event tap armed after Accessibility grant");
            StopHotkeyRetryTimer();
            if (_overlay is not null && _config.ShowOverlay)
            {
                _overlay.ShowHint("Push-to-talk ready");
            }
        }
        else
        {
            // Trust is granted but the tap still failed (for example an invalid
            // key or a rotated TCC grant). Stop polling instead of retrying and
            // logging every two seconds; the user can re-apply the hotkey.
            _log?.Warn($"PTT registration retry failed: {error}");
            StopHotkeyRetryTimer();
        }
    }

    private void StopHotkeyRetryTimer()
    {
        _hotkeyRetryTimer?.Stop();
        _hotkeyRetryTimer = null;
    }

    private void OpenSettings()
    {
        if (_shuttingDown || _config is null)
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

    private static WindowIcon LoadIcon(string fileName)
    {
        var uri = new Uri($"avares://MuteMyMike/Assets/{fileName}");
        using var stream = AssetLoader.Open(uri);
        return new WindowIcon(stream);
    }

    private void Cleanup()
    {
        _shuttingDown = true;
        StopHotkeyRetryTimer();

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

            // Drain any queued PTT posts before fail-closed.
            try
            {
                Dispatcher.UIThread.RunJobs();
            }
            catch
            {
                // older/newer Avalonia differences
            }

            _audio?.FailClosed();
            _audio?.Dispose();
            _overlay?.Close();
            _tray?.Dispose();
            _log?.Info("=== MuteMyMike (macOS) stopped ===");
        }
        catch
        {
            // best-effort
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
    }

    private static void ShowAlreadyRunningDialog(IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            var window = BuildMessageWindow(
                "MuteMyMike",
                "MuteMyMike is already running.\nCheck the menu bar.");
            // This instance has no tray, so shutting down with the dialog would
            // make the window flash and disappear. Close the process only after
            // the user dismisses it.
            window.Closed += (_, _) => desktop.Shutdown();
            window.Show();
        }
        catch
        {
            desktop.Shutdown();
        }
    }

    private static void ShowMessage(string title, string message)
    {
        try
        {
            BuildMessageWindow(title, message).Show();
        }
        catch
        {
            // ignored — tray-only environments
        }
    }

    private static Window BuildMessageWindow(string title, string message)
    {
        var ok = new Button
        {
            Content = "OK",
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0),
            MinWidth = 80
        };

        var window = new Window
        {
            Title = title,
            Width = 380,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
                {
                    new TextBlock
                    {
                        Text = message,
                        TextWrapping = TextWrapping.Wrap
                    },
                    ok
                }
            }
        };

        ok.Click += (_, _) => window.Close();
        return window;
    }
}
