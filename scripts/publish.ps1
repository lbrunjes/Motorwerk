# Builds a ready-to-run Motorwerk for each supported platform, with every game, and zips each one up.
#
# For each runtime (default: win-x64 and linux-x64) this makes out\<rid>\ holding:
#   Motorwerk(.exe)   one self-contained file (no .NET install needed)
#   game.dll, game.zip  the main game (default: the demo), started when you run Motorwerk
#   games\<name>\     every game in the repo's games\ folder (<name>.dll + <name>.zip), listed by --discover
#   assets\, fonts\, icon\, THIRD-PARTY-NOTICES.md
# and then out\motorwerk-<version>-<rid>.zip of the whole folder.
# If the main game has assets\icon.png (or icon.ico) it becomes the .exe icon.
# If ~\.ssh\brunjes_labs_codesign.pfx exists (made by scripts/make-signing-cert.sh; or the file in
# $env:MOTORWERK_SIGNING_PFX, password in $env:MOTORWERK_PFX_PASSWORD), Motorwerk.exe and every game dll are
# Authenticode-signed with it (Windows PowerShell's Set-AuthenticodeSignature). Set $env:MOTORWERK_TIMESTAMP_URL to a
# timestamp server (e.g. http://timestamp.digicert.com) so signatures stay valid after the certificate expires.
#
# Usage: scripts\publish.ps1 [-Game path\to\game.csproj] [-Rid win-x64,linux-x64]
# Paths you give are relative to where you run the script.
param([string]$Game = "", [string[]]$Rid = @("win-x64", "linux-x64"))
$ErrorActionPreference = "Stop"
$Repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$Game = if ($Game) { [IO.Path]::GetFullPath((Join-Path (Get-Location) $Game)) } else { Join-Path $Repo "demo/demo.csproj" }
Set-Location $Repo
if (-not (Test-Path $Game)) { Write-Error "Game project not found: $Game" }
$GameDir = Split-Path $Game
$Work = "out/obj"
New-Item -ItemType Directory -Force $Work | Out-Null
$Version = dotnet msbuild motorwerk/motorwerk.csproj -getProperty:Version
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$Pfx = if ($env:MOTORWERK_SIGNING_PFX) { $env:MOTORWERK_SIGNING_PFX } else { Join-Path $HOME ".ssh/brunjes_labs_codesign.pfx" }
$Certificate = $null
if (Test-Path $Pfx) {
    if (-not (Get-Command Set-AuthenticodeSignature -ErrorAction SilentlyContinue)) {
        Write-Error "$Pfx is there to sign with, but Set-AuthenticodeSignature needs Windows."
    }
    $Password = if ($env:MOTORWERK_PFX_PASSWORD) { $env:MOTORWERK_PFX_PASSWORD } else { "" }
    $Certificate = New-Object Security.Cryptography.X509Certificates.X509Certificate2 ((Resolve-Path $Pfx).Path, $Password)
    Write-Host "Signing with $Pfx"
}

# Authenticode-signs .exe and .dll files in place.
function Sign-Files([string[]]$Files) {
    foreach ($file in $Files) {
        $options = @{ FilePath = $file; Certificate = $Certificate; HashAlgorithm = "SHA256"; IncludeChain = "All" }
        if ($env:MOTORWERK_TIMESTAMP_URL) { $options.TimestampServer = $env:MOTORWERK_TIMESTAMP_URL }
        $result = Set-AuthenticodeSignature @options
        if ($result.Status -notin "Valid", "UnknownError") { Write-Error "Couldn't sign ${file}: $($result.StatusMessage)" }
    }
}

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

# Games are plain .NET dlls, the same on every platform, so each is built once.
Remove-Item "$Work/game", "$Work/games" -Recurse -Force -ErrorAction SilentlyContinue
dotnet build $Game -c Release -o "$Work/game"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$Main = dotnet msbuild $Game -getProperty:AssemblyName
$Games = @()
foreach ($project in Get-ChildItem games/*/*.csproj -ErrorAction SilentlyContinue) {
    $name = $project.Directory.Name
    dotnet build $project.FullName -c Release -o "$Work/games/$name"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    $Games += [pscustomobject]@{ Name = $name; Assembly = (dotnet msbuild $project.FullName -getProperty:AssemblyName) }
}
if ($Certificate) {
    Sign-Files (@("$Work/game/$Main.dll") + ($Games | ForEach-Object { "$Work/games/$($_.Name)/$($_.Assembly).dll" }))
}

foreach ($r in $Rid) {
    $Out = "out/$r"
    # Start from an empty folder, so nothing left from an earlier build (or a play-through) gets packaged.
    Remove-Item $Out -Recurse -Force -ErrorAction SilentlyContinue
    dotnet publish motorwerk.host/motorwerk.host.csproj -c Release -r $r @IconArgs -o $Out
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    # The engine and host are inside the single-file Motorwerk.exe, so signing it covers them.
    if ($Certificate -and (Test-Path "$Out/Motorwerk.exe")) { Sign-Files @("$Out/Motorwerk.exe") }
    Copy-Item "$Work/game/$Main.dll" $Out
    if (Test-Path "$Work/game/$Main.zip") { Copy-Item "$Work/game/$Main.zip" $Out }
    foreach ($g in $Games) {
        New-Item -ItemType Directory -Force "$Out/games/$($g.Name)" | Out-Null
        Copy-Item "$Work/games/$($g.Name)/$($g.Assembly).dll" "$Out/games/$($g.Name)"
        if (Test-Path "$Work/games/$($g.Name)/$($g.Assembly).zip") { Copy-Item "$Work/games/$($g.Name)/$($g.Assembly).zip" "$Out/games/$($g.Name)" }
    }

    # The zip holds one folder, motorwerk-<version>-<rid>\, so unzipping doesn't scatter files.
    $Package = "motorwerk-$Version-$r"
    Remove-Item "$Work/package", "out/$Package.zip" -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force "$Work/package" | Out-Null
    Copy-Item $Out "$Work/package/$Package" -Recurse
    Get-ChildItem "$Work/package/$Package" -Recurse -Filter *.pdb | Remove-Item
    Compress-Archive -Path "$Work/package/$Package" -DestinationPath "out/$Package.zip"
    Remove-Item "$Work/package" -Recurse -Force
    Write-Host "Done: $Out and out/$Package.zip ($($Games.Count) games in games\)"
}
