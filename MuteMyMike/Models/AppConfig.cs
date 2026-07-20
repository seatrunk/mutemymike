using System.Windows.Input;

namespace MuteMyMike.Models;

public sealed class AppConfig
{
    public int HotkeyModifiers { get; set; }

    public int HotkeyVirtualKey { get; set; } = 0xA3; // VK_RCONTROL

    public string HotkeyDisplay { get; set; } = "Right Ctrl";

    public bool ChromeGateEnabled { get; set; } = true;

    public bool LaunchAtStartup { get; set; }

    public bool ShowOverlay { get; set; } = true;

    public OverlayCorner OverlayCorner { get; set; } = OverlayCorner.BottomRight;

    public static AppConfig CreateDefault() => new();
}

public enum OverlayCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

public sealed class HotkeyBinding
{
    public int Modifiers { get; init; }

    public int VirtualKey { get; init; }

    public string Display { get; init; } = string.Empty;

    public Key WpfKey { get; init; }
}
