using Motorwerk;

// Usage: Motorwerk [path/to/game.dll | path/to/Game.csproj]
// With no argument the "game" entry of motorwerk.json is used (default: game.dll next to the engine).
var root = AppContext.BaseDirectory;
var config = EngineConfig.Load(Path.Combine(root, "motorwerk.json"));
var gamePath = Path.GetFullPath(args.FirstOrDefault() ?? config.Game, args.Length > 0 ? Environment.CurrentDirectory : root);

try
{
    Console.WriteLine($"Loading {gamePath}");
    return SdlPlatform.Run(config, GameLoader.Load(gamePath), root);
}
catch (GameLoadException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
