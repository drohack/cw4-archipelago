# Bump the version in the three places it is written, and open its CHANGELOG
# section.
#
#   .\tools\bump-version.ps1                 # next patch: 0.1.3 -> 0.1.4
#   .\tools\bump-version.ps1 -To 0.2.0       # an explicit version
#   .\tools\bump-version.ps1 -Commit         # also commit it
#   .\tools\bump-version.ps1 -Commit -Push   # ...and push
#
# A version must identify exactly one code state, and CI's `version` job fails
# any push where main sits past a shipped tag at that tag's version.
# .github/workflows/post-release-bump.yml does the bump automatically when a
# release is published - do not also run this after a release, or the version
# moves twice. This script is the manual path: an explicit -To, or a bump the
# workflow could not make.
[CmdletBinding()]
param(
    [string]$To = "",
    [switch]$Commit,
    [switch]$Push
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot

$csprojPath = Join-Path $repo "src\CW4Archipelago\CW4Archipelago.csproj"
$pluginPath = Join-Path $repo "src\CW4Archipelago\Plugin.cs"
$worldPath = Join-Path $repo "apworld\cw4\archipelago.json"

$csprojText = Get-Content $csprojPath -Raw
$pluginText = Get-Content $pluginPath -Raw
$worldText = Get-Content $worldPath -Raw

if ($csprojText -notmatch '<Version>([^<]+)</Version>') { throw "no <Version> in the csproj" }
$current = $Matches[1]
if ($pluginText -notmatch 'public const string Version = "([^"]+)"') { throw "no Version const in Plugin.cs" }
$pluginCurrent = $Matches[1]
if ($worldText -notmatch '"world_version"\s*:\s*"([^"]+)"') { throw "no world_version in archipelago.json" }
$worldCurrent = $Matches[1]

# Refuse to bump from an inconsistent state - otherwise this quietly "fixes" a
# mismatch that someone needs to look at.
if ($current -ne $pluginCurrent -or $current -ne $worldCurrent) {
    throw ("versions already disagree - csproj $current, Plugin.cs $pluginCurrent, " +
           "archipelago.json $worldCurrent. Fix that first; this script only bumps " +
           "a consistent version.")
}

if ($To) {
    $next = $To
} else {
    if ($current -notmatch '^(\d+)\.(\d+)\.(\d+)$') {
        throw "cannot auto-bump '$current' - pass -To explicitly"
    }
    $next = "$($Matches[1]).$($Matches[2]).$([int]$Matches[3] + 1)"
}

if ($next -eq $current) { throw "already at $next" }

# Refuse to bump ONTO a version that has shipped.
#
# Ask origin and insist on an answer: a clone's local tags can be missing a
# shipped tag, and a failed ls-remote prints nothing, which reads as "no such
# tag" ($ErrorActionPreference does not cover native exit codes).
$tagged = & git ls-remote --tags origin "refs/tags/v$next" 2>$null
if ($LASTEXITCODE -ne 0) {
    throw ("cannot reach origin to check whether v$next has shipped. Connect " +
           "and re-run - a clone's local tags can be missing a shipped one, so they " +
           "are no substitute.")
}
if ($tagged) { throw "v$next is already tagged - pick another version" }

# Write UTF-8 WITHOUT a BOM: Windows PowerShell 5.1's Set-Content -Encoding utf8
# adds one, and a BOM at the head of archipelago.json breaks json.load.
$utf8NoBom = New-Object System.Text.UTF8Encoding $false
function Write-NoBom([string]$path, [string]$text) {
    [System.IO.File]::WriteAllText($path, $text, $utf8NoBom)
}

Write-NoBom $csprojPath ($csprojText -replace "<Version>$([regex]::Escape($current))</Version>", "<Version>$next</Version>")
Write-NoBom $pluginPath ($pluginText -replace "public const string Version = ""$([regex]::Escape($current))""", "public const string Version = ""$next""")
Write-NoBom $worldPath ($worldText -replace """world_version""\s*:\s*""$([regex]::Escape($current))""", """world_version"": ""$next""")

Write-Output "bumped $current -> $next in all three files"

# Open the next CHANGELOG section, as post-release-bump.yml does - CI's
# check_release.py wants a section for the version main is at, on every push.
# The placeholder title is refused when packaging, so it cannot ship.
$changelogPath = Join-Path $repo "CHANGELOG.md"
$changelog = [System.IO.File]::ReadAllText($changelogPath)
if ($changelog -notmatch "(?m)^##\s+v$([regex]::Escape($next))\b") {
    $first = [regex]::Match($changelog, "(?m)^## v")
    if (-not $first.Success) { throw "CHANGELOG.md: no '## v' heading to open the next section above" }
    $nl = if ($changelog.Contains("`r`n")) { "`r`n" } else { "`n" }
    $changelog = $changelog.Insert($first.Index, "## v$next - Unreleased$nl$nl")
    Write-NoBom $changelogPath $changelog
    Write-Output "opened ## v$next - Unreleased in CHANGELOG.md"
}

if ($Commit) {
    & git -C $repo add $csprojPath $pluginPath $worldPath $changelogPath
    & git -C $repo commit -m "Bump to $next from $current"
    if ($LASTEXITCODE -ne 0) { throw "commit failed" }
    Write-Output "committed"
    if ($Push) {
        & git -C $repo push origin HEAD
        if ($LASTEXITCODE -ne 0) { throw "push failed" }
        Write-Output "pushed"
    }
}
