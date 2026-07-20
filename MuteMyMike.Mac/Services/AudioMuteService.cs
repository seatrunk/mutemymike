using System.Runtime.InteropServices;
using MuteMyMike.Mac.Native;

namespace MuteMyMike.Mac.Services;

public sealed class AudioMuteService : IDisposable
{
    private readonly LogService _log;
    private readonly object _gate = new();
    private readonly CoreAudioNative.AudioObjectPropertyListenerProc _deviceListener;
    private uint _deviceId;
    private bool _desiredMuted = true;
    private bool _listenerRegistered;
    private bool _disposed;

    public event EventHandler<bool>? MuteChanged;

    public AudioMuteService(LogService log)
    {
        _log = log;
        _deviceListener = OnDefaultDeviceChanged;
    }

    public bool IsMuted
    {
        get
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return true;
                }

                return TryGetMute(out var muted) ? muted : _desiredMuted;
            }
        }
    }

    public void Initialize()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            RegisterDefaultDeviceListener();
            BindDefaultDevice();
            ApplyMute(true, force: true);
            _log.Info($"Audio initialized on device {_deviceId} (desired muted)");
        }
    }

    public void SetMuted(bool muted)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            ApplyMute(muted, force: false);
        }
    }

    public void FailClosed()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            ApplyMute(true, force: true);
        }
    }

    private void RegisterDefaultDeviceListener()
    {
        if (_listenerRegistered)
        {
            return;
        }

        var address = DefaultInputAddress();
        var status = CoreAudioNative.AudioObjectAddPropertyListener(
            CoreAudioNative.kAudioObjectSystemObject,
            ref address,
            _deviceListener,
            IntPtr.Zero);

        if (status == 0)
        {
            _listenerRegistered = true;
        }
        else
        {
            _log.Warn($"AudioObjectAddPropertyListener failed: {status}");
        }
    }

    private void UnregisterDefaultDeviceListener()
    {
        if (!_listenerRegistered)
        {
            return;
        }

        var address = DefaultInputAddress();
        CoreAudioNative.AudioObjectRemovePropertyListener(
            CoreAudioNative.kAudioObjectSystemObject,
            ref address,
            _deviceListener,
            IntPtr.Zero);
        _listenerRegistered = false;
    }

    private int OnDefaultDeviceChanged(
        uint objectId,
        uint numberAddresses,
        CoreAudioNative.AudioObjectPropertyAddress[] addresses,
        IntPtr clientData)
    {
        // CoreAudio may call from a non-UI thread.
        lock (_gate)
        {
            if (_disposed)
            {
                return 0;
            }

            _log.Info("Default input device changed — rebinding");
            BindDefaultDevice();
            ApplyMute(_desiredMuted, force: true);
        }

        return 0;
    }

    private void BindDefaultDevice()
    {
        var address = DefaultInputAddress();
        uint size = sizeof(uint);
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            var status = CoreAudioNative.AudioObjectGetPropertyData(
                CoreAudioNative.kAudioObjectSystemObject,
                ref address,
                0,
                IntPtr.Zero,
                ref size,
                buffer);

            if (status != 0)
            {
                _log.Error($"AudioObjectGetPropertyData default input failed: {status}");
                _deviceId = 0;
                return;
            }

            _deviceId = (uint)Marshal.ReadInt32(buffer);
            _log.Info($"Bound default input device id={_deviceId}");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private void ApplyMute(bool muted, bool force)
    {
        if (_disposed)
        {
            return;
        }

        if (!force && _desiredMuted == muted && TryGetMute(out var current) && current == muted)
        {
            return;
        }

        _desiredMuted = muted;

        if (_deviceId == 0)
        {
            BindDefaultDevice();
        }

        if (_deviceId == 0)
        {
            _log.Warn("No input device available to mute");
            // Fail closed in UI terms when we wanted mute and have no device.
            RaiseMuteChanged(muted);
            return;
        }

        var ok = TrySetMute(muted);
        if (!ok)
        {
            BindDefaultDevice();
            ok = _deviceId != 0 && TrySetMute(muted);
        }

        if (ok && TryGetMute(out var actual) && actual == muted)
        {
            _log.Info(muted ? "Microphone muted" : "Microphone unmuted (live)");
            RaiseMuteChanged(muted);
            return;
        }

        // Do not claim success. Prefer reporting hardware truth when readable.
        if (TryGetMute(out var hardware))
        {
            _log.Error($"Mute set failed (desired={muted}, actual={hardware})");
            RaiseMuteChanged(hardware);
        }
        else
        {
            _log.Error($"Mute set failed (desired={muted}, actual unknown)");
            // Optimistic only for unmute failures; for mute failures keep showing muted desired.
            RaiseMuteChanged(muted);
        }

        // Keep retrying mute if that was the intent.
        if (muted)
        {
            TrySetMute(true);
        }
    }

    private bool TryGetMute(out bool muted)
    {
        muted = _desiredMuted;
        if (_deviceId == 0)
        {
            return false;
        }

        var address = MuteAddress();
        if (CoreAudioNative.AudioObjectHasProperty(_deviceId, ref address) == 0)
        {
            return false;
        }

        uint size = sizeof(uint);
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            var status = CoreAudioNative.AudioObjectGetPropertyData(
                _deviceId, ref address, 0, IntPtr.Zero, ref size, buffer);
            if (status != 0)
            {
                return false;
            }

            muted = Marshal.ReadInt32(buffer) != 0;
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private bool TrySetMute(bool muted)
    {
        if (_deviceId == 0)
        {
            return false;
        }

        var address = MuteAddress();
        if (CoreAudioNative.AudioObjectHasProperty(_deviceId, ref address) == 0)
        {
            _log.Warn("Input device does not support mute property");
            return false;
        }

        uint value = muted ? 1u : 0u;
        var buffer = Marshal.AllocHGlobal(sizeof(uint));
        try
        {
            Marshal.WriteInt32(buffer, (int)value);
            var status = CoreAudioNative.AudioObjectSetPropertyData(
                _deviceId,
                ref address,
                0,
                IntPtr.Zero,
                sizeof(uint),
                buffer);

            if (status != 0)
            {
                _log.Error($"Failed to set mute={muted}: {status}");
                return false;
            }

            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static CoreAudioNative.AudioObjectPropertyAddress DefaultInputAddress() => new()
    {
        Selector = CoreAudioNative.kAudioHardwarePropertyDefaultInputDevice,
        Scope = CoreAudioNative.kAudioObjectPropertyScopeGlobal,
        Element = CoreAudioNative.kAudioObjectPropertyElementMain
    };

    private static CoreAudioNative.AudioObjectPropertyAddress MuteAddress() => new()
    {
        Selector = CoreAudioNative.kAudioDevicePropertyMute,
        Scope = CoreAudioNative.kAudioObjectPropertyScopeInput,
        Element = CoreAudioNative.kAudioObjectPropertyElementMain
    };

    private void RaiseMuteChanged(bool muted)
    {
        try
        {
            MuteChanged?.Invoke(this, muted);
        }
        catch (Exception ex)
        {
            _log.Error("MuteChanged handler failed", ex);
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(AudioMuteService));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            UnregisterDefaultDeviceListener();
            TrySetMute(true);
            _deviceId = 0;
        }
    }
}
