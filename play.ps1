# Launches the game (or the Godot editor with -Editor) using the .NET SDK installed in the user profile.
#   .\play.ps1                 play a new random world
#   .\play.ps1 -Seed 42        play a specific world
#   .\play.ps1 -Editor         open the project in the Godot editor
param(
    [switch]$Editor,
    [UInt64]$Seed = 0
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dotnetRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
if (Test-Path (Join-Path $dotnetRoot 'dotnet.exe')) {
    $env:DOTNET_ROOT = $dotnetRoot
    $env:PATH = "$dotnetRoot;$env:PATH"
}

$godot = Get-ChildItem (Join-Path $root 'tools\godot') -Recurse -Filter 'Godot_v*_mono_win64.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $godot) { throw "Godot .NET not found under tools\godot. See README for the download." }

Push-Location (Join-Path $root 'godot')
try {
    dotnet build ChronicleLands.csproj -nologo -v q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "C# build failed; run 'dotnet build' in the godot folder to see errors." }
} finally { Pop-Location }

$godotArgs = @('--path', "`"$(Join-Path $root 'godot')`"")
if ($Editor) { $godotArgs += '--editor' }
elseif ($Seed -ne 0) { $godotArgs += @('--', "--seed=$Seed") }
Start-Process -FilePath $godot.FullName -ArgumentList $godotArgs
