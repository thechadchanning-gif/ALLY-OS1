using System.Text.Json;

namespace AllyOS.Services;

public class Shortcut
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

public class Settings
{
    public HashSet<string> Favorites { get; set; } = new();
    public HashSet<string> Hidden { get; set; } = new();
    public Dictionary<string, DateTime> LastPlayed { get; set; } = new();
    public Dictionary<string, string> Covers { get; set; } = new();
    public List<Shortcut> CustomGames { get; set; } = new();
    public List<Shortcut> CustomApps { get; set; } = new();
    public string? WelcomeImage { get; set; }
    public string? BackgroundImage { get; set; }
    public bool SetupDone { get; set; }
    public string Theme { get; set; } = "Galeri";
    public bool ShowWelcome { get; set; } = true;
    public bool CheckUpdates { get; set; } = true;
    public bool SwapAB { get; set; }
    public string Stick { get; set; } = "Normal";
    public bool HideTaskbar { get; set; }
    /// <summary>Taskbar state to restore; non-null only while we have changed it.</summary>
    public int? OriginalTaskbarState { get; set; }

    private static string FilePath => System.IO.Path.Combine(Log.Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception ex)
        {
            Log.Error("settings load", ex);
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Error("settings save", ex); }
    }
}
