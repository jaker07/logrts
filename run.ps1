# Builds the game and starts it. Arguments after the script name go to the game, e.g.
#   .\run.ps1 --setup=stress_1000
$godot = Join-Path $PSScriptRoot "..\tools\godot-4.8\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
dotnet build (Join-Path $PSScriptRoot "LogRts.sln") -v q --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
# New or changed art has to be imported before the game can load it.
$assets = Join-Path $PSScriptRoot "game\assets"
$stamp = Join-Path $PSScriptRoot "game\.godot\assets_imported"
if (Test-Path $assets) {
    $newest = (Get-ChildItem $assets -Recurse | Sort-Object LastWriteTime -Descending | Select-Object -First 1).LastWriteTime
    if (-not (Test-Path $stamp) -or $newest -gt (Get-Item $stamp).LastWriteTime) {
        & $godot --headless --path (Join-Path $PSScriptRoot "game") --import | Out-Null
        Set-Content $stamp "imported"
    }
}
& $godot --path (Join-Path $PSScriptRoot "game") -- $args
