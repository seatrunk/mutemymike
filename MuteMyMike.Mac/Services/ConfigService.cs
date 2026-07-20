using System.IO;
using System.Text.Json;
using MuteMyMike.Mac.Models;

namespace MuteMyMike.Mac.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly LogService _log;

    public ConfigService(LogService log)
    {
        _log = log;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "MuteMyMike");
        Directory.CreateDirectory(dir);
        _configPath = Path.Combine(dir, "config.json");
    }

    public string ConfigPath => _configPath;

    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                var defaults = AppConfig.CreateDefault();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(_configPath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? AppConfig.CreateDefault();
            if (config.HotkeyKeyCode == MacKeyCodes.Unset)
            {
                config.HotkeyKeyCode = MacKeyCodes.RightControl;
                config.HotkeyDisplay = "Right Control";
            }

            return config;
        }
        catch (Exception ex)
        {
            _log.Error("Failed to load config; using defaults", ex);
            return AppConfig.CreateDefault();
        }
    }

    public bool Save(AppConfig config)
    {
        try
        {
            var json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(_configPath, json);
            _log.Info("Config saved");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Failed to save config", ex);
            return false;
        }
    }
}
