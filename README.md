# Motorwerk
A modular video game engine we are setting up to support vibe coding simple games for the kids

**Making a game with an AI agent** Point it at [AGENTS.md](AGENTS.md): it covers the project template, the engine
API, the sandbox rules, and how to build, run and check a game headless. this should let you one shot a bad version of a game and then iterate on it.

## Targets
- target: windows, and x64 linux. 
- support up to 8 controllers for local multiplayer. 
- support loading games via class libraries that implement the IGame interface by default we look for game.dll in the same folder as the engine.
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
| `demo/` | Demo game. Builds to `game.dll` + `game.zip` (its assets) and copies both next to the host. |
| `tests/` | NUnit tests (no window needed). |
| `scripts/` | `publish.sh` / `publish.ps1` build the engine for every platform with all the games, and zip each; `publish-game.sh` / `.ps1` publish just a game; `make-signing-cert.sh` makes a code-signing certificate. |

## Running
```sh
dotnet build                                   # builds engine, host and demo (demo copies into the host folder)
dotnet run --project motorwerk.host            # lists the games found (runs it directly if there is only one)
dotnet run --project motorwerk.host -- demo/demo.csproj   # compiles the game's sources with Roslyn and runs them
dotnet run --project motorwerk.host -- demo/demo.csproj --hot-reload   # rebuilds when you save; F5 swaps
dotnet run --project motorwerk.host -- --discover          # always lists the games, even when there is only one
dotnet test
scripts/publish.sh                             # every platform, every game, zipped (or: scripts\publish.ps1)
scripts/publish.sh linux-x64                   # just one platform
scripts/publish-game.sh demo/demo.csproj       # just the game: out/games/game/game.dll + game.zip
```
Publishing builds Windows (`win-x64`) and Linux (`linux-x64`) by default. For each it makes `out/<rid>/`:
- `Motorwerk(.exe)`: one self-contained file (no .NET install needed);
- `game.dll` and `game.zip`: the main game, the demo unless you pass `--game path/to/game.csproj`;
- `games/<name>/<name>.dll` and `.zip`: every project in the repo's `games/` folder, which `--discover` lists;
- the engine's `assets/`, `fonts/`, `icon/` and `THIRD-PARTY-NOTICES.md`.

Each folder is then zipped whole as `out/motorwerk-<version>-<rid>.zip`. The `.csproj` loader works in that build too.
Each platform folder is wiped and rebuilt every time, so don't keep anything of your own in `out/<rid>/`.

**Signing:** `scripts/make-signing-cert.sh [name] [folder]` makes your own certificate authority, a certificate signing
request and a code-signing certificate signed by that CA (default: `~/.ssh/brunjes_labs_*`). When
`~/.ssh/brunjes_labs_codesign.pfx` exists, publishing Authenticode-signs `Motorwerk.exe` and every game dll with it
(on Linux this needs `sudo apt install osslsigncode`; `publish.ps1` signs on Windows with no extra tools).
`MOTORWERK_SIGNING_PFX` and `MOTORWERK_PFX_PASSWORD` pick another certificate. `MOTORWERK_TIMESTAMP_URL` adds a timestamp,
so signatures outlive the certificate. Discover shows each game's signature. A game signed by your own CA reads
"not trusted" until the computer trusts your CA's `.crt`.

**Hot reload:** `--hot-reload` with relevant `.csproj` watches its folder and rebuilds in the background after updates. When the build
works, a green banner says a new version is ready. Nothing changes until you press F5 or click the banner, so players can
finish their round first; then the game restarts on the new version, keeping settings and saves. A build that fails
shows a red banner and the error is in `logs/motorwerk.log`; the running version carries on. Old versions stay in
memory until Motorwerk exits.

`Motorwerk --help` lists every option.

**Icons:** the Motorwerk gear is the default. A game overrides it using `assets/icon.png` packed into the game's zip with the rest of `assets/`.
- **Window icon:** set at runtime. `IGame.Icon` can point at another file.
- **Discover list:** shown beside the game's row. Discover uses `assets/icon.png`, never `IGame.Icon`.
- **Windows `.exe` icon:** `scripts/publish.sh` / `.ps1` turn `icon.png` (or an `assets/icon.ico`) into it.
  `publish-game` doesn't, since a game alone has no `.exe`. Linux executables have no embedded icon; the
  window icon still applies there.

To redraw the Motorwerk logo, run `python3 scripts/make-icon.py`. To redraw the controller button icons, run `python3 scripts/make-pad-icons.py`.

