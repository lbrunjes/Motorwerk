# BARRAGE

Turn-based tank artillery for 2 to 8 players (any of them can be the computer).

## How to play

Tanks take turns. On your turn:

- **Aim** with the shoulder buttons (LB / RB), or Left / Right on the keyboard. The angle is shown from 0 (flat)
  to 90 (straight up), whichever way the barrel faces.
- **Set the power** (0 to 1000) with the D-pad or left stick up and down, or Up / Down. A damaged tank can't
  fire as hard: its top power is its health as a share of full health (half health, 500 max).
- **Pick a weapon** from your inventory with D-pad left / right, or Q / E.
- **Fire** by holding **both triggers** (LT + RT). On the keyboard, press Space.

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

Choose how well CPU tanks play: **easy** fires completely at random, **normal** aims but often misjudges the
power, **hard** rarely misses and won't hit itself with a big blast.

## Setting up a game

Press **Play** on the title screen to open the **New Game** screen. Along the top choose the number of tanks
(2 to 8), the number of rounds, and the rules: level edges, wind and how well CPU tanks play. Below, each tank
has a row: type its player's name, press **Change color** to pick a different tank color (two tanks can't share
one), and switch it between **Human** and **CPU**. Everything is remembered for next time.

## Controllers

Each player uses their own controller. If a player has no controller plugged in, they use player 1's, so one
controller can be passed around. Press back twice to leave a match.

## Weapons

| Weapon | What it does |
|---|---|
| Shell | Free and unlimited. A small blast. |
| Heavy Shell | A bigger, harder-hitting blast. |
| Triple Shot | Three shells fanned out. |
| Cluster | Six small shells in a tight fan. |
| Dirt Bomb | Piles up earth instead of digging: bury an enemy or build a wall. |
| Mega Nuke | Huge blast. Expensive. |

Prices, damage and all the other numbers are in `config.json`.

Sound effects are made by `tools/make-sounds.py` (plain Python, no extra packages). Run it again after changing it:
`python3 games/barrage/tools/make-sounds.py`.
