using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using MuteMyMike.Mac.Models;
using MuteMyMike.Mac.Services;

namespace MuteMyMike.Mac.Views;

public partial class SettingsWindow : Window
{
    private readonly AppConfig _config;
    private readonly Action<AppConfig> _onSaved;
    private readonly Func<AppConfig, string?> _tryApplyHotkey;
    private readonly TextBlock _hotkeyDisplay;
    private readonly TextBlock _hotkeyHint;
    private readonly TextBlock _hotkeyError;
    private readonly Border _hotkeyChrome;
    private readonly ToggleSwitch _chromeGateToggle;
    private readonly ToggleSwitch _startupToggle;
    private readonly ToggleSwitch _overlayToggle;
    private readonly ComboBox _cornerCombo;
    private readonly TextBlock _versionText;
    private bool _capturingHotkey;

    // Design-time / XAML tooling
    public SettingsWindow() : this(AppConfig.CreateDefault(), _ => { }, _ => null)
    {
    }

    public SettingsWindow(
        AppConfig config,
        Action<AppConfig> onSaved,
        Func<AppConfig, string?> tryApplyHotkey)
    {
        AvaloniaXamlLoader.Load(this);
        _config = config;
        _onSaved = onSaved;
        _tryApplyHotkey = tryApplyHotkey;

        _hotkeyDisplay = this.FindControl<TextBlock>("HotkeyDisplay")!;
        _hotkeyHint = this.FindControl<TextBlock>("HotkeyHint")!;
        _hotkeyError = this.FindControl<TextBlock>("HotkeyError")!;
        _hotkeyChrome = this.FindControl<Border>("HotkeyChrome")!;
        _chromeGateToggle = this.FindControl<ToggleSwitch>("ChromeGateToggle")!;
        _startupToggle = this.FindControl<ToggleSwitch>("StartupToggle")!;
        _overlayToggle = this.FindControl<ToggleSwitch>("OverlayToggle")!;
        _cornerCombo = this.FindControl<ComboBox>("CornerCombo")!;
        _versionText = this.FindControl<TextBlock>("VersionText")!;

        _hotkeyDisplay.Text = config.HotkeyDisplay;
        _chromeGateToggle.IsChecked = config.ChromeGateEnabled;
        _startupToggle.IsChecked = config.LaunchAtStartup;
        _overlayToggle.IsChecked = config.ShowOverlay;
        _cornerCombo.SelectedIndex = config.OverlayCorner switch
        {
            OverlayCorner.TopLeft => 0,
            OverlayCorner.TopRight => 1,
            OverlayCorner.BottomLeft => 2,
            _ => 3
        };

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        _versionText.Text = $"v{version?.ToString(3) ?? "1.0.0"}  ·  Apple Silicon (osx-arm64)";

        _chromeGateToggle.IsCheckedChanged += (_, _) => Persist();
        _startupToggle.IsCheckedChanged += (_, _) => Persist();
        _overlayToggle.IsCheckedChanged += (_, _) => Persist();
        _cornerCombo.SelectionChanged += (_, _) => Persist();

        _hotkeyChrome.PointerPressed += HotkeyField_PointerPressed;
        KeyDown += OnKeyDown;
        Deactivated += (_, _) => StopCapture();
    }

    private void HotkeyField_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        StartCapture();
        e.Handled = true;
    }

    private void StartCapture()
    {
        _capturingHotkey = true;
        _hotkeyDisplay.IsVisible = false;
        _hotkeyHint.IsVisible = true;
        _hotkeyError.IsVisible = false;
        _hotkeyChrome.BorderBrush = Brushes.Teal;
    }

    private void StopCapture()
    {
        if (!_capturingHotkey)
        {
            return;
        }

        _capturingHotkey = false;
        _hotkeyHint.IsVisible = false;
        _hotkeyDisplay.IsVisible = true;
        _hotkeyChrome.BorderBrush = Brush.Parse("#1E293B");
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
        {
            return;
        }

        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            StopCapture();
            return;
        }

        var parsed = HotkeyParser.FromKeyEvent(e);
        if (parsed is null)
        {
            return;
        }

        var (keyCode, display) = parsed.Value;
        _hotkeyDisplay.Text = display;
        StopCapture();

        var draft = CloneConfig();
        draft.HotkeyKeyCode = keyCode;
        draft.HotkeyDisplay = display;

        var error = _tryApplyHotkey(draft);
        if (error is not null)
        {
            _hotkeyError.Text = error;
            _hotkeyError.IsVisible = true;
            _hotkeyDisplay.Text = _config.HotkeyDisplay;
            return;
        }

        _config.HotkeyKeyCode = keyCode;
        _config.HotkeyDisplay = display;
        Persist();
    }

    private void Persist()
    {
        _config.ChromeGateEnabled = _chromeGateToggle.IsChecked == true;
        _config.LaunchAtStartup = _startupToggle.IsChecked == true;
        _config.ShowOverlay = _overlayToggle.IsChecked == true;
        _config.OverlayCorner = _cornerCombo.SelectedIndex switch
        {
            0 => OverlayCorner.TopLeft,
            1 => OverlayCorner.TopRight,
            2 => OverlayCorner.BottomLeft,
            _ => OverlayCorner.BottomRight
        };
        _onSaved(_config);
    }

    private AppConfig CloneConfig() => new()
    {
        HotkeyKeyCode = _config.HotkeyKeyCode,
        HotkeyDisplay = _config.HotkeyDisplay,
        ChromeGateEnabled = _config.ChromeGateEnabled,
        LaunchAtStartup = _config.LaunchAtStartup,
        ShowOverlay = _config.ShowOverlay,
        OverlayCorner = _config.OverlayCorner
    };

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