**Discover mode** is what Motorwerk starts in when no game is named on the command line or as `"game"` in
`motorwerk.json` (the default `game.dll` doesn't count), unless it finds only one game: then it runs that one. `--discover`
always shows it, and so does a named game that can't be found. It lists every game `.dll` in the
engine folder and in `games/` (`"gamesFolder"` in `motorwerk.json`), one subfolder deep, e.g.
`games/rocket/rocket.dll` with `games/rocket/rocket.zip`. The list shows each game's title, version, author and
description, read from the dll itself without loading it. These come from the game's `.csproj` `<AssemblyTitle>`,
`<Version>`, `<Authors>` and `<Description>`. A game with an `assets/icon.png` (in its zip, else in its assets folder) shows it beside its row. Pick one and press Play to run it. When the game quits you come back to the list; closing the window ends Motorwerk.

**Sandbox:** before any of a game's code runs, the engine reads the compiled code of the game and of the
`.dll`s beside it that it uses. Every API it calls must be on an allowlist: collections, LINQ, maths, text,
tasks, and the engine's game API (`Assets`, `Settings`, `Saves`, `Log`, ...). Files, network, processes,
reflection, native code, unsafe code and raw-path engine APIs are reported, and `Assets` paths can't leave the
game's `assets/` folder. Discover mode marks each game *Sandboxed* or *Not sandboxed, uses ...*. Playing a game
that isn't sandboxed shows a warning first and needs a second press (**Run anyway**). Games started directly
(command line or `motorwerk.json`) still run, with a warning in the log. .NET can't isolate code inside one
process, so this is a code inspection, not an OS-level sandbox: it stops games reaching files or the network
through ordinary C#, but deliberately crafted IL exploiting a runtime bug could still get past it.

**Updates:** discover mode asks GitHub (in the background, once per run) for the latest Motorwerk release. If it is
newer than the running engine, the top right corner says so, with the release's link and a **Download** button
that opens it in the browser. Being offline just means no notice. Turn it off with `"checkForUpdates": false` in
`motorwerk.json`; `"updateRepo"` says which repository to look at (default `lbrunjes/Motorwerk`). The request sends
nothing but a `Motorwerk/<version>` User-Agent. Games can't use the update check, so it isn't a way round the sandbox.

**Signatures:** discover mode shows each game's Authenticode signature (what Windows `signtool` adds):
*Signed by X* (trusted), *Signed by X, not trusted* (e.g. self-signed), *Bad signature* (the file was changed
after signing), or *Unsigned*. The check uses only built-in .NET crypto. It verifies the file hash, the signature
and the certificate chain (code-signing use, timestamps for expired certificates). It doesn't check revocation.
On Linux the system trust store may lack Microsoft's code-signing roots, so Microsoft-signed files can show as
not trusted there.

**Log:** each run writes `logs/motorwerk.log` next to the engine, and the previous run is kept as
`logs/motorwerk.previous.log`. The log has the host OS, CPU, memory and .NET runtime, the engine version,
SDL video/renderer/audio details, which game was loaded from where (and its version), controllers connecting,
warnings and crashes. Games write to it with `engine.Log.Info/Warn/Error(...)`, and those lines are tagged with
the game's name. Every line is also printed to the console.

F12 saves a screenshot. `MOTORWERK_SCREENSHOT=60:shot.png` saves one automatically on frame 60.

## Game assets
A game ships as its dll plus a zip named after it (`game.dll` → `game.zip`):

```
game.zip
├── README.md      the game's readme (engine.Assets.Readme)
├── config.json    the game's config: default values for engine.Settings
└── assets/        hero.png, sounds/coin.wav, ...
    └── icon.png   the game's icon: window icon, discover list, Windows .exe icon (optional)
```

Games make the zip by importing `motorwerk/build/Motorwerk.Game.targets` in their `.csproj`, as the demo does.
After every build it packs the project's `README.md`, `config.json` and `assets/`. Set `GameReadme` or `GameConfig`
to use other files. `engine.Settings.Get(key, fallback)` reads the player's `game.settings.json` first, then
`config.json`, then the fallback. Saving never copies `config.json`'s values into the player's file.
The demo's round length and coin bonus live in `demo/config.json`.

**Publishing just a game:** `scripts/publish-game.sh path/to/game.csproj` (or `scripts\publish-game.ps1 -Game ...`)
builds it in Release and writes `out/games/<name>/<name>.dll` + `<name>.zip`. Copy that folder into a Motorwerk
install's `games/` folder and it shows up in discover mode.

**Loading Assets**

`engine.Assets.Texture("hero.png")` looks in:

1. the game's zip (`<dll name>.zip` beside the dll; in `.csproj` mode `<AssemblyName>.zip` beside the project);
2. the game's loose `assets/` folder beside the dll or `.csproj`, so editing assets works without re-zipping;
3. the engine's `assets/` folder beside Motorwerk, for assets shared by every game;
4. the engine's stand-in for that kind of asset, with a warning in the log:

| Asset | Stand-in (`assets/defaults/`) |
| --- | --- |
| `Texture` | `missing.png`, a magenta/black checker |
| `Sound` | `missing.wav`, a short quiet blip |
| `Font` | the built-in Sarasa Gothic |
| `Text` | `missing.txt` (empty) |
| `Sheet` JSON | `missing.json`: one frame of the whole image, as an `"idle"` animation |

A missing asset never crashes the game: you see the checker or hear the blip, and the log says which file is
missing. A game can replace a stand-in by shipping its own `assets/defaults/missing.png` (and so on) in its zip.
Paths can't leave these folders (`../` and absolute paths are refused).

## Making a game
1. Make a class library that references `motorwerk/motorwerk.csproj` and imports `motorwerk/build/Motorwerk.Game.targets`
   (copy `demo/demo.csproj`). Add a `README.md`, a `config.json` for default settings, and an `assets/` folder.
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
  A pad keeps the player number its light shows (the XInput slot on Windows) when that's free, so it gets the same
  player back after it reconnects. On Windows the RawInput driver is on, so more than four Xbox-style pads work (XInput
  alone stops at four). A controller SDL doesn't recognise is logged with its GUID: add a mapping line for it to
  `gamecontrollerdb.txt` beside Motorwerk (the [SDL_GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB) format).
- **Actions** – name every input so players can rebind it: `Actions.Bind("jump", "Space", "Pad.South", "Pad.LeftY-")` sets defaults, then
  `Actions.Pressed("jump", player)`, `Value(...)` (0–1, analog for sticks), `Direction(player, "left", "right", "up", "down")` and `PressedByAnyone(...)`.
  For a controls menu, `Actions.Capture(player)` returns the key/button/stick just pressed and `Rebind(player, action, bindings)` changes one player.
  Save with `Settings.Set("bindings", Actions.Export())`; the engine loads `"bindings"` from `game.settings.json` at start-up.
  The UI uses the `ui_up`, `ui_down` and `ui_confirm` actions, which games can rebind too. The demo's Players & Controls screen shows it all.
- **Button icons** – Xbox-style controller icons, the same in every game (`assets/pad/buttons.png`). Write
  `"Press {jump} to jump"` in any `Label`, `Button` or `Checkbox` to show the button bound to an action (it follows rebinding),
  `"{Pad.South}"` for one button, or `"{Pad.DPad}"` / `"{Pad.LStick}"` for the whole D-pad or stick. The `Icon("jump")`
  component shows one on its own, and `Icons.MeasureText` measures text holding them. With no controller plugged in, an
  action shows its key instead, e.g. `[Space]`.
- **Noise** – seeded 2D simplex noise: `new Noise(42).Sample(x, y)` or `.Fractal(x * 0.01f, y * 0.01f, octaves: 5)`, both -1..1. Handy for terrain, clouds and wobble.
- **Assets** – `Assets.Texture/Font/Sound/Text/Sheet(...)` and `Assets.Exists(...)`; see *Game assets* below. Sprite sheets can be a grid, Aseprite / TexturePacker JSON, or a small hand-written JSON (see `demo/assets/hero.json`).
- **Audio** – `var coin = engine.Assets.Sound("coin.wav");` then `engine.Audio.Play(coin)` (optional volume 0–1; `engine.Audio.Volume` is the master). WAV only; any number of sounds can overlap. Without a sound device the game simply runs silent.
- **Built-in components** – `Transform`, `Velocity`, `Box`, `Sprite`, `Animator`, `Label`, `Icon`, plus the UI controls below.
- **UI controls** – `Button`, `TextInput`, `Checkbox` (tick box with a label), `Slider` (drag or nudge between
  min and max, optional step and label) and `Dropdown` (select list). Each is a component next to a `Transform`,
  and each takes an `OnClick` or `OnChange` callback. They work with the mouse, the keyboard and every controller.
  The `ui_up` / `ui_down` actions move focus, `ui_confirm` clicks, `ui_left` / `ui_right` nudge sliders, and
  `ui_cancel` closes an open list. All of these can be rebound. `UiState.ListOpen` tells a scene that Escape / B
  just closed a list, so it shouldn't also count as "back". The demo's Options screen uses all three new controls.
- **Config** – `motorwerk.json` (engine; created on first run) and `game.settings.json` in the game's folder (`Settings.Get/Set/Save`).
- **Saves** – `Saves.Save("slot1", data)` / `Saves.Load<T>("slot1")`, JSON in the per-user app-data folder.
- **Fonts** – text uses the bundled Sarasa Gothic by default. `font` in `motorwerk.json` overrides it for every game,  a game can set its own with `engine.DefaultFont = engine.Assets.Font("my.ttf")` in `Init`, or per label / `UiState.Font`.
- **Licenses** –  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). 
