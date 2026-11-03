# Launches the game (or the Godot editor with -Editor).
#   .\play.ps1                 play a new random world
#   .\play.ps1 -Seed 42        play a specific world
#   .\play.ps1 -Editor         open the project in the Godot editor
#   .\play.ps1 -Agents         a world of individual people (agent simulation)
#   .\play.ps1 -Sandbox        one village of individual people, nothing else
param(
    [switch]$Editor,
    [switch]$Agents,
    [switch]$Sandbox,
    [UInt64]$Seed = 0
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

# Find a .NET SDK: the copy inside tools\ first (always visible), then the usual install locations.
$dotnetCandidates = @(
    (Join-Path $root 'tools\dotnet'),
    (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'),
    (Join-Path $env:ProgramFiles 'dotnet')
)
$dotnetRoot = $dotnetCandidates | Where-Object { Test-Path (Join-Path $_ 'dotnet.exe') } | Select-Object -First 1
if ($dotnetRoot) {
    $env:DOTNET_ROOT = $dotnetRoot
    $env:PATH = "$dotnetRoot;$env:PATH"
} elseif (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 8 SDK not found. Install it (winget install Microsoft.DotNet.SDK.8) or unpack it into tools\dotnet."
}

$godot = Get-ChildItem (Join-Path $root 'tools\godot') -Recurse -Filter 'Godot_v*_mono_win64.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $godot) { throw "Godot .NET not found under tools\godot. See README for the download." }

Write-Host "Building C# scripts..."
Push-Location (Join-Path $root 'godot')
try {
    dotnet build ChronicleLands.csproj -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "C# build failed (see errors above)." }
} finally { Pop-Location }

# Re-import the sprite sheets when any PNG under godot/art is newer than the last import.
$stamp = Join-Path $root 'godot\.godot\art.stamp'
$newestArt = Get-ChildItem (Join-Path $root 'godot\art') -Filter *.png | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newestArt -and (-not (Test-Path $stamp) -or (Get-Item $stamp).LastWriteTime -lt $newestArt.LastWriteTime)) {
    Write-Host "Importing art..."
    $console = $godot.FullName -replace '\.exe$', '_console.exe'
    & $console --headless --path (Join-Path $root 'godot') --import | Out-Null
    New-Item -ItemType File -Force $stamp | Out-Null
}

$godotArgs = @('--path', "`"$(Join-Path $root 'godot')`"")
if ($Editor) { $godotArgs += '--editor' }
else {
    $userArgs = @()
    if ($Seed -ne 0) { $userArgs += "--seed=$Seed" }
    if ($Agents) { $userArgs += '--agents' }
    if ($Sandbox) { $userArgs += '--sandbox' }
    if ($userArgs.Count -gt 0) { $godotArgs += @('--') + $userArgs }
}
Write-Host "Starting Godot..."
Start-Process -FilePath $godot.FullName -ArgumentList $godotArgs
