using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MuteMyMike.Models;
using MuteMyMike.Services;
using Wpf.Ui.Controls;

namespace MuteMyMike.Views;

public partial class SettingsWindow : FluentWindow
{
    private readonly AppConfig _config;
    private readonly Action<AppConfig> _onSaved;
    private readonly Func<AppConfig, string?> _tryApplyHotkey;
    private bool _capturingHotkey;
    private Key? _pendingSoloModifier;

    public SettingsWindow(
        AppConfig config,
        Action<AppConfig> onSaved,
        Func<AppConfig, string?> tryApplyHotkey)
    {
        InitializeComponent();
        _config = config;
        _onSaved = onSaved;
        _tryApplyHotkey = tryApplyHotkey;

        HotkeyDisplay.Text = config.HotkeyDisplay;
        ChromeGateToggle.IsChecked = config.ChromeGateEnabled;
        StartupToggle.IsChecked = config.LaunchAtStartup;
        OverlayToggle.IsChecked = config.ShowOverlay;
        CornerCombo.SelectedIndex = config.OverlayCorner switch
        {
            OverlayCorner.TopLeft => 0,
            OverlayCorner.TopRight => 1,
            OverlayCorner.BottomLeft => 2,
            _ => 3
        };

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"v{version?.ToString(3) ?? "1.0.0"}  ·  Mic mute is system capture endpoint";

        ChromeGateToggle.Checked += (_, _) => Persist();
        ChromeGateToggle.Unchecked += (_, _) => Persist();
        StartupToggle.Checked += (_, _) => Persist();
        StartupToggle.Unchecked += (_, _) => Persist();
        OverlayToggle.Checked += (_, _) => Persist();
        OverlayToggle.Unchecked += (_, _) => Persist();
        CornerCombo.SelectionChanged += (_, _) => Persist();

        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        Deactivated += (_, _) => StopCapture();
    }

    private void HotkeyField_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        StartCapture();
        e.Handled = true;
    }

    private void StartCapture()
    {
        _capturingHotkey = true;
        _pendingSoloModifier = null;
        HotkeyDisplay.Visibility = Visibility.Collapsed;
        HotkeyHint.Visibility = Visibility.Visible;
        HotkeyHint.Text = "Press a key… (Ctrl/Alt/Shift + key for chords)";
        HotkeyError.Visibility = Visibility.Collapsed;
        HotkeyChrome.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2D, 0xD4, 0xBF));
        FlashHotkeyField();
    }

    private void StopCapture()
    {
        if (!_capturingHotkey)
        {
            return;
        }

        _capturingHotkey = false;
        _pendingSoloModifier = null;
        HotkeyHint.Visibility = Visibility.Collapsed;
        HotkeyDisplay.Visibility = Visibility.Visible;
        HotkeyChrome.BorderBrush = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
        {
            return;
        }

        e.Handled = true;

        if (e.Key is Key.Escape)
        {
            StopCapture();
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.None)
        {
            return;
        }

        if (IsSideModifier(key))
        {
            // Defer solo-modifier commit until key-up so chords can form.
            _pendingSoloModifier = key;
            HotkeyHint.Text = $"Holding {HotkeyParser.FormatKey(key)}… add another key or release";
            return;
        }

        // Non-modifier (+ any held modifiers) → chord or bare key.
        _pendingSoloModifier = null;
        var binding = HotkeyParser.FromKeyEvent(e);
        if (binding.VirtualKey == 0)
        {
            return;
        }

        CommitBinding(binding);
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (!_capturingHotkey)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_pendingSoloModifier is null || key != _pendingSoloModifier)
        {
            return;
        }

        e.Handled = true;

        // On KeyUp, Keyboard.Modifiers is already cleared — build a bare-modifier binding.
        var binding = HotkeyParser.FromSoloModifier(key);
        _pendingSoloModifier = null;
        if (binding.VirtualKey != 0)
        {
            CommitBinding(binding);
        }
    }

    private void CommitBinding(HotkeyBinding binding)
    {
        HotkeyDisplay.Text = binding.Display;
        StopCapture();

        var draft = CloneConfig();
        draft.HotkeyModifiers = binding.Modifiers;
        draft.HotkeyVirtualKey = binding.VirtualKey;
        draft.HotkeyDisplay = binding.Display;

        var error = _tryApplyHotkey(draft);
        if (error is not null)
        {
            HotkeyError.Text = error;
            HotkeyError.Visibility = Visibility.Visible;
            HotkeyDisplay.Text = _config.HotkeyDisplay;
            return;
        }

        _config.HotkeyModifiers = binding.Modifiers;
        _config.HotkeyVirtualKey = binding.VirtualKey;
        _config.HotkeyDisplay = binding.Display;
        Persist();
        FlashHotkeyField();
    }

    private static bool IsSideModifier(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private void Persist()
    {
        _config.ChromeGateEnabled = ChromeGateToggle.IsChecked == true;
        _config.LaunchAtStartup = StartupToggle.IsChecked == true;
        _config.ShowOverlay = OverlayToggle.IsChecked == true;
        _config.OverlayCorner = CornerCombo.SelectedIndex switch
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
        HotkeyModifiers = _config.HotkeyModifiers,
        HotkeyVirtualKey = _config.HotkeyVirtualKey,
        HotkeyDisplay = _config.HotkeyDisplay,
        ChromeGateEnabled = _config.ChromeGateEnabled,
        LaunchAtStartup = _config.LaunchAtStartup,
        ShowOverlay = _config.ShowOverlay,
        OverlayCorner = _config.OverlayCorner
    };

    private void FlashHotkeyField()
    {
        var brush = HotkeyChrome.Background as SolidColorBrush ?? new SolidColorBrush(Color.FromRgb(0x0B, 0x12, 0x20));
        HotkeyChrome.Background = brush;
        brush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(Color.FromRgb(0x13, 0x3A, 0x38), Color.FromRgb(0x0B, 0x12, 0x20),
                TimeSpan.FromMilliseconds(320)));
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
