using System.IO;
using System.Text.Json;

namespace MultiBtAudio;

sealed class Settings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MultiBtAudio", "settings.json");

    public Dictionary<string, int> Delays { get; set; } = new();
    public Dictionary<string, bool> Enabled { get; set; } = new();
    public string? SourceId { get; set; }

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch { }
    }
}
