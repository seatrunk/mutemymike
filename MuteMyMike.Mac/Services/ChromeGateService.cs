using System.Diagnostics;

namespace MuteMyMike.Mac.Services;

public sealed class ChromeGateService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(2);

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

            var running = ProbeChromeRunning();
            _cachedRunning = running;
            _cacheUtc = DateTime.UtcNow;
            return running;
        }
    }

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

    private bool ProbeChromeRunning()
    {
        try
        {
            if (AnyProcess("Google Chrome") || AnyProcess("Chromium") || AnyProcess("chrome"))
            {
                return true;
            }

            // Fallback scan only if named lookups miss (rare naming differences).
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    var name = process.ProcessName;
                    if (name.Contains("Chrome", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("Helper", StringComparison.OrdinalIgnoreCase) &&
                        !name.Contains("Crashpad", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                catch
                {
                    // ignore inaccessible processes
                }
                finally
                {
                    process.Dispose();
                }
            }

            return false;
        }
        catch (Exception ex)
        {
            _log.Warn($"Chrome process check failed: {ex.Message}");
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
