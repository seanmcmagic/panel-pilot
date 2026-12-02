using System.Text.Json;
namespace PanelPilot;

// A profile is a named set of VCP values. Stored in %APPDATA%\PanelPilot\profiles.json.
// Keys are two-digit hex VCP codes; only codes in ApplyOrder are written, in that order
// (picture mode first, because each GameVisual mode carries its own brightness and colour settings).
sealed class Profile
{
    public string Name { get; set; } = "";
    public Dictionary<string, int> Values { get; set; } = new();
}

static class Profiles
{
    public static readonly byte[] ApplyOrder = { 0xDC, 0x14, 0x72, 0x8A, 0x10, 0x12, 0xEA };   // EA = power light

    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PanelPilot", "profiles.json");

    static Profile P(string name, params (byte code, int value)[] v) =>
        new() { Name = name, Values = v.ToDictionary(x => x.code.ToString("X2"), x => x.value) };

    // Starting points, not calibrated values: no colorimeter was used.
    public static List<Profile> Defaults() => new()
    {
        P("Desktop",  (0xDC, 0x0E), (0x14, 0x05), (0x72, 0x78), (0x8A, 50), (0x10, 55), (0x12, 80), (0xEA, 1)),
        P("Accurate", (0xDC, 0x0D), (0x10, 55), (0xEA, 1)),
        P("Gaming",   (0xDC, 0x13), (0x14, 0x05), (0x72, 0x78), (0x10, 90), (0xEA, 1)),
        P("Movie",    (0xDC, 0x03), (0x14, 0x05), (0x72, 0x8C), (0x10, 60), (0xEA, 1)),
        P("Night",    (0xDC, 0x0E), (0x14, 0x04), (0x72, 0x78), (0x8A, 50), (0x10, 30), (0x12, 80), (0xEA, 0)),   // power light off
    };

    public static List<Profile> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(FilePath)) ?? Defaults();
        }
        catch { }
        return Defaults();
    }

    public static void Save(List<Profile> list)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
    }

    // Writes the profile's values. Returns how many the monitor accepted out of how many were tried.
    // Some modes lock settings (sRGB locks colour temperature and gamma), so a refusal is not an error.
    public static (int ok, int tried) Apply(Profile p)
    {
        int ok = 0, tried = 0;
        foreach (var code in ApplyOrder)
        {
            if (!p.Values.TryGetValue(code.ToString("X2"), out int v)) continue;
            tried++;
            if (Ddc.Set(code, (uint)v)) ok++;
            Thread.Sleep(code == 0xDC ? 500 : 120);   // a mode change needs a moment before the next write
        }
        return (ok, tried);
    }

    public static Profile Capture(string name)
    {
        var p = new Profile { Name = name };
        foreach (var code in ApplyOrder)
            if (Ddc.Get(code) is int v) p.Values[code.ToString("X2")] = v;
        return p;
    }
}
