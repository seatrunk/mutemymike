using Avalonia.Input;
using MuteMyMike.Mac.Models;

namespace MuteMyMike.Mac.Services;

public static class HotkeyParser
{
    public static (ushort KeyCode, string Display)? FromKeyEvent(KeyEventArgs e)
    {
        var key = e.Key;
        return key switch
        {
            Key.LeftShift => (MacKeyCodes.LeftShift, "Left Shift"),
            Key.RightShift => (MacKeyCodes.RightShift, "Right Shift"),
            Key.LeftAlt => (MacKeyCodes.LeftOption, "Left Option"),
            Key.RightAlt => (MacKeyCodes.RightOption, "Right Option"),
            Key.LeftCtrl => (MacKeyCodes.LeftControl, "Left Control"),
            Key.RightCtrl => (MacKeyCodes.RightControl, "Right Control"),
            Key.LWin => (MacKeyCodes.LeftCommand, "Left Command"),
            Key.RWin => (MacKeyCodes.RightCommand, "Right Command"),
            Key.Space => (MacKeyCodes.Space, "Space"),
            _ when TryPhysicalKeyCode(key, out var code, out var display) => (code, display),
            _ => null
        };
    }

    private static bool TryPhysicalKeyCode(Key key, out ushort code, out string display)
    {
        // Avalonia Key enum values often align with Windows VK; for letter keys map A-Z.
        if (key is >= Key.A and <= Key.Z)
        {
            // ANSI letter keycodes on macOS: A=0, S=1, D=2... not sequential by letter.
            // Prefer remapping via known table for common PTT keys only.
            code = 0;
            display = key.ToString();
            var map = LetterKeyCodes;
            if (map.TryGetValue(key, out code))
            {
                display = key.ToString();
                return true;
            }

            return false;
        }

        if (key is >= Key.F1 and <= Key.F12)
        {
            // F1=122, F2=120, F3=99... non-linear; table:
            ushort[] fKeys =
            [
                122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111
            ];
            var index = key - Key.F1;
            code = fKeys[index];
            display = key.ToString();
            return true;
        }

        code = 0;
        display = string.Empty;
        return false;
    }

    private static readonly Dictionary<Key, ushort> LetterKeyCodes = new()
    {
        [Key.A] = 0,
        [Key.S] = 1,
        [Key.D] = 2,
        [Key.F] = 3,
        [Key.H] = 4,
        [Key.G] = 5,
        [Key.Z] = 6,
        [Key.X] = 7,
        [Key.C] = 8,
        [Key.V] = 9,
        [Key.B] = 11,
        [Key.Q] = 12,
        [Key.W] = 13,
        [Key.E] = 14,
        [Key.R] = 15,
        [Key.Y] = 16,
        [Key.T] = 17,
        [Key.O] = 31,
        [Key.U] = 32,
        [Key.I] = 34,
        [Key.P] = 35,
        [Key.L] = 37,
        [Key.J] = 38,
        [Key.K] = 40,
        [Key.N] = 45,
        [Key.M] = 46
    };
}
