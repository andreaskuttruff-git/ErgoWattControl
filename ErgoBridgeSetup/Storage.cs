using System.Text.Json;

namespace ErgoBridgeSetup;

/// <summary>config.json and the log in %APPDATA%\ErgoBridgeSetup.</summary>
internal static class Storage
{
    public static string Folder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ErgoBridgeSetup");

    private static string ConfigFile => Path.Combine(Folder, "config.json");
    private static string LogFile => Path.Combine(Folder, "ErgoBridgeSetup.log");
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The values of the last run; the firmware's defaults if there is none or it can't be read.</summary>
    public static BridgeSettings Load()
    {
        try
        {
            if (File.Exists(ConfigFile) &&
                JsonSerializer.Deserialize<BridgeSettings>(File.ReadAllText(ConfigFile)) is { IsValid: true } s)
                return s;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log($"config.json not readable ({ex.Message}), using defaults");
        }
        return BridgeSettings.Default;
    }

    public static void Save(BridgeSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ConfigFile, JsonSerializer.Serialize(settings, Indented));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"config.json not written: {ex.Message}");
        }
    }

    /// <summary>One line with a time stamp, in English; never throws.</summary>
    public static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
