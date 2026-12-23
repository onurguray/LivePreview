using System.Text.Json;

namespace LivePreview;

internal sealed class Settings
{
    public bool Enabled { get; set; } = true;
    public int OpenDelayMs { get; set; } = 300;
    public int SwitchDelayMs { get; set; } = 100;
    public int MaxSize { get; set; } = 400;
    public int StartPercent { get; set; } = 10;
    public int UnloadAfterSeconds { get; set; } = 30;
    public string[] Extensions { get; set; } = [".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v", ".ts"];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LivePreview", "settings.json");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}
