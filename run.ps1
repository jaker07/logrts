# Builds the game and starts it. Arguments after the script name go to the game, e.g.
#   .\run.ps1 --setup=stress_1000
$godot = Join-Path $PSScriptRoot "..\tools\godot-4.8\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
dotnet build (Join-Path $PSScriptRoot "LogRts.sln") -v q --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $godot --path (Join-Path $PSScriptRoot "game") -- $args
