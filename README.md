# Motorwerk
A modular video game engine we are setting up to support vibe coding simple games for the kids

## Targets
- target: windows, and x64 linux. 
- support up to 8 controllers for local multiplayer. 
- support loading games via class libraries that implement the IGmae interface. by default we look for game.dll in the same folder as the engine.
- support loading the game via roslyn compliation from a csproj file

- use an ecs style game implementation to allow game objects to dynmaically grow.
- have a config file in the root that stores engine settings as well as a separate game settings file
- support save games in a simple format.
- ship a demo game that shows off how to build a dll
- Support general game features out of the box like, scenes, buttons, text input, font loading, asset laoding, sprite parsing


## Layout
| Folder | What |
| --- | --- |
| `motorwerk/` | The engine library (`Motorwerk.Engine.dll`, namespace `Motorwerk`). Games reference only this. |
| `motorwerk.host/` | The `Motorwerk` executable: reads `motorwerk.json`, loads the game, runs the window. |
| `demo/` | Demo game. Builds to `game.dll` and copies itself + `assets/` next to the host. |
| `tests/` | NUnit tests (no window needed). |
| `scripts/` | `publish.sh` / `publish.ps1` make a self-contained `out/<rid>/` folder. |

## Running
```sh
dotnet build                                   # builds engine, host and demo (demo copies into the host folder)
dotnet run --project motorwerk.host            # runs game.dll
dotnet run --project motorwerk.host -- demo/demo.csproj   # compiles the game's sources with Roslyn and runs them
dotnet test
scripts/publish.sh linux-x64                   # or: scripts\publish.ps1 -Rid win-x64
```
Publishing makes `out/<rid>/Motorwerk(.exe)`: one self-contained file (no .NET install needed). Beside it go
`game.dll`, `assets/`, `fonts/`, `icon/` and `THIRD-PARTY-NOTICES.md`. The `.csproj` loader works in that
build too.

**Icons:** the Motorwerk gear is the default. A game overrides it by shipping `assets/icon.png` (or
setting `IGame.Icon`), which sets the window icon at runtime. The publish scripts also turn that
`icon.png` (or an `assets/icon.ico`) into the Windows `.exe` icon. Linux executables have no embedded
icon; the window icon still applies there. To redraw the logo, run `python3 scripts/make-icon.py`.
F12 saves a screenshot. `MOTORWERK_SCREENSHOT=60:shot.png` saves one automatically on frame 60.

## Making a game
1. Make a class library that references `motorwerk/motorwerk.csproj` (copy `demo/demo.csproj`).
2. Implement `IGame`: register scenes in `Init` and switch to the first one.
3. Build scenes from entities and components; add update systems as plain functions.

```csharp
public class MyGame : IGame
{
    public string Name => "My Game";
    public void Init(Engine engine)
    {
        engine.Scenes.Register("main", () => new Scene());
        engine.Scenes.Switch("main");
    }
}
```

## Engine pieces
- **ECS** – `World.Create(components...)`, `Get/Set/Has/Remove`, `Query<A,B,C>()`, `Res<T>()` for per-world singletons. Components are records; change them with `with`.
- **Scenes** – `Scene` holds a world plus update/draw system lists (built-ins included by default). `Scenes.Switch/Push/Pop`.
- **Input** – keyboard, mouse, typed text and 8 hot-pluggable gamepads. Player 0 is the keyboard + pad 1, player N is pad N+1.
- **Actions** – name every input so players can rebind it: `Actions.Bind("jump", "Space", "Pad.South", "Pad.LeftY-")` sets defaults, then
  `Actions.Pressed("jump", player)`, `Value(...)` (0–1, analog for sticks), `Direction(player, "left", "right", "up", "down")` and `PressedByAnyone(...)`.
  For a controls menu, `Actions.Capture(player)` returns the key/button/stick just pressed and `Rebind(player, action, bindings)` changes one player.
  Save with `Settings.Set("bindings", Actions.Export())`; the engine loads `"bindings"` from `game.settings.json` at start-up.
  The UI uses the `ui_up`, `ui_down` and `ui_confirm` actions, which games can rebind too. The demo's Players & Controls screen shows it all.
- **Noise** – seeded 2D simplex noise: `new Noise(42).Sample(x, y)` or `.Fractal(x * 0.01f, y * 0.01f, octaves: 5)`, both -1..1. Handy for terrain, clouds and wobble.
- **Assets** – `Assets.Texture/Font/Text/Sheet(...)` from the game's `assets/` folder. Sprite sheets can be a grid, Aseprite / TexturePacker JSON, or a small hand-written JSON (see `demo/assets/hero.json`).
- **Audio** – `var coin = engine.Assets.Sound("coin.wav");` then `engine.Audio.Play(coin)` (optional volume 0–1; `engine.Audio.Volume` is the master). WAV only; any number of sounds can overlap. Without a sound device the game simply runs silent.
- **Built-in components** – `Transform`, `Velocity`, `Box`, `Sprite`, `Animator`, `Label`, `Button`, `TextInput`.
- **Config** – `motorwerk.json` (engine; created on first run) and `game.settings.json` (`Settings.Get/Set/Save`).
- **Saves** – `Saves.Save("slot1", data)` / `Saves.Load<T>("slot1")`, JSON in the per-user app-data folder.
- **Fonts** – text uses the bundled Sarasa Gothic by default. `font` in `motorwerk.json` overrides it for every game, and a game can set its own with `engine.DefaultFont = engine.Assets.Font("my.ttf")` in `Init`, or per label / `UiState.Font`.
- **Licenses** – everything we ship is listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Add a row when you add a font, asset or library.
