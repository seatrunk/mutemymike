using System.IO;
using System.Text;

namespace MuteMyMike.Services;

public sealed class LogService
{
    private readonly object _gate = new();
    private readonly string _logPath;

    public LogService()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MuteMyMike");
        Directory.CreateDirectory(dir);
        _logPath = Path.Combine(dir, "mutemymike.log");
    }

    public string LogPath => _logPath;

    public void Info(string message) => Write("INFO", message);

    public void Warn(string message) => Write("WARN", message);

    public void Error(string message, Exception? ex = null)
    {
        var detail = ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}";
        Write("ERROR", detail);
    }

    private void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                File.AppendAllText(_logPath, line, Encoding.UTF8);
            }
            catch
            {
                // Swallow logging failures — never break PTT for log I/O.
            }
        }
    }
}
