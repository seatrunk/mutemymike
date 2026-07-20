namespace MuteMyMike.Mac.Models;

public sealed class AppConfig
{
    /// <summary>macOS CGKeyCode (e.g. 62 = Right Control).</summary>
    public ushort HotkeyKeyCode { get; set; } = MacKeyCodes.RightControl;

    public string HotkeyDisplay { get; set; } = "Right Control";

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

public static class MacKeyCodes
{
    /// <summary>Sentinel for "no hotkey configured" (0 is a valid CGKeyCode: A).</summary>
    public const ushort Unset = 0xFFFF;

    public const ushort LeftShift = 56;
    public const ushort RightShift = 60;
    public const ushort LeftOption = 58;
    public const ushort RightOption = 61;
    public const ushort LeftControl = 59;
    public const ushort RightControl = 62;
    public const ushort LeftCommand = 55;
    public const ushort RightCommand = 54;
    public const ushort Space = 49;
}
