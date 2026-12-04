# Publishes just a game (no engine): out\games\<name>\<name>.dll + <name>.zip (README.md, config.json, assets\).
# Copy that folder into a Motorwerk install's games\ folder and it shows up in discover mode (Motorwerk --discover).
# The game's .csproj must import motorwerk\build\Motorwerk.Game.targets (see demo\demo.csproj).
# Usage: scripts\publish-game.ps1 [-Game path\to\game.csproj] [-OutRoot out\games]
param([string]$Game = "demo/demo.csproj", [string]$OutRoot = "out/games")
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$Name = (dotnet msbuild $Game -getProperty:AssemblyName).Trim()
$Work = "out/obj/game-$Name"

Remove-Item $Work -Recurse -Force -ErrorAction SilentlyContinue
dotnet build $Game -c Release -o $Work
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if (-not (Test-Path "$Work/$Name.zip")) {
    Write-Error "No $Name.zip was made: does $Game import motorwerk\build\Motorwerk.Game.targets?"
    exit 1
}
$Out = Join-Path $OutRoot $Name
Remove-Item $Out -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $Out | Out-Null
Copy-Item "$Work/$Name.dll", "$Work/$Name.zip" $Out
Write-Host "Done: $Out"
