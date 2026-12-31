using System.Numerics;
using SDL3;

namespace Motorwerk;

/// <summary>Opens the window and runs the game loop. The only place (with SdlRenderer) that talks to SDL.</summary>
public static class SdlPlatform
{
    /// <param name="gamePath">The game to run, or null for discover mode (a list of games to pick from).</param>
    /// <param name="root">The engine folder: config, logs and screenshots live here.</param>
    /// <returns>A process exit code.</returns>
    /// <summary>Sets the window icon from an image file's bytes (the game's icon, from its zip or folder).</summary>
    static unsafe void SetIcon(nint window, byte[] image)
    {
        nint surface;
        fixed (byte* bytes = image) surface = Image.LoadIO(SDL.IOFromConstMem((nint)bytes, (nuint)image.Length), true);
        if (surface == 0) return;
        SDL.SetWindowIcon(window, surface);
        SDL.DestroySurface(surface);
    }

    /// <param name="hotReload">With a .csproj game: rebuild it in the background when its project folder changes,
    /// and swap to the new version when the player presses F5 or clicks the "new version ready" banner.</param>
    public static int Run(EngineConfig config, string? gamePath, string root, bool hotReload = false)
    {
        // Windows: XInput only has 4 slots, and SDL's DirectInput driver skips XInput-capable pads, so with the defaults
        // Xbox-style pads 5-8 are missing or drop in and out. The RawInput driver handles any number of them (it still
        // reads XInput for triggers and the guide button). Environment variables of the same name still win.
        SDL.SetHint(SDL.Hints.JoystickRawinput, "1");
        if (!SDL.Init(SDL.InitFlags.Video | SDL.InitFlags.Gamepad | SDL.InitFlags.Events))
            throw new InvalidOperationException($"SDL_Init failed: {SDL.GetError()}");
        if (!TTF.Init()) Log.Warn($"SDL_ttf failed, using the pixel font: {SDL.GetError()}");

        var flags = SDL.WindowFlags.Resizable | (config.Fullscreen ? SDL.WindowFlags.Fullscreen : 0);
        if (!SDL.CreateWindowAndRenderer(config.Title, config.Width, config.Height, flags, out var window, out var ren))
            throw new InvalidOperationException($"Couldn't create a window: {SDL.GetError()}");
        SDL.SetRenderVSync(ren, config.VSync ? 1 : 0);
        SDL.SetRenderLogicalPresentation(ren, config.Width, config.Height, SDL.RendererLogicalPresentation.Letterbox);
        SDL.SetRenderDrawBlendMode(ren, SDL.BlendMode.Blend);
        SDL.StartTextInput(window);
        var sdl = SDL.GetVersion();
        Log.Info($"SDL {sdl / 1000000}.{sdl / 1000 % 1000}.{sdl % 1000}: {SDL.GetCurrentVideoDriver()} video, {SDL.GetRendererName(ren)} renderer, "
            + $"{config.Width}x{config.Height}{(config.Fullscreen ? " fullscreen" : "")}{(config.VSync ? " vsync" : "")}");

        // Default text font: motorwerk.json "font" if set, else the bundled Sarasa Gothic.
        // Games can replace it in Init via engine.DefaultFont. Missing font files fall back to the pixel font.
        var font = config.Font is { } f ? new(Path.GetFullPath(f, root)) : Font.BuiltIn;
        if (!File.Exists(font.Name))
        {
            Log.Warn($"Font not found, using the pixel font: {font.Name}");
            font = null;
        }
        // Disposed explicitly below, before SDL shuts down: native handles must not outlive TTF/SDL.
        var renderer = new SdlRenderer(ren, font);
        var audio = SdlAudio.Open();
        // Extra controller mappings (the SDL_GameControllerDB format), for pads SDL doesn't know, from beside Motorwerk.
        var mappings = Path.Combine(root, "gamecontrollerdb.txt");
        if (File.Exists(mappings))
        {
            var count = SDL.AddGamepadMappingsFromFile(mappings);
            if (count < 0)
            {
                Log.Warn($"Couldn't read controller mappings from {mappings}: {SDL.GetError()}");
            }
            else
            {
                Log.Info($"Controller mappings: {count} from {mappings}");
            }
        }
        var pads = new (nint Handle, uint Id)[InputState.MaxPads];
        var padNames = new string[InputState.MaxPads];

        // Discover mode: list the games on disk and run the one picked. If it fails to load, the list comes back with the error.
        var folders = new[] { root, Path.GetFullPath(config.GamesFolder, root) };
        LoadedGame Picker(string? error)
        {
            var games = GameCatalog.Discover(folders);
            Log.Info($"Discover mode: {games.Count} game(s) found" + string.Concat(games.Select(g => $"\n  {g.Title} {g.Version} ({g.Path})")));
            return new(new GamePicker(games, folders, error), root);
        }
        LoadedGame Load(string path)
        {
            try { return GameLoader.Load(path); }
            catch (GameLoadException e)
            {
                Log.Error(e.Message);
                return Picker(e.Message);
            }
        }

        var loaded = gamePath is null ? Picker(null)
            : File.Exists(gamePath) ? Load(gamePath)
            : Picker($"Game not found: {gamePath}");
        var (closed, picked) = (false, false);

        // Hot reload: any change in the project folder (except bin/ and obj/, the game's own settings file, and hidden
        // files such as editor swap files)
        // is noted on the watcher's thread. Once the folder has been quiet for a moment the game is rebuilt in the
        // background. A good build waits behind a banner until the player swaps to it, so nobody loses their round;
        // the swap restarts the game fresh (settings and saves are kept). The old version's code stays in memory.
        long changedAt = 0;
        Task<LoadedGame>? building = null;
        LoadedGame? ready = null;
        var (failed, swap) = (false, false);
        using var watcher = hotReload && gamePath is not null ? new FileSystemWatcher(Path.GetDirectoryName(gamePath)!) : null;
        if (watcher is not null)
        {
            var project = watcher.Path;
            var settings = Path.GetFullPath(config.GameSettings, project); // the game writes this itself
            void Changed(string path)
            {
                var parts = Path.GetRelativePath(project, path).Split(Path.DirectorySeparatorChar);
                if (parts[0] is "bin" or "obj" || parts.Any(part => part.StartsWith('.') || part.EndsWith('~'))
                    || Directory.Exists(path) || Path.GetFullPath(path) == settings) return;
                Interlocked.Exchange(ref changedAt, Environment.TickCount64);
            }
            watcher.Changed += (_, e) => Changed(e.FullPath);
            watcher.Created += (_, e) => Changed(e.FullPath);
            watcher.Deleted += (_, e) => Changed(e.FullPath);
            watcher.Renamed += (_, e) => Changed(e.FullPath);
            watcher.IncludeSubdirectories = true;
            watcher.EnableRaisingEvents = true;
            Log.Info($"Hot reload: watching {project}");
        }

        while (true)
        {
            var picking = loaded.Game is GamePicker;
            SDL.SetWindowTitle(window, config.Title == new EngineConfig().Title ? loaded.Game.Name : config.Title);
            renderer.DefaultFont = font;
            using var assets = new Assets(Path.Combine(loaded.Directory, "assets"), loaded.ZipPath, renderer, audio);
            if (loaded.ZipPath is not null) Log.Info(File.Exists(loaded.ZipPath) ? $"Assets: {loaded.ZipPath}" : $"No asset zip ({loaded.ZipPath}), using loose files");
            SetIcon(window, assets.Find(loaded.Game.Icon) ?? File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "icon", "motorwerk.png")));
            var engine = new Engine(config, renderer, assets,
                GameSettings.Load(Path.GetFullPath(config.GameSettings, loaded.Directory),
                    picking ? null : assets.GameFile("config.json") is { } defaults ? System.Text.Encoding.UTF8.GetString(defaults) : null),
                SaveStore.ForGame(loaded.Game.Name),
                audio)
            {
                Log = new(loaded.Game.Name),
                OpenUrl = url =>
                {
                    if (!SDL.OpenURL(url))
                    {
                        Log.Warn($"Couldn't open {url}: {SDL.GetError()}");
                    }
                },
            };
            var input = engine.Input;
            for (var i = 0; i < pads.Length; i++)
                (input.Pads[i].Connected, input.Pads[i].Name) = (pads[i].Handle != 0, padNames[i] ?? "");
            loaded.Game.Init(engine);
            Log.Info($"Started \"{loaded.Game.Name}\"");

