using System.Text.Json;

namespace HizliSS;

/// <summary>User preferences, kept as JSON in %APPDATA%\HizliSS\settings.json.</summary>
internal sealed class Settings
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HizliSS");

    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Folder { get; set; } = DefaultFolder();

    public Hotkey Hotkey { get; set; } = new(Keys.S, HotkeyModifiers.Ctrl | HotkeyModifiers.Alt);

    public bool NotifyOnSave { get; set; } = true;

    public static Settings Load()
    {
        Settings settings;
        try
        {
            settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOptions) ?? new Settings();
        }
        catch (Exception)
        {
            // A missing or damaged file simply means "start from the defaults".
            return new Settings();
        }

        if (string.IsNullOrWhiteSpace(settings.Folder))
        {
            settings.Folder = DefaultFolder();
        }

        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception)
        {
            // Nothing useful can be done here; the app keeps running with the settings it has in memory.
        }
    }

    private static string DefaultFolder()
    {
        string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (pictures.Length == 0)
        {
            pictures = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return Path.Combine(pictures, "Screenshots");
    }
}
