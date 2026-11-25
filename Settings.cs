using System.Text.Json;
namespace WasatBar;

public class Look
{
    public int Width = 0;            // 0 = auto (fit content)
    public int Height = 40;
    public int IconGap = 6;          // gap between element groups
    public int Radius = 14;
    public int EdgeMargin = 4;       // distance from screen edge
    public int Padding = 10;
    public int Opacity = 70;         // 0..100
    public string Color = "#14181F";
    public string Effect = "Acrylic"; // Solid | Blur | Acrylic
    public int ClipLeft, ClipRight, ClipTop, ClipBottom;
    public bool ShowStart = true, ShowSearch = true, ShowTray = true;
    public string Order = "start,search,tasks";
    public string Align = "Center";  // Start | Center | End
    public bool SmallIcons = false;
    public bool ClockPill = true;
}

public class AppConfig
{
    public bool Enabled = true;
    public bool AutoStart = true;
    public bool RestartExplorerOnExit = true;
    public string Active = "Wasat";
    public Dictionary<string, Look> Profiles = new() { ["Wasat"] = new Look() };
    [System.Text.Json.Serialization.JsonIgnore] public Look Cur => Profiles.TryGetValue(Active, out var l) ? l : (Profiles[Active] = new Look());

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WasatBar");
    static string FilePath => Path.Combine(Dir, "config.json");
    public static AppConfig Load()
    {
        try { if (File.Exists(FilePath)) { var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), new JsonSerializerOptions { IncludeFields = true }); if (c?.Profiles?.Count > 0) return c; } } catch { }
        return new AppConfig();
    }
    public void Save()
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { IncludeFields = true, WriteIndented = true })); } catch { }
    }
}
