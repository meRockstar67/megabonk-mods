# Builds the mods, puts them into the repository with a fresh manifest.json, installs them into this game,
# and pushes to GitHub. Everyone with BonkUpdater gets the new versions on their next game start.
#   .\publish.ps1 "что изменилось"
param([string]$Message = "Обновление модов", [switch]$NoGit)

$ErrorActionPreference = "Stop"
$repo = $PSScriptRoot
$game = Split-Path $repo -Parent
$mods = @("BonkDuel", "ModToggle", "BonkUpdater")

foreach ($m in $mods) {
    Push-Location "$repo\$m-src"
    $out = dotnet build -c Release -nologo 2>&1
    if ($LASTEXITCODE -ne 0) { Pop-Location; $out | Select-String "error"; throw "$m build failed" }
    Pop-Location
    $dst = "$repo\BepInEx\plugins\$m"
    New-Item -ItemType Directory -Force $dst | Out-Null
    Copy-Item "$repo\$m-src\bin\Release\$m.dll" "$dst\$m.dll" -Force
}

$version = Get-Date -Format "yyyy.MM.dd-HHmm"
$files = foreach ($m in $mods) {
    $path = "BepInEx/plugins/$m/$m.dll"
    [ordered]@{ path = $path; sha256 = (Get-FileHash "$repo\$path" -Algorithm SHA256).Hash.ToLower() }
}
$json = [ordered]@{ version = $version; files = @($files) } | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText("$repo\manifest.json", $json, (New-Object Text.UTF8Encoding $false))   # no BOM

# this PC: install right away when the game is closed (otherwise BonkUpdater does it on the next start)
if (-not (Get-Process Megabonk -ErrorAction SilentlyContinue)) {
    foreach ($m in $mods) {
        $target = "$game\BepInEx\plugins\$m\$m.dll"
        if (-not (Test-Path $target) -and (Test-Path "$target.disabled")) { $target = "$target.disabled" }
        New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
        Copy-Item "$repo\BepInEx\plugins\$m\$m.dll" $target -Force
    }
    "Installed into the game."
} else { "Game is running: BonkUpdater will install it on the next start." }

if ($NoGit) { "Built $version (not pushed)"; return }
Push-Location $repo
git add -A
git commit -q -m "$version $Message"
git push -q
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "git push failed" }
Pop-Location
"Published $version"
