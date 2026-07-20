using Avalonia.Threading;
using MuteMyMike.Mac.Models;
using MuteMyMike.Mac.Native;

namespace MuteMyMike.Mac.Services;

public sealed class HotkeyService : IDisposable
{
    private readonly LogService _log;
    private readonly CgEventNative.CGEventTapCallBack _callback;
    private IntPtr _tap;
    private IntPtr _runLoopSource;
    private IntPtr _commonModes;
    private ushort _keyCode;
    private bool _isHeld;
    private bool _armed;
    private bool _disposed;

    public event EventHandler? Pressed;
    public event EventHandler? Released;

    public HotkeyService(LogService log)
    {
        _log = log;
        _callback = OnEvent;
    }

    public bool IsRegistered => _armed && _tap != IntPtr.Zero;

    public string? LastError { get; private set; }

    public void Initialize() => EnsureAccessibilityPrompt();

    public bool TryRegister(ushort keyCode, out string? error)
    {
        error = null;
        LastError = null;
        Unregister();

        if (keyCode == MacKeyCodes.Unset)
        {
            error = "No hotkey selected.";
            LastError = error;
            return false;
        }

        _keyCode = keyCode;
        _commonModes = CgEventNative.GetCommonModes();
        if (_commonModes == IntPtr.Zero)
        {
            error = "Could not resolve CFRunLoop common modes.";
            LastError = error;
            return false;
        }

        var mask =
            CgEventNative.EventMaskBit(CgEventNative.kCGEventKeyDown) |
            CgEventNative.EventMaskBit(CgEventNative.kCGEventKeyUp) |
            CgEventNative.EventMaskBit(CgEventNative.kCGEventFlagsChanged);

        _tap = CgEventNative.CGEventTapCreate(
            CgEventNative.kCGSessionEventTap,
            CgEventNative.kCGHeadInsertEventTap,
            CgEventNative.kCGEventTapOptionDefault,
            mask,
            _callback,
            IntPtr.Zero);

        if (_tap == IntPtr.Zero)
        {
            error = "Could not create keyboard event tap. Grant Accessibility permission in System Settings → Privacy & Security → Accessibility.";
            LastError = error;
            _log.Warn(error);
            EnsureAccessibilityPrompt();
            return false;
        }

        _runLoopSource = CgEventNative.CFMachPortCreateRunLoopSource(IntPtr.Zero, _tap, 0);
        if (_runLoopSource == IntPtr.Zero)
        {
            error = "Could not create run loop source for event tap.";
            LastError = error;
            CgEventNative.CFRelease(_tap);
            _tap = IntPtr.Zero;
            return false;
        }

        CgEventNative.CFRunLoopAddSource(CgEventNative.CFRunLoopGetMain(), _runLoopSource, _commonModes);
        CgEventNative.CGEventTapEnable(_tap, true);
        _armed = true;
        _log.Info($"PTT event tap armed: keyCode={keyCode}");
        return true;
    }

    public bool TryRegister(AppConfig config, out string? error) =>
        TryRegister(config.HotkeyKeyCode, out error);

    public void Unregister()
    {
        _armed = false;

        if (_isHeld)
        {
            _isHeld = false;
            RaiseReleased();
        }

        if (_runLoopSource != IntPtr.Zero)
        {
            if (_commonModes != IntPtr.Zero)
            {
                CgEventNative.CFRunLoopRemoveSource(
                    CgEventNative.CFRunLoopGetMain(),
                    _runLoopSource,
                    _commonModes);
            }

            CgEventNative.CFRelease(_runLoopSource);
            _runLoopSource = IntPtr.Zero;
        }

        if (_tap != IntPtr.Zero)
        {
            CgEventNative.CGEventTapEnable(_tap, false);
            CgEventNative.CFRelease(_tap);
            _tap = IntPtr.Zero;
        }
    }

