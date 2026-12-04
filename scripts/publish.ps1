# Builds a ready-to-run folder: out\<rid>\Motorwerk.exe as a single self-contained file,
# plus game.dll, game.zip (the game's assets), the engine's assets\, fonts\, icon\ and THIRD-PARTY-NOTICES.md.
# If the game has assets\icon.png (or icon.ico) it becomes the .exe icon.
# Usage: scripts\publish.ps1 [-Rid win-x64|linux-x64] [-Game path\to\game.csproj]
param([string]$Rid = "win-x64", [string]$Game = "demo/demo.csproj")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$Out = "out/$Rid"
$Work = "out/obj"
$GameDir = Split-Path $Game
New-Item -ItemType Directory -Force $Work | Out-Null

# An .ico may simply wrap a PNG (up to 256x256): 6-byte header + 16-byte entry + the PNG bytes.
function Convert-PngToIco([string]$Png, [string]$Ico) {
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path $Png))
    $w = [int]$bytes[16] * 16777216 + [int]$bytes[17] * 65536 + [int]$bytes[18] * 256 + [int]$bytes[19]
    $h = [int]$bytes[20] * 16777216 + [int]$bytes[21] * 65536 + [int]$bytes[22] * 256 + [int]$bytes[23]
    $ms = New-Object IO.MemoryStream
    $bw = New-Object IO.BinaryWriter $ms
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
    $bw.Write([byte]($(if ($w -gt 255) { 0 } else { $w }))); $bw.Write([byte]($(if ($h -gt 255) { 0 } else { $h })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$bytes.Length); $bw.Write([uint32]22); $bw.Write($bytes)
    [IO.File]::WriteAllBytes((Join-Path (Resolve-Path $Work) (Split-Path $Ico -Leaf)), $ms.ToArray())
}

$IconArgs = @()
if (Test-Path "$GameDir/assets/icon.ico") {
    $IconArgs = @("-p:GameIcon=$(Resolve-Path "$GameDir/assets/icon.ico")")
} elseif (Test-Path "$GameDir/assets/icon.png") {
    Convert-PngToIco "$GameDir/assets/icon.png" "$Work/game-icon.ico"
    $IconArgs = @("-p:GameIcon=$(Resolve-Path "$Work/game-icon.ico")")
}

Remove-Item "$Out/assets" -Recurse -Force -ErrorAction SilentlyContinue  # only the engine's assets belong here; the game's are in game.zip
dotnet publish motorwerk.host/motorwerk.host.csproj -c Release -r $Rid @IconArgs -o $Out
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet build $Game -c Release -o "$Work/game"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
# The game's assets travel as game.zip (made by the game's build); assets\ beside the engine is the engine's own.
Copy-Item "$Work/game/game.dll" $Out
if (Test-Path "$Work/game/game.zip") { Copy-Item "$Work/game/game.zip" $Out }
Write-Host "Done: $Out"
