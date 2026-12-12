using System.Text.Json;

namespace Inheritance.Tools;

/// <summary>
/// Reading and writing the game's JSON from disk, for the Baker and the tests. The game itself goes through
/// engine.Assets.Json and engine.Saves; these use the same settings, so files written here load there.
/// </summary>
public static class Files
{
    /// <summary>The engine's SaveStore settings: indented, fields included.</summary>
    public static readonly JsonSerializerOptions Save = new()
    {
        WriteIndented = true,
        IncludeFields = true,
    };

    /// <summary>The engine's Assets.Json settings: any case, comments and trailing commas allowed.</summary>
    public static readonly JsonSerializerOptions Read = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        IncludeFields = true,
    };

    public static T Load<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path), Read) ?? throw new InvalidDataException($"{path} is empty.");

    public static Book Book(string assets) => Inheritance.Book.From(
        Load<RulesFile>(Path.Combine(assets, "data", "rules.json")),
        Load<SkillFile>(Path.Combine(assets, "data", "skills.json")),
        Load<TraitFile>(Path.Combine(assets, "data", "traits.json")),
        Load<ItemFile>(Path.Combine(assets, "data", "items.json")),
        Load<TextFile>(Path.Combine(assets, "data", "text.json")));

    public static SaveData World(string assets) => Load<SaveData>(Path.Combine(assets, "world", "start.json"));

    public static void Write<T>(string path, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(data, Save));
    }
}
