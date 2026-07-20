using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace MuteMyMike.Services;

public sealed class AudioMuteService : IDisposable
{
    private readonly LogService _log;
    private readonly object _gate = new();
    private readonly DeviceNotificationClient _notificationClient;
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _device;
    private bool _desiredMuted = true;
    private bool _notificationsRegistered;
    private bool _disposed;

    public event EventHandler<bool>? MuteChanged;

    public AudioMuteService(LogService log)
    {
        _log = log;
        _notificationClient = new DeviceNotificationClient(this);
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

                try
                {
                    return _device?.AudioEndpointVolume.Mute ?? _desiredMuted;
                }
                catch
                {
                    return _desiredMuted;
                }
            }
        }
    }

    public void Initialize()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            _enumerator = new MMDeviceEnumerator();
            try
            {
                _enumerator.RegisterEndpointNotificationCallback(_notificationClient);
                _notificationsRegistered = true;
            }
            catch (Exception ex)
            {
                _log.Warn($"RegisterEndpointNotificationCallback failed: {ex.Message}");
            }

            BindDefaultDevice();
            ApplyMute(true, force: true);
            _log.Info($"Audio initialized on '{_device?.FriendlyName ?? "none"}' (desired muted)");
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

    private void BindDefaultDevice()
    {
        try
        {
            _device?.Dispose();
            _device = null;

            if (_enumerator is null)
            {
                return;
            }

            _device = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            _log.Info($"Bound capture device: {_device.FriendlyName}");
        }
        catch (Exception ex)
        {
            _log.Error("Failed to bind default capture device", ex);
            try
            {
                _device = _enumerator?.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
                if (_device is not null)
                {
                    _log.Info($"Bound fallback capture device: {_device.FriendlyName}");
                }
            }
            catch (Exception fallbackEx)
            {
                _log.Error("Fallback capture device bind failed", fallbackEx);
            }
        }
    }

    private void ApplyMute(bool muted, bool force)
    {
        if (_disposed)
        {
            return;
        }

        if (!force && _desiredMuted == muted && IsDeviceMuteMatching(muted))
        {
            return;
        }

        _desiredMuted = muted;

        if (_device is null)
        {
            BindDefaultDevice();
        }

        if (_device is null)
        {
            _log.Warn("No capture device available to mute");
            RaiseMuteChanged(muted);
            return;
        }

        if (TryApplyMuteToDevice(muted))
        {
            _log.Info(muted ? "Microphone muted" : "Microphone unmuted (live)");
            RaiseMuteChanged(muted);
            return;
        }

        BindDefaultDevice();
        if (_device is not null && TryApplyMuteToDevice(muted))
        {
            _log.Info(muted ? "Microphone muted (retry)" : "Microphone unmuted (retry)");
            RaiseMuteChanged(muted);
            return;
        }

        var actual = IsDeviceMuteMatching(muted) ? muted : !muted;
        try
        {
            if (_device is not null)
            {
                actual = _device.AudioEndpointVolume.Mute;
            }
        }
        catch
        {
            actual = muted;
        }

        _log.Error($"Mute set failed (desired={muted}, actual={actual})");
        RaiseMuteChanged(actual);

        if (muted)
        {
            TryApplyMuteToDevice(true);
        }
    }

    private bool TryApplyMuteToDevice(bool muted)
    {
        try
        {
            if (_device is null)
            {
                return false;
            }

            _device.AudioEndpointVolume.Mute = muted;
            return IsDeviceMuteMatching(muted);
        }
        catch (Exception ex)
        {
            _log.Error("Failed to set microphone mute state", ex);
            return false;
        }
    }

    private bool IsDeviceMuteMatching(bool muted)
    {
        try
        {
            return _device is not null && _device.AudioEndpointVolume.Mute == muted;
        }
        catch
        {
            return false;
        }
    }

    private void OnDefaultDeviceChanged()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _log.Info("Default capture device changed — rebinding");
            BindDefaultDevice();
            ApplyMute(_desiredMuted, force: true);
        }
    }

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

            try
            {
                if (_device is not null)
                {
                    _device.AudioEndpointVolume.Mute = true;
                }
            }
            catch (Exception ex)
            {
                _log.Error("Fail-closed mute on dispose failed", ex);
            }

            if (_notificationsRegistered && _enumerator is not null)
            {
                try
                {
                    _enumerator.UnregisterEndpointNotificationCallback(_notificationClient);
                }
                catch (Exception ex)
                {
                    _log.Warn($"UnregisterEndpointNotificationCallback failed: {ex.Message}");
                }

                _notificationsRegistered = false;
            }

            _device?.Dispose();
            _device = null;
            _enumerator?.Dispose();
            _enumerator = null;
        }
    }

    private sealed class DeviceNotificationClient : IMMNotificationClient
    {
        private readonly AudioMuteService _owner;

        public DeviceNotificationClient(AudioMuteService owner) => _owner = owner;

        public void OnDefaultDeviceChanged(DataFlow dataFlow, Role deviceRole, string defaultDeviceId)
        {
            if (dataFlow == DataFlow.Capture)
            {
                _owner.OnDefaultDeviceChanged();
            }
        }

        public void OnDeviceAdded(string deviceId) { }

        public void OnDeviceRemoved(string deviceId) { }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }

        public void OnPropertyValueChanged(string deviceId, PropertyKey propertyKey) { }
    }
}
