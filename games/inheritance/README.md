# INHERITANCE

You were the heir to Aurum Holdings. Tonight Vanta Dynamics' gunships burned the family tower and shot your
air car out of the sky. You lived. Survive the Ninth Ward, find out who gave the order, and make them pay:
with a gun, by bankrupting them, or by telling the whole city what they did.

## Playing

1. **New game:** build your heir with creation points: four stats, perks and flaws, then skill ranks.
   Spend the family's last money on a loadout that fits in your pack. Wealth gives you more money.
2. Watch your car go down (any button skips), then wake in the wreckage.
3. Explore. Every door, grate and fire escape leads somewhere. The city is built as you go, and each place
   stays the same once you've seen it. Talk to people, ask about anyone and anything you've heard of, take
   work, trade and haggle, and search, loot and hack.
4. Fights run in real time, one game second per tick. **Pause** at any time to give orders: attack, all-out
   attack, aim, all-out defense, take cover, follow, hold, or use an item. You can still steer the heir directly. Pick hit locations too. Orders repeat every
   second until you change them.
5. The **journal** shows your leads, the people you know and how they feel about you, the lore you've
   uncovered, and your *path*: what your choices so far have made of you. The story reacts to that path.
   Violence brings more killers. Charm brings allies. Greed brings deals.

**The rules.** Every check is a d100 roll against a chance in percent: roll it or under. 01–05 always
succeed and 96–00 always fail. Half the chance or under is a *hard* success and a tenth is a *critical*.
Skills start at half their stat and gain 10% a rank. In a fight, a hard hit lands more of a burst, and a
dodge or parry must match the attack's grade to stop it. Armour is taken off each hit, and criticals go
straight through.

