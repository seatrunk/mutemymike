using System.Diagnostics;

namespace MuteMyMike.Services;

public sealed class ChromeGateService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(2);
    private static readonly string[] ProcessNames = ["chrome", "msedge", "chromium"];

    private readonly LogService _log;
    private readonly object _gate = new();
    private bool _onlyChrome = true;
    private bool? _cachedRunning;
    private DateTime _cacheUtc = DateTime.MinValue;

    public ChromeGateService(LogService log) => _log = log;

    public bool OnlyWhenChromeRunning
    {
        get => _onlyChrome;
        set => _onlyChrome = value;
    }

    public bool IsChromeRunning()
    {
        lock (_gate)
        {
            if (_cachedRunning is not null && DateTime.UtcNow - _cacheUtc < CacheTtl)
            {
                return _cachedRunning.Value;
            }

            var running = ProbeBrowserRunning();
            _cachedRunning = running;
            _cacheUtc = DateTime.UtcNow;
            return running;
        }
    }

    /// <summary>
    /// Gate allows unmute when a Chromium browser process exists (Chrome/Edge/Chromium),
    /// not when a Meet call is active. Fail closed on probe errors.
    /// </summary>
    public bool AllowUnmute(out string? blockReason)
    {
        if (!_onlyChrome)
        {
            blockReason = null;
            return true;
        }

        if (IsChromeRunning())
        {
            blockReason = null;
            return true;
        }

        blockReason = "Chrome is not running";
        return false;
    }

    private bool ProbeBrowserRunning()
    {
        try
        {
            foreach (var name in ProcessNames)
            {
                if (AnyProcess(name))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception ex)
        {
            _log.Warn($"Browser process check failed: {ex.Message}");
            return false;
        }
    }

    private static bool AnyProcess(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var p in processes)
            {
                p.Dispose();
            }
        }
    }
}
