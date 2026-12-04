using System.Text.Json;

namespace Motorwerk;

/// <summary>
/// Save games as one JSON file per named slot. Any record or class works:
/// <c>Saves.Save("slot1", new MySave(Level: 3, Coins: 12))</c>.
/// </summary>
public sealed class SaveStore(string directory)
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, IncludeFields = true };

    public string Directory => directory;

    /// <summary>The per-user save folder for a game, e.g. ~/.config/motorwerk/&lt;game&gt; or %APPDATA%\motorwerk\&lt;game&gt;.</summary>
    public static SaveStore ForGame(string gameName)
    {
        var safe = string.Concat(gameName.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        return new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "motorwerk", safe));
    }

    public string Path(string slot)
    {
        if (slot.Length == 0 || slot.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_')))
            throw new ArgumentException($"Save slot '{slot}' may only use letters, digits, '-' and '_'.", nameof(slot));
        return System.IO.Path.Combine(directory, slot + ".json");
    }

    public void Save<T>(string slot, T data)
    {
        System.IO.Directory.CreateDirectory(directory);
        File.WriteAllText(Path(slot), JsonSerializer.Serialize(data, Options));
    }

    /// <summary>Returns the saved data, or null if the slot is empty or unreadable.</summary>
    public T? Load<T>(string slot)
    {
        try { return File.Exists(Path(slot)) ? JsonSerializer.Deserialize<T>(File.ReadAllText(Path(slot)), Options) : default; }
        catch (JsonException) { return default; }
    }

    public bool Exists(string slot) => File.Exists(Path(slot));

    public void Delete(string slot) => File.Delete(Path(slot));

    public IEnumerable<string> Slots() => System.IO.Directory.Exists(directory)
        ? System.IO.Directory.EnumerateFiles(directory, "*.json").Select(f => System.IO.Path.GetFileNameWithoutExtension(f)).Order()
        : [];
}
