#!/usr/bin/env bash
# Publishes just a game (no engine): out/games/<name>/<name>.dll + <name>.zip (README.md, config.json, assets/).
# Copy that folder into a Motorwerk install's games/ folder and it shows up in discover mode (Motorwerk --discover).
# The game's .csproj must import motorwerk/build/Motorwerk.Game.targets (see demo/demo.csproj).
# Usage: scripts/publish-game.sh [path/to/game.csproj] [output folder, default out/games]
# Paths you give are relative to where you run the script; the defaults are relative to the repo.
set -euo pipefail
absolute() {
  case "$1" in
    /*) echo "$1" ;;
    *) echo "$PWD/$1" ;;
  esac
}
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GAME="$(absolute "${1:-$ROOT/demo/demo.csproj}")"
OUT_ROOT="$(absolute "${2:-$ROOT/out/games}")"
cd "$ROOT"
if [ ! -f "$GAME" ]; then
  echo "Game project not found: $GAME" >&2
  exit 1
fi
if ! NAME="$(dotnet msbuild "$GAME" -getProperty:AssemblyName)"; then
  echo "$NAME" >&2
  exit 1
fi
WORK="out/obj/game-$NAME"

rm -rf "$WORK"
dotnet build "$GAME" -c Release -o "$WORK"
if [ ! -f "$WORK/$NAME.zip" ]; then
  echo "No $NAME.zip was made: does $GAME import motorwerk/build/Motorwerk.Game.targets?" >&2
  exit 1
fi
OUT="$OUT_ROOT/$NAME"
rm -rf "$OUT" && mkdir -p "$OUT"
cp "$WORK/$NAME.dll" "$WORK/$NAME.zip" "$OUT/"
echo "Done: $OUT"
