#!/usr/bin/env bash
# Builds a ready-to-run Motorwerk for each supported platform, with every game, and zips each one up.
#
# For each runtime (default: linux-x64 and win-x64) this makes out/<rid>/ holding:
#   Motorwerk(.exe)   one self-contained file (no .NET install needed)
#   game.dll, game.zip  the main game (default: the demo), started when you run Motorwerk
#   games/<name>/     every game in the repo's games/ folder (<name>.dll + <name>.zip), listed by --discover
#   assets/, fonts/, icon/, THIRD-PARTY-NOTICES.md
# and then out/motorwerk-<version>-<rid>.zip of the whole folder.
# If the main game has assets/icon.png (or icon.ico) it becomes the Windows .exe icon.
# If ~/.ssh/brunjes_labs_codesign.pfx exists (made by scripts/make-signing-cert.sh; or the file in
# $MOTORWERK_SIGNING_PFX, password in $MOTORWERK_PFX_PASSWORD), the Windows Motorwerk.exe and every game dll are
# Authenticode-signed with it. That needs osslsigncode (sudo apt install osslsigncode). Set $MOTORWERK_TIMESTAMP_URL
# to a timestamp server (e.g. http://timestamp.digicert.com) so signatures stay valid after the certificate expires.
#
# Usage: scripts/publish.sh [--game path/to/game.csproj] [rid ...]
#   e.g. scripts/publish.sh                 (all platforms)
#        scripts/publish.sh linux-x64       (just one)
# Paths you give are relative to where you run the script.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
GAME="$ROOT/demo/demo.csproj"
RIDS=()
while [ $# -gt 0 ]; do
  case "$1" in
    --game)
      GAME="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
      shift 2
      ;;
    *)
      RIDS+=("$1")
      shift
      ;;
  esac
done
if [ ${#RIDS[@]} -eq 0 ]; then
  RIDS=(linux-x64 win-x64)
fi
cd "$ROOT"
if [ ! -f "$GAME" ]; then
  echo "Game project not found: $GAME" >&2
  exit 1
fi
if ! command -v zip > /dev/null; then
  echo "The zip command is needed to package the builds (e.g. sudo apt install zip)." >&2
  exit 1
fi
GAME_DIR="$(dirname "$GAME")"
WORK="out/obj"
VERSION="$(dotnet msbuild motorwerk/motorwerk.csproj -getProperty:Version)"
mkdir -p "$WORK"

PFX="${MOTORWERK_SIGNING_PFX:-$HOME/.ssh/brunjes_labs_codesign.pfx}"
SIGN=false
if [ -f "$PFX" ]; then
  if ! command -v osslsigncode > /dev/null; then
    echo "$PFX is there to sign with, but osslsigncode isn't installed (sudo apt install osslsigncode)." >&2
    exit 1
  fi
  SIGN=true
  echo "Signing with $PFX"
fi

# Authenticode-signs .exe and .dll files in place.
sign() {
  local file
  for file in "$@"; do
    osslsigncode sign -pkcs12 "$PFX" -pass "${MOTORWERK_PFX_PASSWORD:-}" -n "Motorwerk" -h sha256 \
      ${MOTORWERK_TIMESTAMP_URL:+-ts "$MOTORWERK_TIMESTAMP_URL"} -in "$file" -out "$file.signed"
    mv "$file.signed" "$file"
  done
}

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
  ICON_ARGS=("-p:GameIcon=$GAME_DIR/assets/icon.ico")
elif [ -f "$GAME_DIR/assets/icon.png" ]; then
  png_to_ico "$GAME_DIR/assets/icon.png" "$WORK/game-icon.ico"
  ICON_ARGS=("-p:GameIcon=$PWD/$WORK/game-icon.ico")
fi

# Games are plain .NET dlls, the same on every platform, so each is built once.
rm -rf "$WORK/game" "$WORK/games"
dotnet build "$GAME" -c Release -o "$WORK/game"
MAIN="$(dotnet msbuild "$GAME" -getProperty:AssemblyName)"
GAMES=()
for project in games/*/*.csproj; do
  [ -f "$project" ] || continue
  name="$(basename "$(dirname "$project")")"
  dotnet build "$project" -c Release -o "$WORK/games/$name"
  GAMES+=("$name:$(dotnet msbuild "$project" -getProperty:AssemblyName)")
done
if $SIGN; then
  sign "$WORK/game/$MAIN.dll"
  for entry in "${GAMES[@]}"; do
    sign "$WORK/games/${entry%%:*}/${entry#*:}.dll"
  done
fi

for RID in "${RIDS[@]}"; do
  OUT="out/$RID"
  # Start from an empty folder, so nothing left from an earlier build (or a play-through) gets packaged.
  rm -rf "$OUT"
  dotnet publish motorwerk.host/motorwerk.host.csproj -c Release -r "$RID" "${ICON_ARGS[@]}" -o "$OUT"
  # The engine and host are inside the single-file Motorwerk.exe, so signing it covers them. Linux executables
  # have no Authenticode signature.
  if $SIGN && [ -f "$OUT/Motorwerk.exe" ]; then
    sign "$OUT/Motorwerk.exe"
  fi
  cp "$WORK/game/$MAIN.dll" "$OUT/"
  if [ -f "$WORK/game/$MAIN.zip" ]; then
    cp "$WORK/game/$MAIN.zip" "$OUT/"
  fi
  for entry in "${GAMES[@]}"; do
    name="${entry%%:*}"
    assembly="${entry#*:}"
    mkdir -p "$OUT/games/$name"
    cp "$WORK/games/$name/$assembly.dll" "$OUT/games/$name/"
    if [ -f "$WORK/games/$name/$assembly.zip" ]; then
      cp "$WORK/games/$name/$assembly.zip" "$OUT/games/$name/"
    fi
  done

  # The zip holds one folder, motorwerk-<version>-<rid>/, so unzipping doesn't scatter files.
  PACKAGE="motorwerk-$VERSION-$RID"
  rm -rf "$WORK/package" "out/$PACKAGE.zip"
  mkdir -p "$WORK/package"
  ln -s "$ROOT/$OUT" "$WORK/package/$PACKAGE"
  (cd "$WORK/package" && zip -qr "$ROOT/out/$PACKAGE.zip" "$PACKAGE" -x "$PACKAGE/*.pdb")
  rm -rf "$WORK/package"
  echo "Done: $OUT and out/$PACKAGE.zip (${#GAMES[@]} games in games/)"
done
