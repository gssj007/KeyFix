using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using KeyFix.Core.Settings;

namespace KeyFix.App.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsService()
    {
        AppDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyFix");
        SettingsPath = Path.Combine(AppDataDirectory, "settings.json");
    }

    public string AppDataDirectory { get; }
    public string SettingsPath { get; }
    public string LogDirectory => Path.Combine(AppDataDirectory, "logs");
    public bool Exists => File.Exists(SettingsPath);
    public string? LastWarning { get; private set; }

    public AppSettings Load()
    {
        LastWarning = null;
        try
        {
            if (!File.Exists(SettingsPath))
                return AppSettings.CreateDefault();

            var json = File.ReadAllText(SettingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (settings is null)
            {
                LastWarning = "فایل تنظیمات خالی یا نامعتبر است؛ تنظیمات پیش‌فرض استفاده شد.";
                return AppSettings.CreateDefault();
            }

            settings.Normalize();
            return settings;
        }
        catch (Exception ex)
        {
            LastWarning = "تنظیمات قابل خواندن نبود؛ نسخه پیش‌فرض استفاده شد.";
            try
            {
                Directory.CreateDirectory(AppDataDirectory);
                var backup = Path.Combine(
                    AppDataDirectory, $"settings.broken-{DateTime.Now:yyyyMMdd-HHmmss}.json");
                if (File.Exists(SettingsPath)) File.Copy(SettingsPath, backup, true);
            }
            catch
            {
                // ignored
            }

            _ = ex;
            return AppSettings.CreateDefault();
        }
    }

    public void Save(AppSettings settings)
    {
        settings.Normalize();
        Directory.CreateDirectory(AppDataDirectory);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
        string temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, SettingsPath, true);
    }
}
