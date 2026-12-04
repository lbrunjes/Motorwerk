using SDL3;

namespace Motorwerk;

/// <summary>Opens the window and runs the game loop. The only place (with SdlRenderer) that talks to SDL.</summary>
public static class SdlPlatform
{
    /// <param name="root">The engine folder: config and game settings live here.</param>
    /// <returns>A process exit code.</returns>
    public static int Run(EngineConfig config, LoadedGame loaded, string root)
    {
        if (!SDL.Init(SDL.InitFlags.Video | SDL.InitFlags.Gamepad | SDL.InitFlags.Events))
            throw new InvalidOperationException($"SDL_Init failed: {SDL.GetError()}");
        if (!TTF.Init()) Console.Error.WriteLine($"SDL_ttf failed, using the pixel font: {SDL.GetError()}");

        var flags = SDL.WindowFlags.Resizable | (config.Fullscreen ? SDL.WindowFlags.Fullscreen : 0);
        var title = config.Title == new EngineConfig().Title ? loaded.Game.Name : config.Title;
        if (!SDL.CreateWindowAndRenderer(title, config.Width, config.Height, flags, out var window, out var ren))
            throw new InvalidOperationException($"Couldn't create a window: {SDL.GetError()}");
        SDL.SetRenderVSync(ren, config.VSync ? 1 : 0);
        SDL.SetRenderLogicalPresentation(ren, config.Width, config.Height, SDL.RendererLogicalPresentation.Letterbox);
        SDL.SetRenderDrawBlendMode(ren, SDL.BlendMode.Blend);
        SDL.StartTextInput(window);

        var gameIcon = Path.Combine(loaded.Directory, "assets", loaded.Game.Icon);
        var iconPath = File.Exists(gameIcon) ? gameIcon : Path.Combine(AppContext.BaseDirectory, "icon", "motorwerk.png");
        var iconSurface = Image.Load(iconPath);
        if (iconSurface != 0)
        {
            SDL.SetWindowIcon(window, iconSurface);
            SDL.DestroySurface(iconSurface);
        }

        // Default text font: motorwerk.json "font" if set, else the bundled Sarasa Gothic.
        // Games can replace it in Init via engine.DefaultFont. Missing font files fall back to the pixel font.
        var font = config.Font is { } f ? new(Path.GetFullPath(f, root)) : Font.BuiltIn;
        if (!File.Exists(font.Path))
        {
            Console.Error.WriteLine($"Font not found, using the pixel font: {font.Path}");
            font = null;
        }
        // Disposed explicitly below, before SDL shuts down: native handles must not outlive TTF/SDL.
        var renderer = new SdlRenderer(ren, font);
        var audio = SdlAudio.Open();
        var engine = new Engine(config, renderer,
            new Assets(Path.Combine(loaded.Directory, "assets"), renderer, audio),
            GameSettings.Load(Path.GetFullPath(config.GameSettings, root)),
            SaveStore.ForGame(loaded.Game.Name),
            audio);

        var input = engine.Input;
        var pads = new (nint Handle, uint Id)[InputState.MaxPads];
        loaded.Game.Init(engine);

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
                    case SDL.EventType.GamepadAdded:
                        var slot = Array.FindIndex(pads, p => p.Handle == 0);
                        if (slot < 0) break; // already 8 players
                        var handle = SDL.OpenGamepad(ev.GDevice.Which);
                        if (handle == 0) break;
                        pads[slot] = (handle, ev.GDevice.Which);
                        (input.Pads[slot].Connected, input.Pads[slot].Name) = (true, SDL.GetGamepadName(handle) ?? "Gamepad");
                        Console.WriteLine($"Player {slot + 1}: {input.Pads[slot].Name} connected");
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
                        Console.WriteLine($"Player {gone + 1}: {pad.Name} disconnected");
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

            // F12 saves a screenshot; MOTORWERK_SCREENSHOT=<frame>:<file.png> does it automatically (handy for testing).
            frame++;
            if (input.Pressed(Key.F12) || frame == autoShot.Frame)
            {
                var file = frame == autoShot.Frame ? autoShot.File : Path.Combine(root, "screenshots", $"{DateTime.Now:yyyyMMdd-HHmmss}.png");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
                var shot = SDL.RenderReadPixels(ren, null);
                if (shot != 0 && Image.SavePNG(shot, file)) Console.WriteLine($"Screenshot saved: {file}");
                SDL.DestroySurface(shot);
            }
            SDL.RenderPresent(ren);
            if (!config.VSync) SDL.Delay(1);
        }

        loaded.Game.OnExit(engine);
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
