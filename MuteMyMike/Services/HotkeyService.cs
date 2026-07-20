using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using MuteMyMike.Models;
using MuteMyMike.Native;

namespace MuteMyMike.Services;

/// <summary>
/// Push-to-talk hold detection via a low-level keyboard hook.
/// RegisterHotKey cannot reliably deliver bare modifiers (Right Ctrl / Right Shift).
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int LlKhfExtended = 0x01;

    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;

    private readonly LogService _log;
    private readonly Dispatcher _dispatcher;
    private readonly LowLevelKeyboardProc _hookProc;

    private IntPtr _hookId = IntPtr.Zero;
    private int _modifiers;
    private int _virtualKey;
    private bool _isHeld;
    private bool _armed;
    private bool _disposed;

    public event EventHandler? Pressed;
    public event EventHandler? Released;

    public HotkeyService(LogService log)
    {
        _log = log;
        _dispatcher = Application.Current.Dispatcher;
        // Keep delegate alive for the native callback.
        _hookProc = HookCallback;
    }

    public bool IsRegistered => _armed && _hookId != IntPtr.Zero;

    public string? LastError { get; private set; }

    public void Initialize()
    {
        // Hook is installed when a binding is registered.
    }

    public bool TryRegister(int modifiers, int virtualKey, out string? error)
    {
        error = null;
        LastError = null;

        if (virtualKey == 0)
        {
            error = "No hotkey selected.";
            LastError = error;
            return false;
        }

        Unregister();

        _modifiers = modifiers;
        _virtualKey = virtualKey;

        try
        {
            // WH_KEYBOARD_LL: module handle of this process. GetModuleHandle(null) is
            // reliable for both framework-dependent and single-file publishes.
            _hookId = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(IntPtr.Zero), 0);

            if (_hookId == IntPtr.Zero)
            {
                var code = Marshal.GetLastWin32Error();
                error = $"Could not install keyboard hook (Win32 error {code}).";
                LastError = error;
                _log.Warn(error);
                return false;
            }

            _armed = true;
            _log.Info($"PTT hook armed: mods=0x{modifiers:X} vk=0x{virtualKey:X}");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            LastError = error;
            _log.Error("Failed to arm PTT hook", ex);
            return false;
        }
    }

    public bool TryRegister(AppConfig config, out string? error) =>
        TryRegister(config.HotkeyModifiers, config.HotkeyVirtualKey, out error);

    public void Unregister()
    {
        _armed = false;

        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }

        if (_isHeld)
        {
            _isHeld = false;
            RaiseReleased();
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _armed)
        {
            var msg = wParam.ToInt32();
            var isDown = msg is WmKeyDown or WmSysKeyDown;
            var isUp = msg is WmKeyUp or WmSysKeyUp;

            if (isDown || isUp)
            {
                var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
                if (MatchesBinding(info))
                {
                    if (isDown && !_isHeld)
                    {
                        // For chord bindings, require modifiers at press time.
                        if (ModifiersSatisfied())
                        {
                            _isHeld = true;
                            RaisePressed();
                        }
                    }
                    else if (isUp && _isHeld)
                    {
                        _isHeld = false;
                        RaiseReleased();
                    }
                }
                else if (isUp && _isHeld && _modifiers != 0 && !ModifiersSatisfied())
                {
                    // Chord broken (e.g. Ctrl released while holding Ctrl+M).
                    _isHeld = false;
                    RaiseReleased();
                }
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private bool MatchesBinding(KbdLlHookStruct info)
    {
        var vk = unchecked((int)info.VkCode);
        var scan = info.ScanCode;
        var extended = (info.Flags & LlKhfExtended) != 0;

        if (vk == _virtualKey)
        {
            return true;
        }

        // Windows often reports generic VK_SHIFT/CONTROL/MENU; map to L/R.
        return _virtualKey switch
        {
            NativeMethods.VkLShift => vk == VkShift && scan == 0x2A,
            NativeMethods.VkRShift => vk == VkShift && scan == 0x36,
            NativeMethods.VkLControl => vk == VkControl && !extended,
            NativeMethods.VkRControl => vk == VkControl && extended,
            NativeMethods.VkLMenu => vk == VkMenu && !extended,
            NativeMethods.VkRMenu => vk == VkMenu && extended,
            _ => false
        };
    }

    private bool ModifiersSatisfied()
    {
        if (_modifiers == 0)
        {
            return true;
        }

        if ((_modifiers & (int)NativeMethods.ModControl) != 0 &&
            !IsDown(VkControl) && !IsDown(NativeMethods.VkLControl) && !IsDown(NativeMethods.VkRControl))
        {
            return false;
        }

        if ((_modifiers & (int)NativeMethods.ModAlt) != 0 &&
            !IsDown(VkMenu) && !IsDown(NativeMethods.VkLMenu) && !IsDown(NativeMethods.VkRMenu))
        {
            return false;
        }

        if ((_modifiers & (int)NativeMethods.ModShift) != 0 &&
            !IsDown(VkShift) && !IsDown(NativeMethods.VkLShift) && !IsDown(NativeMethods.VkRShift))
        {
            return false;
        }

        if ((_modifiers & (int)NativeMethods.ModWin) != 0 &&
            !IsDown(NativeMethods.VkLWin) && !IsDown(NativeMethods.VkRWin))
        {
            return false;
        }

        return true;
    }

    private static bool IsDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;

    private void RaisePressed()
    {
        // Never do disk I/O on the LL-hook thread.
        _dispatcher.BeginInvoke(() =>
        {
            _log.Info("PTT pressed");
            Pressed?.Invoke(this, EventArgs.Empty);
        });
    }

    private void RaiseReleased()
    {
        _dispatcher.BeginInvoke(() =>
        {
            _log.Info("PTT released");
            Released?.Invoke(this, EventArgs.Empty);
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unregister();
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public int Flags;
        public uint Time;
        public IntPtr DwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetModuleHandle(IntPtr lpModuleName);
}