            var autoShot = Environment.GetEnvironmentVariable("MOTORWERK_SCREENSHOT")?.Split(':', 2) is [var n, var p] && int.TryParse(n, out var at)
                ? (Frame: at, File: p) : (Frame: -1, File: "");
            var frame = 0;
            var last = SDL.GetTicksNS();
            while (engine.Running)
            {
                input.BeginFrame();
                while (SDL.PollEvent(out var ev))
                {
                    switch ((SDL.EventType)ev.Type)
                    {
                        case SDL.EventType.Quit:
                            closed = true;
                            engine.Quit();
                            break;
                        case SDL.EventType.KeyDown:
                            input.KeyEventList.Add((Key)ev.Key.Scancode);
                            if (config.QuitOnEscape && ev.Key.Scancode == SDL.Scancode.Escape) engine.Quit();
                            break;
                        case SDL.EventType.TextInput:
                            input.TypedText += SDL.PointerToString(ev.Text.Text);
                            break;
                        case SDL.EventType.MouseMotion or SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp:
                            SDL.ConvertEventToRenderCoordinates(ren, ref ev);
                            if ((SDL.EventType)ev.Type == SDL.EventType.MouseMotion)
                                input.MousePosition = new(ev.Motion.X, ev.Motion.Y);
                            else if (ev.Button.Button < input.Mouse.Length)
                                input.Mouse[ev.Button.Button] = ev.Button.Down;
                            break;
                        case SDL.EventType.MouseWheel:
                            input.MouseWheel += ev.Wheel.Direction == SDL.MouseWheelDirection.Flipped ? -ev.Wheel.Y : ev.Wheel.Y;
                            break;
                        case SDL.EventType.JoystickAdded:
                            if (!SDL.IsGamepad(ev.JDevice.Which))
                            {
                                var guid = new byte[33];
                                SDL.GUIDToString(SDL.GetJoystickGUIDForID(ev.JDevice.Which), guid, guid.Length);
                                Log.Warn($"Controller \"{SDL.GetJoystickNameForID(ev.JDevice.Which)}\" has no gamepad mapping, so it can't be used. "
                                    + $"Add a line for GUID {System.Text.Encoding.ASCII.GetString(guid).TrimEnd('\0')} to gamecontrollerdb.txt beside Motorwerk.");
                            }
                            break;
                        case SDL.EventType.GamepadAdded:
                            // SDL can announce a pad twice (at start-up, or after a new mapping): keep the slot it has.
                            if (Array.Exists(pads, p => p.Handle != 0 && p.Id == ev.GDevice.Which))
                            {
                                break;
                            }
                            var handle = SDL.OpenGamepad(ev.GDevice.Which);
                            if (handle == 0)
                            {
                                Log.Warn($"Couldn't open a controller: {SDL.GetError()}");
                                break;
                            }
                            // Prefer the player number SDL gives the pad (the XInput slot, shown by the pad's light), so
                            // pads keep their player when they reconnect; then tell the pad which player it is.
                            var wanted = SDL.GetGamepadPlayerIndex(handle);
                            var slot = wanted >= 0 && wanted < pads.Length && pads[wanted].Handle == 0 ? wanted
                                : Array.FindIndex(pads, p => p.Handle == 0);
                            if (slot < 0)
                            {
                                Log.Warn($"{SDL.GetGamepadName(handle)} ignored: already {pads.Length} players");
                                SDL.CloseGamepad(handle);
                                break;
                            }
                            SDL.SetGamepadPlayerIndex(handle, slot);
                            pads[slot] = (handle, ev.GDevice.Which);
                            padNames[slot] = SDL.GetGamepadName(handle) ?? "Gamepad";
                            (input.Pads[slot].Connected, input.Pads[slot].Name) = (true, padNames[slot]);
                            Log.Info($"Player {slot + 1}: {padNames[slot]} connected");
                            break;
                        case SDL.EventType.GamepadRemoved:
                            var gone = Array.FindIndex(pads, p => p.Handle != 0 && p.Id == ev.GDevice.Which);
                            if (gone < 0) break;
                            SDL.CloseGamepad(pads[gone].Handle);
                            pads[gone] = default;
                            var pad = input.Pads[gone];
                            pad.Connected = false;
                            Array.Clear(pad.Now);
                            Array.Clear(pad.Axes);
                            Log.Info($"Player {gone + 1}: {pad.Name} disconnected");
                            break;
                    }
                }

                var keys = SDL.GetKeyboardState(out _);
                for (var i = 0; i < Math.Min(keys.Length, input.Keys.Length); i++) input.Keys[i] = keys[i];
                for (var i = 0; i < pads.Length; i++)
                {
                    if (pads[i].Handle == 0) continue;
                    var pad = input.Pads[i];
                    for (var b = 0; b < pad.Now.Length; b++)
                        pad.Now[b] = SDL.GetGamepadButton(pads[i].Handle, (SDL.GamepadButton)b);
                    for (var a = 0; a < pad.Axes.Length; a++)
                    {
                        var v = SDL.GetGamepadAxis(pads[i].Handle, (SDL.GamepadAxis)a) / 32767f;
                        pad.Axes[a] = Math.Abs(v) < config.Deadzone ? 0 : Math.Clamp(v, -1, 1);
                    }
                }

                // One update per frame with a capped step: simple, and input edges are never lost or doubled.
                var now = SDL.GetTicksNS();
                var dt = Math.Min((now - last) / 1e9f, 0.05f);
                last = now;
                engine.Update(dt);
                (audio as SdlAudio)?.Update();
                engine.Draw();

                if (watcher is not null && !picking)
                {
                    if (building is null && Interlocked.Read(ref changedAt) is var changed && changed != 0 && Environment.TickCount64 - changed > 300)
                    {
                        Interlocked.Exchange(ref changedAt, 0);
                        Log.Info("Hot reload: files changed, building in the background");
                        building = Task.Run(() => GameLoader.Load(gamePath!));
                    }
                    if (building is { IsCompleted: true })
                    {
                        // A failed build drops any earlier ready one, so F5 never swaps to code older than what's on disk.
                        (ready, failed) = building.IsFaulted ? (null, true) : (building.Result, false);
                        if (failed) Log.Error($"Hot reload: the build failed, keeping this version: {building.Exception!.InnerException!.Message}");
                        else Log.Info("Hot reload: new version ready (F5 or click the banner to swap)");
                        building = null;
                    }
                    var banner = ready is not null ? "New version ready: press F5 or click here"
                        : failed ? "The new version didn't build: see logs/motorwerk.log" : null;
                    if (banner is not null)
                    {
                        var size = renderer.MeasureText(banner, 20);
                        var box = new RectF(new Vector2(config.Width - size.X - 40, 12), size + new Vector2(24, 16));
                        renderer.FillRect(box, ready is not null ? new Color(30, 110, 60, 230) : new Color(140, 40, 40, 230));
                        renderer.DrawText(banner, box.Position + new Vector2(12, 8), Color.White, 20);
                        if (ready is not null && (input.Pressed(Key.F5) || input.MousePressed(MouseButton.Left) && box.Contains(input.MousePosition)))
                        {
                            swap = true;
                            engine.Quit();
                        }
                    }
                }

                // F12 saves a screenshot; MOTORWERK_SCREENSHOT=<frame>:<file.png> does it automatically (handy for testing).
                frame++;
                if (input.Pressed(Key.F12) || frame == autoShot.Frame)
                {
                    var file = frame == autoShot.Frame ? autoShot.File : Path.Combine(root, "screenshots", $"{DateTime.Now:yyyyMMdd-HHmmss}.png");
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
                    var shot = SDL.RenderReadPixels(ren, null);
                    if (shot != 0 && Image.SavePNG(shot, file)) Log.Info($"Screenshot saved: {file}");
                    SDL.DestroySurface(shot);
                }
                SDL.RenderPresent(ren);
                if (!config.VSync) SDL.Delay(1);
            }

            engine.Scenes.ExitAll(engine);
            loaded.Game.OnExit(engine);
            Log.Info($"Stopped \"{loaded.Game.Name}\"");

            // The games list hands over to the game picked, and a picked game that quits goes back to the list.
            // Closing the window (the X) always ends Motorwerk, as does quitting a game started directly.
            if (closed) break;
            if (swap)
            {
                Log.Info($"Hot reload: swapping to the new version of \"{ready!.Game.Name}\"");
                (loaded, ready, swap) = (ready, null, false);
            }
            else if (picking && engine.NextGame is { } next) (loaded, picked) = (Load(next), true);
            else if (!picking && picked) loaded = Picker(null);
            else break;
        }

        foreach (var (handle, _) in pads.Where(p => p.Handle != 0)) SDL.CloseGamepad(handle);
        renderer.Dispose();
        (audio as IDisposable)?.Dispose();
        SDL.DestroyRenderer(ren);
        SDL.DestroyWindow(window);
        TTF.Quit();
        SDL.Quit();
        return 0;
    }
}
