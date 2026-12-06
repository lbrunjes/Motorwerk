# //SLASH//

A left-to-right platform shooter for 1 to 8 players. Run, jump, duck, slash and shoot your way to the exit
teleporter.
Then build your own levels in the level editor.

## Playing

| Move | Keyboard | Gamepad |
|---|---|---|
| Run | A / D or ← / → | Left stick or D-pad |
| Jump | Space or Z | A |
| Duck | S or ↓ (on the ground) | Down |
| Slash (melee) | K or C | Y |
| Shoot | J, X or left mouse button (hold to keep firing) | X |
| Aim | mouse (player 1) | right stick |
| Climb a ladder | W / S or ↑ / ↓ | Up / Down |
| Go through a door | W or ↑ in front of it | Up |
| Drop through a one-way floor | Down + Jump | Down + A |
| Back to the menu (press twice; on the title screen this quits) | Esc | B or Back |

- Player 1 uses the keyboard or the first gamepad. Plug in more gamepads and more players join straight away.
- Shots go where you aim: push the right stick, or (player 1) point the mouse, and a crosshair shows where.
  Let go of the stick, or leave the mouse alone for a few seconds, and you shoot straight ahead again.
  Aiming behind you turns you round.
- Everyone has 3 hearts. Monsters, monster bullets and spikes take a heart; falling down a pit takes them all.
  You come back after 2 seconds next to the player who has got furthest.
- If every player still in the level is down at once, it's **wiped out**: a sad trombone plays and the level
  starts again from the top (kills made on that attempt don't count).
- Ducking dodges turret bullets. Slashing hits twice as hard as a bullet and knocks monster bullets out of the air.
- **Crates** are solid: stand on them, or smash them open (3 bullets, and a slash counts as 2).
- **Barrels** explode when shot or slashed. The blast hurts every monster and player close by (players who are
  already teleported out are fine), smashes crates, and sets off other barrels, so they can go up in a chain.
- Anyone left behind when the screen scrolls is brought up to the leader.
- Everyone beams in on the **start teleporter** (and beams back in next to the leader after dying). While the
  beam is materialising you're frozen and can't be hurt.
- Step onto the **EXIT teleporter** to beam out: you're home and **safe**. The level is finished when everyone is
  home, or 15 seconds after the first player gets there.
- Every level has its own scenery: hills made from noise, seeded by the level's name.

### Controls screen
Pick **Controls** on the title screen to change any key or button. There's a row for each connected player, and a
row for the level editor's own controls. Choose a control, then press the key, button or stick direction you want.
**Reset all** puts everything back. Changes are saved straight away.

### Monsters
- **Turret**: stays put and shoots at the nearest player every 5 seconds.
- **Walker** (orange): walks until it hits a wall, and walks right off edges.
- **Patroller** (red with a helmet): hops back and forth. It looks before each hop, and at an edge or a wall it
  stops, looks round, and turns back.
- **Drone** (grumpy, with propellers): flies after the nearest player, hovering just above and in front of them, and
  breathes a fireball at them every 2.5 seconds. Floors don't stop it, walls do.

### Sprites
Everything that moves is a pixel-art sprite sheet, drawn twice as big, with 5 frames for each action:
- Monsters, in `assets/monsters/` (24x24 frames): turret *idle, shoot, hurt, die*; walker *walk, fall, hurt, die*;
  patroller *hop, turn, hurt, die*; drone *fly, shoot, hurt, die*.
- Players, in `assets/hero/` (48x32 frames, one sheet per player colour, `p1.png` to `p8.png`, sharing `hero.json`):
  *idle, run, jump, fall, duck, climb, slash, hurt, die, warpin, warpout* (teleporting: the player tints cyan,
  breaks into scanlines and collapses into a beam; *warpin* is the same frames backwards), plus *gun*, which is drawn on its own and turned to
  point where the player aims (its later frames are the muzzle flash).

They are drawn by a script: change `tools/make-sprites.py` and run `python3 games/slash/tools/make-sprites.py`
from the repo root to make them again (it needs only Python). Each sheet's `.json` lists its animations and
frame times.

### Power-ups
- **+ Heart**: one more heart (up to 5).
- **R Rapid fire**, **S Spread shot** (three bullets at once), **J Double jump** (jump again in mid-air):
  each lasts 15 seconds.

### Sounds
Every action has a retro sound effect: shooting, slashing, jumping, getting hurt, doors, power-ups, monsters
shooting, hits and kills, crates, barrels exploding, teleporting in and out, clearing a level, and
being wiped out. They're `.wav` files
in `assets/sounds/`, made by a small synth script: change `tools/make-sounds.py` and run
`python3 games/slash/tools/make-sounds.py` from the repo root to make them again (it needs only Python).

## Level editor

Pick **Level Editor** on the title screen to choose a level, make a new one or delete one.

The toolbar along the top (it moves to the bottom when you're working near the top) can be clicked:
- **Tools**: **Pen** paints one tile at a time, **Box** fills the rectangle you drag out, **Fill** fills the patch
  of matching tiles you click, and **Pick** makes the tile you click the brush. **Undo** takes back the last change.
- **Brushes**: every tile, monster and power-up, and the eraser.
- **Info** opens the level's details: its **name**, its **author** and its **scenery** (Auto picks one from the
  name). The panel can also test the level or save and exit.
- **Test** plays the level (saving first). **Exit** saves and goes back to the level list.

The status line shows the tool, brush and cursor position, or what the mouse is pointing at.

| | Keyboard | Gamepad | Mouse |
|---|---|---|---|
| Move the cursor | arrows / WASD | stick / D-pad | move |
| Use the tool | Space | A | left button |
| Erase | K | Y | right button |
| Pick the brush under the cursor | J | X | middle button |
| Previous / next brush | Q / E | LB / RB | click the toolbar |
| Next tool | T | press left stick | click the toolbar |
| Undo | U / Backspace | press right stick | click Undo |
| Test the level | F5 | Start | click Test |
| Level info, test, save and exit | Esc | B / Back | click Info |

The level grows to the right as you move past its end. There can only be one start teleporter: painting a new one moves it.
Doors work in pairs (more exactly, each door leads to the next door along, and the last one back to the first).
Doors and both teleporters are two tiles tall, so leave room above them.

### Where the levels live

Levels are kept as JSON in the game's settings file under `"levels"`, so they can be edited by hand too. Each level
has a `Name`, an `Author`, a `Theme` (`Auto`, `Day`, `Sunset`, `Night` or `Cave`) and `Rows`: 18 strings, one per row,
top to bottom:

```
.  empty      #  floor        =  one-way floor   H  ladder      /  ramp up    \  ramp down
D  door       @  start teleporter                 ^  spikes          E  exit teleporter
C  crate      B  barrel
T  turret     W  walker       P  patroller       F  drone
h  heart      r  rapid fire   s  spread shot     j  double jump
```

The nine starting levels come from `config.json`, along with the speeds and timings under `"tuning"`
(`PatrolHop` and `PatrolRest` set how high the patroller hops and how long it waits between hops;
`CrateHp`, `BlastRadius` and `BlastDamage` set how tough crates are and how big a barrel's bang is).
Once the editor saves, the settings file's list replaces them.
