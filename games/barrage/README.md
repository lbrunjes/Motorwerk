# BARRAGE

Turn-based tank artillery for 2 to 8 players (any of them can be the computer).

## How to play

Tanks take turns. On your turn:

- **Aim** with the shoulder buttons (LB / RB), or Left / Right on the keyboard. The angle is shown from 0 (flat)
  to 90 (straight up), whichever way the barrel faces.
- **Set the power** (0 to 1000, starting at 200) with the D-pad or left stick up and down, or Up / Down. A damaged tank can't
  fire as hard: its top power is its health as a share of full health (half health, 500 max).
- **Wipe away dirt**: turning the barrel sweeps it through the ground like a windscreen wiper, clearing any dirt
  inside its reach. Buried by a dirt bomb? Swing the barrel back and forth to dig yourself out.
- **Pick a weapon** from your inventory with D-pad left / right, or Q / E.
- **Fire** by holding **both triggers** (LT + RT). On the keyboard, press Space.

You hear the turret turn while you aim and a blip as the power changes.

Every shot leaves a dotted trail in its player's color, so you can see where your last shot went and adjust.

Secret: a shot fired at **exactly 800** power passes straight through the ground. It can only hit tanks.

Watch the wind at the top of the screen: it pushes shells sideways. Blasts dig holes in the ground, and a tank
whose ground is blown away falls and can be hurt by the drop.

The last tank alive wins the round. After every round each player is paid, with a bonus for each enemy tank they
blew up and another for winning. Spend it in the armory before the next round.

## Level edges

On the New Game screen, choose what happens when a shell reaches the side of the screen:

- **Open**: it flies off and is gone.
- **Wrap**: it comes back in on the other side (the edges are drawn dashed).
- **Rubber walls**: it bounces off (the walls are drawn as solid pink bars).
- **Random**: a different one each round.

The current rule is shown in the top right corner during a round.

## Wind

On the New Game screen choose **no wind**, wind that **changes each round** (then stays the same all round), or
wind that **changes each shot**.

## CPU tanks

Each CPU tank has its own level, set beside it on the New Game screen: **easy** fires completely at random,
**normal** aims but often misjudges the power, **hard** rarely misses and won't hit itself with a big blast.

## Setting up a game

Press **Play** on the title screen to open the **New Game** screen. Along the top choose the number of tanks
(2 to 8), the number of rounds, and the rules: level edges and wind. Below, each tank has a row: type its
player's name, press **Color** to pick a different tank color (two tanks can't share one), press **Tank** to
pick how it looks (Classic, Heavy, Scout, Dome or Artillery; only the looks change), and switch it between
**Human** and **CPU**. A CPU tank also gets a button for its level. Everything is remembered for next time.

## Controllers

Each player uses their own controller. If a player has no controller plugged in, they use player 1's, so one
controller can be passed around. Press back twice to leave a match.

## Weapons

| Weapon | What it does |
|---|---|
| Shell | Free and unlimited. A small blast. |
| Heavy Shell | A bigger, harder-hitting blast. |
| Bouncer | Bounces off the ground up to three times before it goes off. Good for reaching behind hills. |
| Triple Shot | Three shells fanned out. |
| Splitter | Breaks into five shells at the top of its flight, raining down over a wide area. |
| Cluster | Six small shells in a tight fan. |
| Confetti Bomb | Goes off, then throws eight smaller bomblets into the air. |
| Dirt Bomb | Piles up earth instead of digging: bury an enemy or build a wall. |
| Mega Nuke | Huge blast. Expensive. |

## Parachutes

Buy parachutes in the armory. When your tank starts a fall long enough to hurt, a parachute opens by itself and
the tank drifts down safely, with no fall damage. Each parachute works once. How many you have left is shown at the
top of the screen on your turn.

Prices, damage and all the other numbers are in `config.json`.

Sound effects are made by `tools/make-sounds.py` (plain Python, no extra packages). Run it again after changing it:
`python3 games/barrage/tools/make-sounds.py`.
