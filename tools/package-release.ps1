# Build the release assets into dist/:
#   CW4Archipelago-v<version>.zip  the mod - unzip into the game folder
#   cw4.apworld                    for whoever GENERATES the multiworld
#   Creeper World 4.yaml           a ready-to-use options file for a player
#   cw4-visual-tracker.zip         the map pack for Visual Tracker
#
# Why these files: docs/developing.md, "What a release contains, and why".
# Requirements: src\GameDir.props set up, game closed, Archipelago clone at
# repo root (for the spec-correct apworld packager).
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $repo "dist"
New-Item -ItemType Directory -Force $dist | Out-Null

# --- plugin zip ---
$proj = Join-Path $repo "src\CW4Archipelago\CW4Archipelago.csproj"
[xml]$csproj = Get-Content $proj
$version = ($csproj.Project.PropertyGroup.Version | Where-Object { $_ }) | Select-Object -First 1

# Refuse to package unless the three version strings agree (check_release.py
# checks this again at the end, with the artifacts).
$pluginCs = Get-Content (Join-Path $repo "src\CW4Archipelago\Plugin.cs") -Raw
if ($pluginCs -notmatch 'public const string Version = "([^"]+)"') {
    throw "could not read Plugin.Version from Plugin.cs"
}
$pluginVersion = $Matches[1]
$worldMeta = Get-Content (Join-Path $repo "apworld\cw4\archipelago.json") -Raw | ConvertFrom-Json
$worldVersion = $worldMeta.world_version
if ($version -ne $pluginVersion -or $version -ne $worldVersion) {
    throw ("version mismatch - csproj $version, Plugin.cs $pluginVersion, " +
           "archipelago.json $worldVersion. Bump all three before releasing.")
}
Write-Output "version $version (csproj, Plugin.cs and archipelago.json agree)"

# A version must identify exactly one code state. After a release is published,
# .github/workflows/post-release-bump.yml moves main to the next version
# automatically; tools/bump-version.ps1 is the manual path, not a step to run as
# well. CI's `version` job fails any push where main sits past a shipped tag
# still claiming its version.
#
# So refuse a version that has already shipped. Ask origin - `gh release create`
# tags the remote, and a clone's local tags can be missing one - and fail if
# origin cannot answer: a failed ls-remote prints nothing, which would read as
# "not shipped" ($ErrorActionPreference does not cover native exit codes).
$tagged = & git ls-remote --tags origin "refs/tags/v$version" 2>$null
if ($LASTEXITCODE -ne 0) {
    throw ("cannot reach origin to check whether v$version has shipped. Connect " +
           "and re-run - a clone's local tags can be missing a shipped one, so they " +
           "are no substitute.")
}
if ($tagged) {
    throw ("v$version is already tagged, so that version has shipped. Pull main - " +
           "post-release-bump.yml bumps it after each release. If it is still at " +
           "v$version, run tools/bump-version.ps1 -Commit -Push, then write the new " +
           "version's CHANGELOG section before packaging.")
}

# CLEAN FIRST. bin\Release is gitignored, so it survives branch switches, and
# `dotnet build` never removes a file it has stopped producing. The zip is then
# assembled from a `*.dll` glob (below), so a dependency dropped from the csproj,
# or an assembly that was renamed, would otherwise keep shipping.
dotnet clean -c Release -v q $proj | Out-Null

# -p:SkipDeploy=true, because PACKAGING MUST NOT TOUCH THE PLAYER'S INSTALL.
# The csproj's DeployToGame target fires AfterTargets="Build" and copies into
# $(GameDir)\BepInEx\plugins\CW4Archipelago.
dotnet build -c Release -v q -p:SkipDeploy=true $proj
if ($LASTEXITCODE -ne 0) { throw "build failed" }

$out = Join-Path $repo "src\CW4Archipelago\bin\Release"
$stage = Join-Path $env:TEMP "cw4ap-stage"
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
$plugdir = Join-Path $stage "BepInEx\plugins\CW4Archipelago"
New-Item -ItemType Directory -Force $plugdir | Out-Null
Copy-Item (Join-Path $out "*.dll") $plugdir

# Copy-Item with a wildcard that matches NOTHING is a silent no-op, even under
# $ErrorActionPreference = "Stop" (proven: copy-item-empty-wildcard-is-silent,
# docs/proven-requirements.json). So if the output path ever
# moves (drop AppendTargetFrameworkToOutputPath and it becomes bin\Release\net6.0)
# this stages an empty folder, the debug blocklist below passes trivially, and an
# empty mod ships with a success message. Assert we actually staged something.
$staged = @(Get-ChildItem $plugdir -Filter *.dll)
if ($staged.Count -eq 0) {
    throw ("no assemblies were staged from $out - the build output path has " +
           "probably moved. Refusing to package an empty mod.")
}
$zip = Join-Path $dist "CW4Archipelago-v$version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Compress-Archive -Path (Join-Path $stage "BepInEx") -DestinationPath $zip
Remove-Item -Recurse -Force $stage

