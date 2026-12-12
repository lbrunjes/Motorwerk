# Making games for Motorwerk (instructions for coding agents)

Motorwerk is a small 2D engine (C#, .NET 10, SDL3) for making games for and with kids. The engine is the host:
it opens the window, runs the loop and loads **one game**, either a compiled `.dll` or a `.csproj` it compiles
itself. This file is for agents asked to *make a game*. Changes to the engine itself follow `CLAUDE.md` and
`README.md`.

The demo game in `demo/` is a complete, working example of everything below. Read it when in doubt.

## The rules a game must follow

1. **One project, one `IGame`.** The game is a class library with exactly one public, non-abstract class that
   implements `Motorwerk.IGame` and has an empty constructor.
2. **The engine is the only dependency.** Don't add NuGet packages. The game must only use the engine and
   the parts of .NET listed below.
3. **Stay inside the sandbox.** Before a game runs, the engine scans its compiled code. Anything outside this
   list marks the game *Not sandboxed*, and players are warned before running it:
   - `Motorwerk`
   - `System.Collections.*` (`Generic`, `ObjectModel`, `Concurrent`, `Immutable`, `Frozen`)
   - `System.Linq`, `System.Numerics` (`Vector2` and friends), `System.Text`, `System.Text.RegularExpressions`
   - `System.Globalization`, `System.Threading`, `System.Threading.Tasks`, `System.Buffers`
   - Basic `System` types: numbers, `string`, `Math`/`MathF`, `Random`, `DateTime`, `TimeSpan`, `Guid`,
     tuples, `Func`/`Action`, exceptions, `Span`, `Lazy`, `Stopwatch`

   **Not allowed:** `System.IO` (files), `System.Net` (network), `System.Reflection`, `System.Diagnostics.Process`,
   `Environment` (beyond tick counts), P/Invoke (`DllImport`), `unsafe` code and `System.Text.Json`.
   For each of these, use what the engine provides:

   | Instead of | Use |
   |---|---|
   | reading files | `engine.Assets` |
   | settings | `engine.Settings` |
   | save games | `engine.Saves` |
   | logging | `engine.Log` |

4. **Don't construct engine plumbing.** Never call `new Engine`, `new Assets`, `new GameSettings`,
   `new SaveStore` or `new Font(...)`, and never call `Renderer.LoadTexture` or `Audio.Load`. Get everything
   from the `engine` passed to `Init`.
5. **Screen:** a 1280×720 logical screen (`engine.ScreenSize`), letterboxed to the window. Positions are
   pixels and give the **top-left** corner; y grows downwards.
6. **Make it playable with a gamepad or keyboard.** Up to 8 players (`InputState.MaxPads`). Bind actions; don't
   hard-code keys. Kids may have no mouse.
7. **Code style:** match the repo's `CLAUDE.md`:
   - simple, functional C#, with records for components;
   - `with` expressions to change them;
   - shallow inheritance;
   - braces on every `if`;
   - one property per line when setting several.

## Project layout

Put a new game in `games/<name>/` at the repo root (any folder works; the paths below assume this one):

```
games/rocket/
├── rocket.csproj
├── RocketGame.cs      the IGame
├── TitleScene.cs      one file per scene is typical
├── PlayScene.cs
├── config.json        optional: default settings (comments allowed)
├── README.md          optional: shown by the engine via engine.Assets.Readme
└── assets/            optional: images, sounds, fonts, text
    └── icon.png       optional: window icon and discover-list icon (square PNG)
```

`rocket.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <AssemblyName>rocket</AssemblyName>
    <RootNamespace>Rocket</RootNamespace>
    <!-- Shown in the engine's discover list. -->
    <AssemblyTitle>Rocket Race</AssemblyTitle>
    <Version>1.0.0</Version>
    <Authors>Your name</Authors>
    <Description>One line saying what the game is.</Description>
  </PropertyGroup>
  <ItemGroup>
    <!-- The host provides the engine at runtime, so don't copy it. -->
    <ProjectReference Include="..\..\motorwerk\motorwerk.csproj" Private="false" />
  </ItemGroup>
  <!-- Packs README.md, config.json and assets/ into rocket.zip beside rocket.dll after each build. -->
  <Import Project="..\..\motorwerk\build\Motorwerk.Game.targets" />
</Project>
```

**When the engine compiles the `.csproj` itself**, it reads only these settings:
- `AssemblyName`, `ImplicitUsings`, `Nullable`, `AllowUnsafeBlocks` and `<Using>` items;
- every `.cs` file under the folder, except those in `bin/` and `obj/` and those left out with
  `<Compile Remove="tools/**;tests/**" />` (whole folders with `/**`, or single files).

**What `dotnet build` produces:** `bin/Debug/net10.0/<name>.dll` and `<name>.zip`. Ship both.

## A minimal game

```csharp
using System.Numerics;
using Motorwerk;

namespace Rocket;

public sealed class RocketGame : IGame
{
    public string Name => "Rocket Race";

    public void Init(Engine engine)
    {
        // Actions are what players press; each binding is a key name, "Pad.<button>", "Pad.<axis>+/-" or "Mouse.<button>".
        engine.Actions.Bind("left", "A", "Left", "Pad.DPadLeft", "Pad.LeftX-");
        engine.Actions.Bind("right", "D", "Right", "Pad.DPadRight", "Pad.LeftX+");
        engine.Actions.Bind("up", "W", "Up", "Pad.DPadUp", "Pad.LeftY-");
        engine.Actions.Bind("down", "S", "Down", "Pad.DPadDown", "Pad.LeftY+");
        engine.Actions.Bind("back", "Escape", "Pad.Back", "Pad.East");
        engine.Scenes.Register("title", () => new TitleScene());
        engine.Scenes.Register("play", () => new PlayScene());
        engine.Scenes.Switch("title");
    }
}

sealed class TitleScene : Scene
{
    public override void Enter(Engine engine)
    {
        Background = Color.Hex("#14213d");
        World.Create(new Transform(new(440, 160)), new Label("ROCKET RACE", Color.Gold, 56));
        var play = World.Create(new Transform(new(480, 300)), new Button("Play", new(320, 52), e => e.Scenes.Switch("play")));
        World.Create(new Transform(new(480, 370)), new Button("Quit", new(320, 52), e => e.Quit()));
        World.Res<UiState>().Focused = play; // so a gamepad or the keyboard can press it straight away
    }
}

/// <summary>A component the game defines: just a record.</summary>
record Player(int Index);

sealed class PlayScene : Scene
{
    public override void Enter(Engine engine)
    {
        World.Create(new Transform(new(620, 340)), new Box(new(40, 40), Color.Green), new Velocity(Vector2.Zero), new Player(0));
        Updates.Add(MovePlayers);
        Updates.Add((w, f) =>
        {
            if (f.Engine.Actions.PressedByAnyone("back"))
            {
                f.Engine.Scenes.Switch("title");
            }
        });
    }

    static void MovePlayers(World w, Frame f)
    {
        foreach (var (e, _, player) in w.Query<Transform, Player>())
        {
            var direction = f.Engine.Actions.Direction(player.Index, "left", "right", "up", "down");
            w.Set(e, new Velocity(direction * 300)); // pixels per second; Systems.Move applies it
        }
    }
}
```

## Engine API cheat sheet

Everything is in the `Motorwerk` namespace. `Vector2` comes from `System.Numerics`.

### `Engine`: what `Init` receives, and what systems reach through `frame.Engine`
- **Scenes:** `Scenes.Register(name, () => new MyScene())`, then `Switch(name)` (replaces the scene),
  `Push(name)` (goes on top, e.g. a pause screen) or `Pop()`. `Scenes.Current` is the scene running now.
- **Input:** `Actions` (see Input below), and `Input` for raw keys, mouse and pads.
- **Files and saved data:** `Assets`, `Settings` and `Saves`, each covered below.
- **Sound:** `Audio.Play(sound, volume)`. `Audio.Volume` is the master volume, from 0 to 1.
- **Logging:** `Log.Info`, `Log.Warn` and `Log.Error(message, exception)`, written to `logs/motorwerk.log`.
- **Text:** `Renderer.MeasureText(text, size)` gives the size text will take up, for example to centre it.
- **Other:** `ScreenSize` (1280×720), `Time` (seconds since start) and `Quit()`.

### Scenes and the ECS
- **A scene:** subclass `Scene`. Build it in `Enter(engine)` and clean up in `Exit(engine)`. Set
  `Background` to a `Color`.
- **Entities:** each scene has its own `World`.
  - Make one: `World.Create(component, component, ...)`.
  - Read or change one: `Get<T>`, `TryGet<T>`, `Set(e, c)`, `Has<T>`, `Remove<T>`, `Destroy(e)`, `Alive(e)`.
  - Find them: `Query<A>()`, `Query<A, B>()` and `Query<A, B, C>()` give `(Entity, A, B, C)` tuples. It's safe
    to add, change or destroy entities while looping over a query.
  - Scene-wide data: `World.Res<T>()` (`T` is any class with an empty constructor).
- **Components are records.** Change them with `w.Set(e, c with { ... })`, never by mutating.
  - **Built in:**

    | Component | What it does |
    |---|---|
    | `Transform(Position, Rotation, Scale)` | where it is |
    | `Velocity(Value)` | pixels per second |
    | `Box(Size, Color, Filled, Layer)` | a filled or outlined rectangle |
    | `Sprite(Sheet, Frame, FlipX, Layer)` | an image or sprite-sheet frame |
    | `Animator(Current)` | plays a sprite animation; switch with `anim.Play("walk")` |
    | `Label(Value, Color, Size, Font, Layer)` | text; `{action}` in it draws a controller button icon (see *Input*) |
    | `Icon(Action, Player, Size, Layer)` | the controller button bound to an action, as an icon |

  - **Your own:** any record works as a component, e.g. `record Player(int Index)`.
- **Systems:**
  - **Update:** `(World w, Frame f)`, where `f.Dt` is seconds since the last frame, plus `f.Time`,
    `f.Engine` and `f.Input`. Add them with `Updates.Add(...)` in `Enter`.
  - **Draw:** `(World w, IRenderer r)`, added with `Draws.Add(...)`. The renderer offers `FillRect`,
    `StrokeRect`, `DrawText`, `DrawTexture` and `MeasureText`.
  - **Built in:** every scene already runs movement, animation, UI, and the box/sprite/label/icon drawing.
    `new Scene(defaults: false)` starts with none.
- **Collisions:** there's no physics. Use `RectF(position, size)`, with `Overlaps(other)` and `Contains(point)`.

### UI widgets
Put a widget component next to a `Transform`. Mouse, keyboard and every pad work, using the engine's
`ui_up`/`ui_down`/`ui_left`/`ui_right`/`ui_confirm`/`ui_cancel` actions.

**The widgets:**
- `Button(Text, Size, OnClick)`
- `TextInput(Value, Size, Placeholder, MaxLength)`; read the text back with `World.Get<TextInput>(e).Value`
- `Checkbox(Text, Size, Checked, OnChange)`
- `Slider(Value, Size, Min, Max, Step, Label, OnChange)`
- `Dropdown(Options, Size, Selected, OnChange)`

**Styling and focus:** `World.Res<UiState>()` sets the colours, `TextSize` and `Focused`. While a dropdown
list is open, `UiState.ListOpen` is true: don't treat "back" as leaving the screen then.

### Input
- **Binding actions:** `Actions.Bind(action, bindings...)` in `Init`. The binding strings are:
  - key names such as `"Space"`, `"Return"`, `"Left"`, `"W"` or `"Num1"`. Punctuation and editing keys have names too:
    `"Minus"`, `"Equals"`, `"LeftBracket"`, `"RightBracket"`, `"Backslash"`, `"Semicolon"`, `"Apostrophe"`,
    `"Grave"`, `"Comma"`, `"Period"`, `"Slash"`, `"Insert"`, `"Home"`, `"PageUp"`, `"Delete"`, `"End"`, `"PageDown"`;
  - `"Pad.South"` (A on an Xbox pad), `"Pad.East"`, `"Pad.Start"`, `"Pad.DPadUp"`, ...;
  - `"Pad.LeftX-"` / `"Pad.LeftY+"` for stick directions;
  - `"Mouse.Left"`.
- **Reading actions:** `Held`, `Pressed` and `Released(action, player)`, plus `PressedByAnyone(action)`.
  `Value(action, player)` is analog, from 0 to 1. `Direction(player, left, right, up, down)` gives a `Vector2`.
- **Mouse:** `Input.MousePosition` (in screen units), `MousePressed`/`MouseHeld(button)`, and `Input.MouseWheel`:
  the notches scrolled this frame, positive away from the player.
- **Who uses what:** player 0 uses the keyboard and the first pad; players 1–7 use pads 2–8.
  `Input.Pads[i].Connected` says whether a player's pad is plugged in.
- **Rebinding:** players can rebind controls through `Actions.Rebind` and `Actions.Capture(player)`.
  Persist them with `Settings.Set("bindings", Actions.Export())` (the engine loads `"bindings"` at start).
  The demo's `PlayersScene` is a full controls screen.
- **Showing buttons:** never write "A" or "Pad X" yourself. Show the engine's controller icons (Xbox layout),
  so every game looks the same and the hint follows rebinding:
  - in `Label`, `Button` and `Checkbox` text: `"Press {jump} to jump"` draws the button bound to `"jump"` for
    player 1. `"{Pad.South}"`, `"{Pad.LeftShoulder}"` or `"{Pad.LeftX+}"` draw one button, written as bindings
    are. `"{Pad.DPad}"`, `"{Pad.LStick}"` and `"{Pad.RStick}"` draw the whole D-pad or stick, for "move";
  - while that player has no controller plugged in, or the action has no controller binding, it shows the key's name in
    brackets instead (`[Space]`), so keyboard players see what to press; other braces are drawn as written;
  - as an entity: `World.Create(new Transform(new(x, y)), new Icon("jump", Player: 0, Size: 32))`;
  - to centre such text, measure it with `Icons.MeasureText(engine, text, size)`, not `Renderer.MeasureText`.

### Assets (`engine.Assets`)
- **Loading:** `Texture("hero.png")`, `Sound("coin.wav")` (.wav only), `Font("fonts/fun.ttf")` and
  `Text("level1.txt")`.
- **Sprite sheets:**
  - `Sheet("hero.png", "hero.json")` reads Aseprite, TexturePacker or simple frame-list JSON.
  - `Sheet("hero.png", 32, 32, new Animation("walk", [0, 1, 2, 3]))` cuts an equal grid.
  - Show one with `new Sprite(sheet)` plus `new Animator("walk")`.
- **Checking:** `Exists(path)`. `Readme` is the game's README.md.
- **Where files come from:** paths are relative to `assets/`. The engine looks in the game's zip, then the
  game's `assets/` folder, then the engine's own assets. A missing file gives a visible placeholder and a log
  warning, not a crash.
- **Load once:** load assets in `Enter` (they're cached), not every frame.

### Settings, saves and config
- **Settings:** `Settings.Get("volume", 1f)` and `Settings.Set("volume", v)`, then `Settings.Save()`. Values go
  to the player's settings file, and keys that aren't set fall back to the game's `config.json`, then to the
  fallback you pass.
- **Tunable numbers** (round length, speeds) belong in `config.json`, so they're easy to change without code.
- **Saves:** `Saves.Save("highscore", new HighScore(name, score))` and `Saves.Load<HighScore>("highscore")`,
  which returns null if there's no save. Use records for saves; they're stored as JSON per game.
  `Saves.Slots()` lists every slot in the folder, including JSON files players copied in (only names made of
  letters, digits, `-` and `_`). Loading ignores the case of property names, so camelCase JSON from other tools
  loads too. The platformer keeps its levels this way.

### Handy extras
- **Noise:** `new Noise(seed).Fractal(x, y, octaves)` returns values from -1 to 1, for maps, caves and terrain.
  The demo uses it for its maze.
- **Colours:** `Color.Hex("#ff9f40")`, `new Color(r, g, b, a)`, and named ones such as `Color.Gold` or `Color.Gray`.
- **Random:** `Random.Shared` or `new Random(seed)`.
- **Fonts:** the default font covers Chinese, Japanese and Korean characters as well as Latin.

## Build, run and check your work

Run these from the repo root:

```bash
dotnet build games/rocket/rocket.csproj                              # compile errors, plus the zip
dotnet run --project motorwerk.host -- games/rocket/rocket.csproj    # play it (the engine compiles the sources)
dotnet run --project motorwerk.host -- games/rocket/rocket.csproj --hot-reload   # F5 swaps to each new build
dotnet run --project motorwerk.host -- --help                        # all options
```

**Checking without a screen.** Run with the offscreen drivers; the screenshot saves at the given frame:

```bash
dotnet build motorwerk.host
SDL_VIDEO_DRIVER=offscreen SDL_AUDIO_DRIVER=dummy MOTORWERK_SCREENSHOT=60:/tmp/shot.png \
  timeout 10 motorwerk.host/bin/Debug/net10.0/Motorwerk games/rocket/rocket.csproj
```

- **Frame rate:** offscreen rendering runs unthrottled (thousands of frames a second), so choose the frame number
  accordingly.
- **Checking a screen other than the first:** switch to it in `Init` temporarily, then switch back.

Then look at the screenshot, and at `motorwerk.host/bin/Debug/net10.0/logs/motorwerk.log`. **A working game
logs:**
- `Game "<name>": ... compiled`;
- `Started "<name>"`;
- no `Not sandboxed: ...` warning (if there is one, it lists exactly which APIs to replace);
- no `Asset not found` warnings.

## Publishing

- **Just the game:** `scripts/publish-game.sh games/rocket/rocket.csproj` (or
  `scripts\publish-game.ps1 -Game ...`) writes `out/games/rocket/rocket.dll` and `rocket.zip`. Copy that folder
  into a Motorwerk install's `games/` folder, and the game appears in `Motorwerk --discover` with its title,
  version, author, description and icon.
- **A standalone build with the engine:** see `scripts/publish.sh` in `README.md`.

## Checklist before saying a game is done
- [ ] `dotnet build` of the game succeeds, with no warnings you added.
- [ ] One public `IGame`. Its `Name` and the `.csproj`'s `AssemblyTitle`/`Version`/`Authors`/`Description` are filled in.
- [ ] It runs through the host, and the log shows no `Not sandboxed` or `Asset not found` warnings.
- [ ] You checked a screenshot of each screen you built.
- [ ] Every screen works with a gamepad or keyboard alone: a button is focused, and "back" leaves the screen.
- [ ] Controller hints use `{action}` icons (or `Icon`), not button letters typed out.
- [ ] Tunable numbers are in `config.json`, and saves and settings go through `engine.Saves`/`engine.Settings`.
- [ ] A `README.md` in the game folder says how to play.
