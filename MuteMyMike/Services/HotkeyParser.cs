using System.Text;
using System.Windows.Input;
using MuteMyMike.Models;
using MuteMyMike.Native;

namespace MuteMyMike.Services;

public static class HotkeyParser
{
    public static HotkeyBinding FromSoloModifier(Key key) => new()
    {
        Modifiers = 0,
        VirtualKey = KeyToVirtualKey(key),
        WpfKey = key,
        Display = FormatKey(key)
    };

    public static HotkeyBinding FromKeyEvent(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Prefer distinct left/right modifiers when they are the primary key.
        if (IsModifierKey(key))
        {
            return FromSoloModifier(key);
        }

        var mods = 0;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= (int)NativeMethods.ModControl;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= (int)NativeMethods.ModAlt;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= (int)NativeMethods.ModShift;
        if ((Keyboard.Modifiers & ModifierKeys.Windows) != 0) mods |= (int)NativeMethods.ModWin;

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        var display = FormatCombo(mods, key);

        return new HotkeyBinding
        {
            Modifiers = mods,
            VirtualKey = virtualKey,
            WpfKey = key,
            Display = display
        };
    }

    public static string FormatCombo(int modifiers, Key key)
    {
        var sb = new StringBuilder();
        if ((modifiers & (int)NativeMethods.ModControl) != 0) sb.Append("Ctrl+");
        if ((modifiers & (int)NativeMethods.ModAlt) != 0) sb.Append("Alt+");
        if ((modifiers & (int)NativeMethods.ModShift) != 0) sb.Append("Shift+");
        if ((modifiers & (int)NativeMethods.ModWin) != 0) sb.Append("Win+");
        sb.Append(FormatKey(key));
        return sb.ToString();
    }

    public static string FormatKey(Key key) => key switch
    {
        Key.LeftCtrl => "Left Ctrl",
        Key.RightCtrl => "Right Ctrl",
        Key.LeftAlt => "Left Alt",
        Key.RightAlt => "Right Alt",
        Key.LeftShift => "Left Shift",
        Key.RightShift => "Right Shift",
        Key.LWin => "Left Win",
        Key.RWin => "Right Win",
        Key.Space => "Space",
        _ => key.ToString()
    };

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static int KeyToVirtualKey(Key key) => key switch
    {
        Key.LeftCtrl => NativeMethods.VkLControl,
        Key.RightCtrl => NativeMethods.VkRControl,
        Key.LeftAlt => NativeMethods.VkLMenu,
        Key.RightAlt => NativeMethods.VkRMenu,
        Key.LeftShift => NativeMethods.VkLShift,
        Key.RightShift => NativeMethods.VkRShift,
        Key.LWin => NativeMethods.VkLWin,
        Key.RWin => NativeMethods.VkRWin,
        _ => KeyInterop.VirtualKeyFromKey(key)
    };
}
