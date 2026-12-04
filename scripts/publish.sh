#!/usr/bin/env bash
# Builds a ready-to-run folder: out/<rid>/Motorwerk(.exe) as a single self-contained file,
# plus game.dll, assets/, fonts/, icon/ and THIRD-PARTY-NOTICES.md beside it.
# If the game has assets/icon.png (or icon.ico) it becomes the Windows .exe icon.
# Usage: scripts/publish.sh [linux-x64|win-x64] [path/to/game.csproj]
set -euo pipefail
cd "$(dirname "$0")/.."
RID="${1:-linux-x64}"
GAME="${2:-demo/demo.csproj}"
GAME_DIR="$(dirname "$GAME")"
OUT="out/$RID"
WORK="out/obj"
mkdir -p "$WORK"

# An .ico may simply wrap a PNG (up to 256x256): 6-byte header + 16-byte entry + the PNG bytes.
png_to_ico() {
  local w h size
  w=$(od -An -tu4 --endian=big -j16 -N4 "$1" | tr -d ' ')
  h=$(od -An -tu4 --endian=big -j20 -N4 "$1" | tr -d ' ')
  size=$(stat -c%s "$1")
  (( w > 255 )) && w=0; (( h > 255 )) && h=0   # 0 means 256
  le32() { printf "\\x%02x\\x%02x\\x%02x\\x%02x" $(($1 & 255)) $(($1 >> 8 & 255)) $(($1 >> 16 & 255)) $(($1 >> 24 & 255)); }
  {
    printf '\x00\x00\x01\x00\x01\x00'
    printf "$(printf '\\x%02x\\x%02x' "$w" "$h")\\x00\\x00\\x01\\x00\\x20\\x00"
    printf "$(le32 "$size")$(le32 22)"
    cat "$1"
  } > "$2"
}

ICON_ARGS=()
if [ -f "$GAME_DIR/assets/icon.ico" ]; then
  ICON_ARGS=("-p:GameIcon=$PWD/$GAME_DIR/assets/icon.ico")
elif [ -f "$GAME_DIR/assets/icon.png" ]; then
  png_to_ico "$GAME_DIR/assets/icon.png" "$WORK/game-icon.ico"
  ICON_ARGS=("-p:GameIcon=$PWD/$WORK/game-icon.ico")
fi

dotnet publish motorwerk.host/motorwerk.host.csproj -c Release -r "$RID" "${ICON_ARGS[@]}" -o "$OUT"
dotnet build "$GAME" -c Release -o "$WORK/game"
cp "$WORK/game/game.dll" "$OUT/"
if [ -d "$GAME_DIR/assets" ]; then
  rm -rf "$OUT/assets" && cp -r "$GAME_DIR/assets" "$OUT/assets"
fi
echo "Done: $OUT"
