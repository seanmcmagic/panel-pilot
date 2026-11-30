using System.Text.Json;
namespace PanelPilot;

// Optional settings.json next to PanelPilot.exe. Every field may be left out.
// {
//   "inputNames": { "0F": "PC", "54": "Mac mini" },
//   "deskflowExe": "C:\\Program Files\\Deskflow\\deskflow-core.exe",
//   "deskflowConfig": "C:\\path\\to\\Deskflow.conf"
// }
sealed class Settings
{
    public Dictionary<string, string> InputNames { get; set; } = new();
    public string DeskflowExe { get; set; } = @"C:\Program Files\Deskflow\deskflow-core.exe";
    public string DeskflowConfig { get; set; } = "";

    public static Settings Load()
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "settings.json");
            if (File.Exists(path))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new();
        }
        catch { }
        return new();
    }

    public bool DeskflowReady => File.Exists(DeskflowExe) && File.Exists(DeskflowConfig);

    public string NameFor(int code, string fallback) =>
        InputNames.TryGetValue(code.ToString("X2"), out var n) && n.Length > 0 ? n : fallback;
}
