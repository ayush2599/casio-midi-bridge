using System.Text.Json;
using System.Reflection;

namespace CasioMidiBridge;

internal static class AppPaths
{
    public static string Version => typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "1.0.0";
    public static string DataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CasioMidiBridge");
    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string StatusPath => Path.Combine(DataDirectory, "bridge-status.json");
    public static string DefaultRecordings => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Casio MIDI Bridge", "Recordings");
    public static void Prepare() => Directory.CreateDirectory(DataDirectory);
}

internal sealed class AppSettings
{
    public string RecordingsDirectory { get; set; } = AppPaths.DefaultRecordings;
    public bool UseFlats
    {
        get; set;
    }
    public int ExportBpm { get; set; } = 120;
    public static AppSettings Load()
    {
        try
        {
            var value = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsPath)) ?? new();
            if (string.IsNullOrWhiteSpace(value.RecordingsDirectory) || !Path.IsPathFullyQualified(value.RecordingsDirectory))
                value.RecordingsDirectory = AppPaths.DefaultRecordings;
            value.ExportBpm = Math.Clamp(value.ExportBpm, 20, 300);
            return value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    public void Save()
    {
        AppPaths.Prepare();
        string temporary = AppPaths.SettingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, AppPaths.SettingsPath, true);
    }
}
