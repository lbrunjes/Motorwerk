# Platformer

A local co-op platformer for up to 8 players, with a built-in level editor. This is the Motorwerk version of
the web game in `~/src/platormer`. It has the same levels, physics, tiles and sounds, but runs on the engine
and keeps its levels in the game's save folder instead of a web server's database.

Run it from the repository root:

```bash
motorwerk.host/bin/Debug/net10.0/Motorwerk games/platformer/platformer.csproj
```

## Playing

Everyone has to reach a goal flag to finish a level. Once everyone is there, the finishing order shows for a few
seconds and the next level starts. Players can join or leave at any time. Pads join by pressing jump, and two
players can share the keyboard.

| | Controller | Keyboard 1 | Keyboard 2 |
|---|---|---|---|
| Move | Left stick / d-pad | A, D | Left, Right |
| Jump (and join) | A | W or Space | Up |
| Drop through a platform | Down + jump | S + jump | Down + jump |
| Climb a ladder | Up / down | W / S | Up / Down |
| Use (levers) | B | E | Return |
| Throw a teammate | X | F | Right Shift |
| Rename | Y | R | Period |
| Change colour | LB / RB | Q | Slash |
| Levels menu | Start | Tab | |
| Leave | Back | Escape | Backspace |

- Use **M** to mute (remembered between runs) and **F2** to list the connected controllers.
- **Checkpoints** save where you respawn when you hit spikes or fall off. Each one is marked in the colours of
  the players who have touched it.
- **Levers** switch the red and blue blocks: red is solid while the lever is off, blue while it is on.
- **Elevators** rise to the next platform stop and come back. **Moving platforms** run sideways between stops.
- **Crates** can be pushed and stood on.
- **Throwing:** stand next to a teammate and throw them up to a ledge they can't jump to.
- Holding any four buttons at once makes you grow.

## Level editor

Open it with **Level editor** in the top right corner of the screen, or with **Edit this level** / **New level**
in the levels menu. Everything in the editor works with the mouse, the keyboard or a controller.

| | Mouse | Keyboard | Controller |
|---|---|---|---|
| Paint the chosen tile | Left drag | Return (hold and move to draw a line) | A |
| Erase | Right drag | Delete | X |
| Fill a rectangle | Shift + drag | R, move, R | Y, move, Y |
| Pick the tile under the cursor | Alt + click | P | Left stick click |
| Choose a tile | Click the palette | 0–9, E, ], [, C, M, X, L, or Page Up / Page Down | LB / RB |
| Move the cursor | | Arrow keys | Left stick / d-pad |
| Zoom | Wheel | = / − | Triggers |
| Pan | Middle drag, or Space + drag | | Right stick |
| Fit the level in view | | F | Right stick click |
| Undo / redo | | Ctrl+Z / Ctrl+Y | Back (undo) |
| Save | | Ctrl+S | |
| Menu | | Escape | Start |

- The header also has buttons for the grid, previewing the lever's on state, help, **Save** and **Save & Play**.
- The menu (Escape or Start) can rename and resize the level, save a copy, load or delete another level, start
  a new one, or go back to the game.
- **Resizing** keeps the bottom-left corner. Sizes can be 4 to 1000 tiles each way.
- **Level names** must be unique.
- A level needs at least one spawn. Players use the spawns in order, and extras go on the last one.

## Where levels live

Levels are save games: each one is a JSON file in the game's save folder (`~/.config/motorwerk/Platformer/` on
Linux). The first time the game runs, it copies in the levels from `assets/levels/`, in the order of
`assets/levels/index.json`.

The game finds levels in two places:

- **The list.** `levels.json` keeps the play order. Levels made in the editor are saved as `level-<id>.json`.
- **The folder.** Any level file copied into the folder joins the end of the list the next time the level list is
  read, for example when the levels menu opens. This works for a level exported from the web version or one
  copied from another player.
  - The level keeps its file: saving it in the editor writes back to that file, and deleting it deletes that file.
  - Its file name may only use letters, digits, `-` and `_` (`castle.json`, not `My Castle.json`).
  - Don't name it `levels.json`, because that file is the list.

To export a level, copy its file out of the folder. Removing a level's file takes it off the list. Deleting the
whole folder brings back the original levels.

A level file uses the web version's format, and its keys can be in any case:

```json
{ "Format": "platformer-level", "Version": 1, "Name": "Meadow", "Width": 64, "Height": 22, "Rows": ["000…", "…"] }
```

- `Rows` start with the top row, and each character is one tile, written in base 36.
- A file with problems is skipped, and the log says why: for example rows of the wrong length, or a size
  outside 4–1000.
- A copied-in level can have the same name as one already on the list, but you have to rename one of them before
  the editor will save it.

## Tuning

The physics numbers (speeds, gravity, jump height, coyote time, throw strength and so on) are in `config.json`
under `"tuning"`. They match the web version. Change a number there and restart to try it.

## Sounds

The sounds are synthesized, like the web version's Web Audio sounds, and baked into `assets/sfx/*.wav` by a
small tool:

```bash
dotnet run --project games/platformer/tools/SfxBaker
```

- `tools/SfxBaker/Sounds.cs` has one function per sound and follows the web version's `sound.js`.
- Every player slot has its own pitch, so each one has its own jump, step, landing, checkpoint, goal and throw
  clips.
- The engine can't loop or stop a sound, so the looping sounds are short clips started again while they should
  keep going: the elevator screech every 0.3 s, and the crate scrape every 0.16 s.
- The output is the same on every run.

## Icon

`assets/icon.png` is the picture next to the game in the engine's game list. It shows player 1 jumping for the
goal flag while player 2 waits on the grass. `tools/make-icon.py` draws it in the game's own colours, with no
dependencies:

```bash
python3 games/platformer/tools/make-icon.py
```
