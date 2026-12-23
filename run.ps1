# Builds the game and starts it. Arguments after the script name go to the game, e.g.
#   .\run.ps1 --setup=stress_1000
# The tools folder is beside the main folder; from a git worktree it is further up.
$engine = "tools\godot-4.8\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
$folder = Split-Path $PSScriptRoot
while ($folder -and -not (Test-Path (Join-Path $folder $engine))) { $folder = Split-Path $folder }
if (-not $folder) { Write-Error "Godot not found: no $engine in any folder above $PSScriptRoot"; exit 1 }
$godot = Join-Path $folder $engine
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
