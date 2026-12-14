using System.Text.Json;
namespace TaskEdit;

public class Look
{
    public int Width = 0;            // centre bar width, 0 = fit content
    public int Height = 34;          // bar height (never more than the Windows taskbar height)
    public int IconSize = 24;        // size of app icons
    public int IconGap = 8;          // gap between Start / Search / apps
    public int Radius = 14;          // corner roundness
    public int Padding = 10;
    public int Opacity = 65;         // 0..100
    public string Color = "#14181F";
    public string Effect = "Solid";  // Solid (transparent colour) | Blur | Acrylic
    public int ClipLeft, ClipRight, ClipTop, ClipBottom;
    public bool ShowStart = true, ShowSearch = true, ShowTray = true;
    public bool ShowPinned = true, ShowIndicators = true;
    public string Order = "start,search,tasks";
    public string Align = "Center";  // Start | Center | End (only when Width is fixed)
    public bool ShowClock = false;   // clock off: the user asked for no clock
}

public class AppConfig
{
    public int Ver = 3;
    public bool Enabled = true;
    public bool AutoStart = true;
    public bool RestartExplorerOnExit = true;
    public bool ClockPolicySetByUs = false;
    public bool FixAutoHide = true;   // auto-hide hides the band we customise: switch it off
    public bool ClockRestartDone = false; // the clock policy is applied with one Explorer restart, once
    public string Active = "Wasat";
    public Dictionary<string, Look> Profiles = new() { ["Wasat"] = new Look() };
    [System.Text.Json.Serialization.JsonIgnore] public Look Cur => Profiles.TryGetValue(Active, out var l) ? l : (Profiles[Active] = new Look());

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit");
    static string FilePath => Path.Combine(Dir, "config.json");
    public static AppConfig Load()
    {
        try { if (File.Exists(FilePath)) { var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), new JsonSerializerOptions { IncludeFields = true }); if (c?.Profiles?.Count > 0) { if (c.Ver < 3) { c.Ver = 3; c.Profiles = new() { ["Wasat"] = new Look() }; c.Active = "Wasat"; } return c; } } } catch { }
        return new AppConfig();
    }
    public void Save()
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { IncludeFields = true, WriteIndented = true })); } catch { }
    }
}
