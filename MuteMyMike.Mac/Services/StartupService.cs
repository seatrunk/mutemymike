using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MuteMyMike.Mac.Services;

public sealed class StartupService
{
    private const string Label = "com.mutemymike.app";
    private readonly LogService _log;

    public StartupService(LogService log) => _log = log;

    private static string PlistPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library",
            "LaunchAgents",
            $"{Label}.plist");

    private static string GuiDomain
    {
        get
        {
            try
            {
                return $"gui/{geteuid()}";
            }
            catch
            {
                return "gui/501";
            }
        }
    }

    public bool IsEnabled() => File.Exists(PlistPath);

    public void SetEnabled(bool enabled)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            throw new PlatformNotSupportedException("LaunchAgents are macOS-only.");
        }

        try
        {
            if (enabled)
            {
                WritePlist();
                // Do not bootstrap here: RunAtLoad would start a second copy
                // immediately and trip the single-instance guard. launchd loads
                // ~/Library/LaunchAgents at the next login, which is what this
                // setting actually promises.
                RunLaunchCtl(allowFail: true, "enable", $"{GuiDomain}/{Label}");
                _log.Info("LaunchAgent created (loads at next login)");
            }
            else
            {
                // bootout would terminate the app when launchd started it.
                // Disabling the label and removing the plist stops future
                // launches without killing the current session.
                RunLaunchCtl(allowFail: true, "disable", $"{GuiDomain}/{Label}");
                if (File.Exists(PlistPath))
                {
                    File.Delete(PlistPath);
                }

                _log.Info("LaunchAgent removed (disabled)");
            }
        }
        catch (Exception ex)
        {
            _log.Error("Failed to update LaunchAgent", ex);
            throw;
        }
    }

    private void WritePlist()
    {
        var exe = Environment.ProcessPath
                   ?? Path.Combine(AppContext.BaseDirectory, "MuteMyMike");
        var dir = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory;

        Directory.CreateDirectory(Path.GetDirectoryName(PlistPath)!);

        var plist = $"""
                     <?xml version="1.0" encoding="UTF-8"?>
                     <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                     <plist version="1.0">
                     <dict>
                       <key>Label</key>
                       <string>{Label}</string>
                       <key>ProgramArguments</key>
                       <array>
                         <string>{EscapeXml(exe)}</string>
                       </array>
                       <key>WorkingDirectory</key>
                       <string>{EscapeXml(dir)}</string>
                       <key>RunAtLoad</key>
                       <true/>
                     </dict>
                     </plist>
                     """;

        File.WriteAllText(PlistPath, plist, Encoding.UTF8);
    }

    private void RunLaunchCtl(bool allowFail, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "/bin/launchctl",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using var process = Process.Start(psi);
            if (process is null)
            {
                return;
            }

            process.WaitForExit(5000);
            if (!allowFail && process.ExitCode != 0)
            {
                var err = process.StandardError.ReadToEnd();
                _log.Warn($"launchctl {args[0]} exited {process.ExitCode}: {err}");
            }
        }
        catch (Exception ex)
        {
            if (!allowFail)
            {
                throw;
            }

            _log.Warn($"launchctl failed: {ex.Message}");
        }
    }

    private static string EscapeXml(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);

    [DllImport("libSystem.dylib")]
    private static extern uint geteuid();
}
