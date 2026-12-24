---
name: github-release
description: Create the GitHub release for the current Shuttle.Access version, with release notes and the efbundle files as assets. Marks semver pre-releases as pre-release and all others as latest.
disable-model-invocation: true
---

# GitHub release

Creates the release `v{version}` on `Shuttle/Shuttle.Access` using [release.ps1](release.ps1). The script does all the
work; do not reproduce its steps by hand.

## Steps

1. Preview. This publishes nothing:

   ```powershell
   pwsh -NoProfile -File .claude/skills/github-release/release.ps1
   ```

2. If a check fails, stop and report it with the remedy below. Never work around a check.
3. If the preview succeeds, publish. Invoking this skill is the approval to publish, so do not ask again unless the
   user asked for a preview only or the preview shows something unexpected, such as a version other than the one the
   user named. The upload is about 280 MB, so allow a timeout of 10 minutes:

   ```powershell
   pwsh -NoProfile -File .claude/skills/github-release/release.ps1 -Publish
   ```

4. Report the release URL, whether it is a pre-release or latest, and the verified assets.

## What the script does

- **Version**: read from the `<Version>` elements in the `.csproj` files, which must all be the same (lock-step).
- **Pre-release**: a version with a semver pre-release part (e.g. `13.0.0-rc.2`) is marked as a pre-release; any other
  version is marked as latest.
- **Tag**: `v{version}`, created by GitHub on the current `master` commit.
- **Notes**: GitHub's generated notes when pull requests were merged since the previous release; otherwise a list of the
  commits and the changelog link. A pre-release is compared to the nearest earlier tag, and a stable release to the
  nearest earlier stable tag.
- **Assets**: `shuttle-access-efbundle-linux-x64` and `shuttle-access-efbundle-win-x64.exe` from `.package/deployment`.
- **Verification**: the published flags, tag commit and SHA-256 digest of each asset are compared to the local values.

## Remedies

| Failure | Remedy |
| --- | --- |
| Uncommitted changes, or `HEAD` differs from `origin/master` | The user commits and pushes; never commit or push for the user. |
| Versions differ, or the release already exists | Suggest a version; never bump versions. |
| Bundle missing or older than the last commit | The user packages again, or approves running `dotnet msbuild .package/package.msbuild /t:EfBundle` from the repository root. |
| Publishing failed part-way | Check `gh release list` for a leftover draft, and ask before deleting it. |