There are three ways to win: **blood** (kill Vanta's CEO), **ruin** (wreck their money) and **exposure**
(leak the truth). Each takes three stages, and each stage's target turns up only once you've explored a few
more of the city. A target who escapes a fight goes to ground somewhere like the place they fled, and drops
whatever you were after as they run. Vanta notices every stage you finish, whichever route you take. You lose
if you die.

Wounds heal slowly on their own when you're out of a fight (1 HP every few minutes). Medkits and a doc are
faster. Two family drones survive the crash and fight beside you; the Ally (Drone) perk adds one more.

| Action | Keyboard | Pad |
|---|---|---|
| Move | WASD / arrows | left stick / d-pad |
| Interact (talk, search, pick up, travel) | E | A |
| Attack nearest / current target | F | X |
| Next target | Tab | RB |
| Pause and give orders | Space | Start |
| Gear (inventory) | I | Y |
| Journal | J | LB |
| Menu (save, quit) | Escape | Back |
| In gear: rotate / use / inspect / haggle / drop | R / U / Q / H / X | RS / LS / – |

**Co-op:** players 2–8 press Start on their pad to take over one of the heir's drones, and Start again to
hand it back to the AI. A drone's pilot steers it and uses attack and target. Interact switches it between
following and holding position. Drones nobody is flying follow and fight on their own.

Up to three save slots. Each save is a plain JSON file in the game's save folder (shown on the title screen).
The game saves when you travel, when you die or win, and from the menu. Saves from older versions are
upgraded automatically when loaded, and a `_bak` copy of the slot is kept first.

## Tuning

`config.json` holds the tunable numbers: combat tick length, walking speed, starting points and money,
the director's pacing, auto-pause rules and zoom. Players' own changes go to their settings file. The ones
that matter most for difficulty:

- `HealMinutes`: game minutes per HP of natural healing out of combat.
- `LeadPlaces`: how many new places the city must grow by, per stage, before a revenge target appears.
- `StageNoise`: how much each finished revenge stage adds towards Vanta's heat. At heat 3 their guards
  shoot on sight.

## For developers

The game runs in the engine's sandbox, so you can run it straight from its project (with hot reload) or
from its built dll:

```sh
motorwerk.host/bin/Debug/net10.0/Motorwerk games/inheritance/inheritance.csproj --hot-reload
```

To jump straight to a screen with a throwaway "dev" save and a default heir, put
`{ "devScene": "explore" }` in `game.settings.json` beside the game. The scene can be `create`, `cutscene`,
`explore`, `inventory`, `talk`, `journal`, `orders`, `menu` or `end`, or one of the ending cutscenes:
`ending-blood`, `ending-ruin`, `ending-exposure` or `death`. Add `"devTime": 20` to start a cutscene that many
seconds in. Delete the settings to get the title back.

**Cutscenes.** The intro plays after character creation. An ending plays when the heir wins (one for each
revenge route) or dies, and then the end screen follows. The scripts are data in `Scenes/Cutscenes.cs`: a
list of timed lines, each with a speaker. Narration, title cards and the news feed have their own styles; any
other speaker is a character. Lines are written from the save, so they use the heir's name, the two
corporations, the family drones that survived the crash and the plot's witness. `CutsceneScene` stages each
script in shots. It uses the layered skies (lit, blacked out, dawn), the towers, the air car and the gunships
that the Baker draws in `tools/Baker/ArtCutscene.cs`.

**Art and the starting world** are made by a build-time C# tool in `tools/Baker`. It draws every sprite sheet
into `assets/sheets/` and bakes the starting district into `assets/world/start.json`. Its output is
committed, and it is deterministic: running it again gives the same files.

**Greebles** break up the tile grid: small details such as manholes, drains, patched slabs, weeds and cable
runs on floors, and AC units, posters, lamps, pipes and moss on walls (`assets/sheets/greebles.png`).
`TileDetail.Greebles` scatters them from the place's seed, so a place looks the same on every visit. Each
biome has its own set and density. Floor greebles are turned to any of 8 orientations and nudged off the grid
over open floor. Wall greebles go on walls whose face shows. The scene draws them between the tiles and the
decals. To add one, append its name to `Sheets.FloorGreebles` or `Sheets.WallGreebles`, draw it in
`tools/Baker/ArtGreebles.cs`, and list it in a biome's set.

```sh
dotnet run --project games/inheritance/tools/Baker              # everything
dotnet run --project games/inheritance/tools/Baker -- "" art    # sheets only ("" = default assets folder)
dotnet run --project games/inheritance/tools/Baker -- "" world  # start.json only
dotnet run --project games/inheritance/tools/Baker -- "" bench  # time new games, place generation and saving
dotnet run --project games/inheritance/tools/Baker -- "" playtest 1 20  # bots play 20 runs of each of 5 builds
dotnet run --project games/inheritance/tools/Baker -- "" squads 1       # 200 scripted fights per build and scenario
```

**Balancing.** The `playtest` command plays the game's real systems headless, with no rendering. Five
heirs take part: a gunslinger, a bruiser, a talker, a netrunner and a balanced build. The bot explores,
fights as the scene's AI does, loots, heals, rests, shops and follows the revenge plot until it wins, dies
or reaches 72 game hours. With a batch count it prints one summary row per build: win and death rates,
hours, places, fights, heat and kill squads. Without one it prints each run's log. Set `PLAYTEST_DEBUG=1`
to also see quest state and shop decisions. Use `squads` to tune single fights.

**The rules engine** (`Rules/`) is data first. `assets/data/rules.json` defines the stats, the derived values
(hit points, dodge, grit, move, carry, ...) as weighted sums of stats, the damage types, the hit locations and
the creation costs. `skills.json`, `traits.json` and `items.json` build on it:
- Every value has an id, and `sheet.Value(book, id)` works out any of them: a stat, a derived value or a
  skill's chance. A new derived value or skill is just a line of JSON.
- Traits (per level) and items grant `"mods"` to any id: `{ "dodge": 10 }`, `{ "hacking": 20 }`.
- Rules that modifiers can't express are C# **hooks** in `Rules/Hooks.cs`, registered by id. A trait
  turns one on with `"hook": "id"`. `OnRoll` hooks can change a check's result (Luck rerolls fumbles) and
  `OnWound` hooks can change a wound (Hard to Kill keeps you standing).
- `Rolls.Check(sheet, book, id, chance, dice)` is the one place checks are rolled, so hooks see every check.

**The save format.** A save is a `SaveData` (`Data/SaveData.cs`): one list per kind of row in
`Data/Entities.cs`. The whole world is held in memory while playing, and `engine.Saves` writes it as JSON at
save points. To change the format:
- **Adding a field** needs nothing else. Older saves get the field's default when loaded.
- **Renaming or reshaping** something: raise `Store.CurrentVersion` and add a step to `Store.Upgrade`
  (`if (data.Version < 2) { ... }`). Old saves are copied to `<slot>_bak` before they are upgraded.
- **Rebake** `start.json` afterwards (the `world` command above).

**Randomness has two sources:**
- **Seeded (`Seed`, `Rng`).** Everything about what a thing *is* and how it looks: names, faces, tile
  detail, places and backstory. It is derived from the world seed, the thing's id and the player's path, so
  the same save always shows the same place.
- **Rolled (`Dice`).** What *happens*: skill rolls, combat, haggling, loot chances and the director's
  timing. This is truly random, so no two fights go the same way.

**Tests:** `dotnet test games/inheritance/tests`.
