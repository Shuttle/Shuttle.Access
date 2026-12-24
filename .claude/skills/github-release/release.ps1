#Requires -Version 7.4

# Previews the GitHub release for the current version; creates it when -Publish is specified.
param(
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$repository = 'Shuttle/Shuttle.Access'
$branch = 'master'
$bundleNames = 'shuttle-access-efbundle-linux-x64', 'shuttle-access-efbundle-win-x64.exe'

Set-Location (Resolve-Path "$PSScriptRoot/../../..")

git fetch --quiet --tags origin

# Version
$versions = @(git ls-files '*.csproj' |
    ForEach-Object { ([xml](Get-Content -Raw $_)).SelectNodes('/Project/PropertyGroup/Version') } |
    ForEach-Object { $_.InnerText.Trim() } |
    Sort-Object -Unique)

if ($versions.Count -ne 1) {
    throw "Exactly one version is expected across the project files; found: $($versions -join ', ')."
}

$version = $versions[0]

if ($version -notmatch '^\d+\.\d+\.\d+(?<prerelease>-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$') {
    throw "Version '$version' is not a valid semantic version."
}

$isPrerelease = [bool]$Matches['prerelease']
$tag = "v$version"

# Repository state
$currentBranch = git branch --show-current

if ($currentBranch -ne $branch) {
    throw "The current branch is '$currentBranch' but releases are created from '$branch'."
}

if (git status --porcelain --untracked-files=no) {
    throw 'There are uncommitted changes to tracked files.'
}

$commit = git rev-parse HEAD

if ($commit -ne (git rev-parse "origin/$branch")) {
    throw "HEAD differs from 'origin/$branch'."
}

$releases = @(gh release list --repo $repository --limit 1000 --json 'tagName,isDraft' | ConvertFrom-Json)

if ($releases.tagName -contains $tag) {
    throw "A release (or draft) for '$tag' already exists."
}

if ((git tag --list $tag) -and (git rev-parse "$tag^{commit}") -ne $commit) {
    throw "Tag '$tag' already exists on a different commit."
}

# Bundles
$committedAt = [DateTimeOffset]::Parse((git log -1 --format=%cI))

$bundles = foreach ($name in $bundleNames) {
    $path = Join-Path '.package/deployment' $name

    if (-not (Test-Path $path)) {
        throw "Bundle '$path' does not exist."
    }

    $file = Get-Item $path

    if ($file.LastWriteTimeUtc -lt $committedAt.UtcDateTime) {
        throw "Bundle '$path' ($($file.LastWriteTime)) is older than the last commit ($($committedAt.LocalDateTime))."
    }

    [pscustomobject]@{
        Name   = $name
        Path   = $file.FullName
        Size   = $file.Length
        Digest = "sha256:$((Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant())"
    }
}

# Notes
$describeArguments = @('describe', '--tags', '--abbrev=0', '--match', 'v*', '--exclude', $tag)

if (-not $isPrerelease) {
    $describeArguments += '--exclude', '*-*'
}

$previousTag = git @describeArguments HEAD

$notes = (gh api --method POST "repos/$repository/releases/generate-notes" `
        -f "tag_name=$tag" -f "target_commitish=$commit" -f "previous_tag_name=$previousTag" |
    ConvertFrom-Json).body

if ($notes -notmatch "## What's Changed") {
    $commits = git log "$previousTag..HEAD" --no-merges --reverse '--format=* %s (%h)'
    $notes = (@("## What's Changed") + $commits + @('', $notes.Trim())) -join "`n"
}

Write-Output "Release:  $tag ($($isPrerelease ? 'pre-release' : 'latest'))"
Write-Output "Commit:   $commit"
Write-Output "Previous: $previousTag"
$bundles | ForEach-Object { Write-Output "Asset:    $($_.Name) ($($_.Size) bytes, $($_.Digest))" }
Write-Output "`n$notes`n"

if (-not $Publish) {
    Write-Output 'Preview only; nothing was published.'
    return
}

# Publish
$notes | gh release create $tag @($bundles.Path) `
    --repo $repository `
    --target $commit `
    --title $tag `
    --notes-file - `
    ($isPrerelease ? '--prerelease' : '--latest')

# Verify
$release = gh release view $tag --repo $repository --json 'url,isDraft,isPrerelease,assets' | ConvertFrom-Json
$tagCommit = gh api "repos/$repository/commits/$tag" --jq .sha

if ($release.isDraft -or $release.isPrerelease -ne $isPrerelease) {
    throw "Release '$tag' has unexpected flags: draft = $($release.isDraft), pre-release = $($release.isPrerelease)."
}

if ($tagCommit -ne $commit) {
    throw "Tag '$tag' is on commit '$tagCommit' rather than '$commit'."
}

if (-not $isPrerelease -and (gh api "repos/$repository/releases/latest" --jq .tag_name) -ne $tag) {
    throw "Release '$tag' is not marked as latest."
}

foreach ($bundle in $bundles) {
    $asset = $release.assets | Where-Object name -EQ $bundle.Name

    if (-not $asset -or $asset.digest -ne $bundle.Digest) {
        throw "Asset '$($bundle.Name)' is missing or its digest does not match the local file."
    }
}

Write-Output "Published and verified: $($release.url)"