# The debug plugin (src\CW4Archipelago.Debug) must never reach a player. A cheap
# early guard on the artifact itself; tools/check_release.py's allowlist at the
# end is the full check.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
try {
    $entries = $archive.Entries | ForEach-Object { $_.FullName }
} finally { $archive.Dispose() }
$leaked = $entries | Where-Object { $_ -like "*Debug.dll" }
if ($leaked) {
    Remove-Item -Force $zip
    throw ("the release zip contains debug assemblies: " + ($leaked -join ", ") +
           ". The debug channel ships in no release.")
}
Write-Output "wrote $zip ($($entries.Count) entries, no debug assembly)"

# --- apworld ---
$ap = Join-Path $repo "Archipelago"
if (-not (Test-Path $ap)) { throw "Archipelago clone not found at $ap" }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "ap-sync.ps1")

# DELETE THE PREVIOUS BUILD FIRST, so a stale file cannot be mistaken for a new
# one. Archipelago's builder does not abort when a world fails to register - it
# does `logging.error(...)` then `continue` and exits 0 - so an import error or a
# world the pinned AP cannot load leaves build\apworlds untouched, $LASTEXITCODE
# zero, and the copy below picks up the LAST run's artifact. An absent build
# fails loudly below; a stale one would not, which is why it is deleted first.
$built = Join-Path $ap "build\apworlds\cw4.apworld"
if (Test-Path $built) { Remove-Item -Force $built }

Push-Location $ap
try {
    $env:SKIP_REQUIREMENTS_UPDATE = "1"
    # 0.6.7 (the pinned clone and the declared minimum) has no
    # --skip_open_folder; argparse rejects it. Its builder
    # (worlds/LauncherComponents.py, _build_apworlds) ends with an
    # unconditional open_folder() that pops build\apworlds open in Explorer
    # on every release. So this runs the SAME component - Archipelago's own
    # builder, its own apignore handling and manifest - with Launcher.open_folder
    # replaced by a no-op first. The builder imports open_folder from Launcher
    # inside its own body, so the replacement is what it finds. Importing
    # Launcher as a module, rather than running it, skips its pip update (which
    # SKIP_REQUIREMENTS_UPDATE turns off anyway) and its init_logging call.
    python -c "import Launcher; Launcher.open_folder = lambda *a, **k: print('not opening', *a); from worlds.LauncherComponents import components; Launcher.run_component(next(c for c in components if c.display_name == 'Build APWorlds'), 'Creeper World 4')"
    if ($LASTEXITCODE -ne 0) { throw "Build APWorlds failed" }
} finally { Pop-Location }
if (-not (Test-Path $built)) {
    throw ("Build APWorlds exited 0 but produced no cw4.apworld. The world " +
           "most likely failed to register - Archipelago logs that and carries " +
           "on. Check the output above for 'does not exist'.")
}
$apworldOut = Join-Path $dist "cw4.apworld"
Copy-Item $built $apworldOut -Force
Write-Output "wrote $apworldOut"

# --- sample yaml ---
# An asset of its own so a player has something that works without first
# installing Archipelago and generating a template themselves. R.E.P.O.'s
# Archipelago mod ships its yaml the same way.
#
# Hand-written (apworld/cw4/player.yaml) and copied as it is. TestPlayerYaml
# holds it to the options in both directions, to their defaults, and to the
# option groups' order.
$meta = Get-Content (Join-Path $repo "apworld\cw4\archipelago.json") -Raw | ConvertFrom-Json
$minAp = $meta.minimum_ap_version
if (-not $minAp) { throw "minimum_ap_version missing from archipelago.json" }

$src = Join-Path $repo "apworld\cw4\player.yaml"
if (-not (Test-Path $src)) { throw "player yaml not found at $src" }
$yaml = Join-Path $dist "Creeper World 4.yaml"
Copy-Item $src $yaml -Force

# Assert rather than rewrite: the test already pins this, so a mismatch here
# means the tests were not run before packaging.
$text = Get-Content $yaml -Raw
if ($text -notmatch "(?m)^\s*version:\s*$([regex]::Escape($minAp))\b") {
    throw "the player yaml does not declare Archipelago $minAp"
}
Write-Output "wrote $yaml (requires Archipelago $minAp)"

# --- Visual Tracker pack ---
# Built from visual-tracker/ and the apworld's location tables. The previous one
# goes first, so a failed build cannot leave it behind as this release's.
$pack = Join-Path $dist "cw4-visual-tracker.zip"
if (Test-Path $pack) { Remove-Item -Force $pack }
& python (Join-Path $PSScriptRoot "build_visual_pack.py") --ap $ap --out $pack
if ($LASTEXITCODE -ne 0) { throw "tools/build_visual_pack.py failed" }

# --- the assets are from THIS run, and say what they should ---
#
# dist/ is never cleaned, and only the mod zip carries the version in its name,
# so a stale apworld, yaml or pack is indistinguishable by inspection.
# Assert on the artifacts, not on the steps that produced them: the .apworld and
# the pack must carry this version and exactly their allowed files, and the zip
# must actually contain the mod.
& python (Join-Path $PSScriptRoot "check_release.py") --apworld $apworldOut --zip $zip --visual-pack $pack
if ($LASTEXITCODE -ne 0) { throw "the built assets did not pass tools/check_release.py" }

Write-Output "release artifacts ready in $dist"