    private IntPtr OnEvent(IntPtr proxy, uint type, IntPtr eventRef, IntPtr userInfo)
    {
        if (!_armed || eventRef == IntPtr.Zero)
        {
            return eventRef;
        }

        if (type is 0xFFFFFFFE or 0xFFFFFFFF)
        {
            if (_tap != IntPtr.Zero)
            {
                CgEventNative.CGEventTapEnable(_tap, true);
            }

            return eventRef;
        }

        var keyCode = (ushort)CgEventNative.CGEventGetIntegerValueField(
            eventRef,
            CgEventNative.kCGKeyboardEventKeycode);

        if (type == CgEventNative.kCGEventFlagsChanged)
        {
            if (!IsModifierKeyCode(_keyCode) || keyCode != _keyCode)
            {
                return eventRef;
            }

            var flags = CgEventNative.CGEventGetFlags(eventRef);
            var down = IsModifierDown(flags, _keyCode);
            if (down && !_isHeld)
            {
                _isHeld = true;
                RaisePressed();
            }
            else if (!down && _isHeld)
            {
                _isHeld = false;
                RaiseReleased();
            }

            return eventRef;
        }

        if (keyCode != _keyCode)
        {
            return eventRef;
        }

        if (type == CgEventNative.kCGEventKeyDown && !_isHeld)
        {
            _isHeld = true;
            RaisePressed();
        }
        else if (type == CgEventNative.kCGEventKeyUp && _isHeld)
        {
            _isHeld = false;
            RaiseReleased();
        }

        return eventRef;
    }

    private static bool IsModifierKeyCode(ushort keyCode) =>
        keyCode is MacKeyCodes.LeftShift or MacKeyCodes.RightShift
            or MacKeyCodes.LeftOption or MacKeyCodes.RightOption
            or MacKeyCodes.LeftControl or MacKeyCodes.RightControl
            or MacKeyCodes.LeftCommand or MacKeyCodes.RightCommand;

    private static bool IsModifierDown(ulong flags, ushort keyCode) => keyCode switch
    {
        MacKeyCodes.LeftControl => (flags & CgEventNative.NX_DEVICELCTLKEYMASK) != 0,
        MacKeyCodes.RightControl => (flags & CgEventNative.NX_DEVICERCTLKEYMASK) != 0,
        MacKeyCodes.LeftShift => (flags & CgEventNative.NX_DEVICELSHIFTKEYMASK) != 0,
        MacKeyCodes.RightShift => (flags & CgEventNative.NX_DEVICERSHIFTKEYMASK) != 0,
        MacKeyCodes.LeftCommand => (flags & CgEventNative.NX_DEVICELCMDKEYMASK) != 0,
        MacKeyCodes.RightCommand => (flags & CgEventNative.NX_DEVICERCMDKEYMASK) != 0,
        MacKeyCodes.LeftOption => (flags & CgEventNative.NX_DEVICELALTKEYMASK) != 0,
        MacKeyCodes.RightOption => (flags & CgEventNative.NX_DEVICERALTKEYMASK) != 0,
        _ => false
    };

    private void RaisePressed()
    {
        // Never do disk I/O on the event-tap thread.
        Dispatcher.UIThread.Post(() =>
        {
            _log.Info("PTT pressed");
            Pressed?.Invoke(this, EventArgs.Empty);
        });
    }

    private void RaiseReleased()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _log.Info("PTT released");
            Released?.Invoke(this, EventArgs.Empty);
        });
    }

    private void EnsureAccessibilityPrompt()
    {
        try
        {
            if (CgEventNative.kAXTrustedCheckOptionPrompt == IntPtr.Zero ||
                CgEventNative.kCFBooleanTrue == IntPtr.Zero ||
                CgEventNative.kCFTypeDictionaryKeyCallBacks == IntPtr.Zero ||
                CgEventNative.kCFTypeDictionaryValueCallBacks == IntPtr.Zero)
            {
                _log.Warn("Accessibility prompt symbols unavailable");
                return;
            }

            var keys = new[] { CgEventNative.kAXTrustedCheckOptionPrompt };
            var values = new[] { CgEventNative.kCFBooleanTrue };
            var options = CgEventNative.CFDictionaryCreate(
                IntPtr.Zero,
                keys,
                values,
                1,
                CgEventNative.kCFTypeDictionaryKeyCallBacks,
                CgEventNative.kCFTypeDictionaryValueCallBacks);

            if (options != IntPtr.Zero)
            {
                CgEventNative.AXIsProcessTrustedWithOptions(options);
                CgEventNative.CFRelease(options);
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"Accessibility prompt failed: {ex.Message}");
        }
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
}
