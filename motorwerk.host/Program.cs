using Motorwerk;

if (args.Any(a => a is "--help" or "-h" or "-?" or "/?"))
{
    Console.WriteLine($"""
        Motorwerk {Log.EngineVersion}: a 2D game engine.

        Usage: Motorwerk [game] [options]

          game            A game's .dll, or its .csproj to compile and run its source code.
                          Without one, the "game" entry of motorwerk.json is used if it is set; otherwise the games
                          found are listed to pick from, or run directly when there is only one.

        Options:
          --discover      List the games found (beside Motorwerk and in games/) and pick one to play,
                          even when there is only one. Also shown when the game can't be found.
          --hot-reload    With a .csproj: rebuild the game in the background whenever a file in its folder changes.
                          When a new version is ready a banner appears; press F5 or click it to restart on it
                          (settings and saves are kept).
          --help, -h      Show this help.

        Examples:
          Motorwerk
          Motorwerk games/rocket/rocket.dll
          Motorwerk --discover
          Motorwerk demo/demo.csproj --hot-reload

        Settings live in motorwerk.json and the log in logs/motorwerk.log, beside Motorwerk.
        """);
    return 0;
}

var root = AppContext.BaseDirectory;
Log.Start(Path.Combine(root, "logs"));
AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Crashed", e.ExceptionObject as Exception);

try
{
    var config = EngineConfig.Load(Path.Combine(root, "motorwerk.json"));
    // A game named on the command line (or a "game" in motorwerk.json other than the default) runs straight away.
    // Otherwise Motorwerk lists the games it finds, unless there is only one: then it runs that one.
    var game = args.FirstOrDefault(a => !a.StartsWith("--"));
    var configured = config.Game != new EngineConfig().Game ? Path.GetFullPath(config.Game, root) : null;
    var found = args.Contains("--discover") || game is not null || configured is not null ? []
        : GameCatalog.Discover(root, Path.GetFullPath(config.GamesFolder, root));
    var gamePath = args.Contains("--discover") ? null
        : game is not null ? Path.GetFullPath(game, Environment.CurrentDirectory)
        : configured ?? (found.Count == 1 ? found[0].Path : null);
    var hotReload = args.Contains("--hot-reload");
    if (hotReload && gamePath?.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) != true)
    {
        Log.Warn("--hot-reload only works with a game's .csproj; ignoring it");
        hotReload = false;
    }
    return SdlPlatform.Run(config, gamePath, root, hotReload);
}
catch (Exception e)
{
    Log.Error("Motorwerk stopped because of an error", e);
    return 1;
}
finally
{
    Log.Info("Exited");
    Log.Stop();
}
