---
name: release-management
description: Creates a release branch for this Umbraco.Automate satellite - bumps the Directory.Packages.props Automate package ranges and version.json to a stable version for the chosen Umbraco CMS major line (v19 from `main`, v18 from `support/18.x`, or v17 from `support/17.x`). Use when preparing a new release.
allowed-tools: Bash, Read, Edit, AskUserQuestion
---

# Release Manager (satellite)

Prepares a release branch for this repo. This is a **light** version of the core Umbraco.Automate
`release-management` skill — this repo has a single product, no changelog, and no release manifest,
so there is no version-bump analysis, cascade, or manifest generation to do.

## Branch model

- `main` = current CMS major line (**v19**). Pushes to it build but don't publish. Releases are cut
  from it as `release/*` branches. Until `19.0.0` ships it already holds the stable floors and
  `version.json` `19.0.0`.
- `support/18.x` = previous CMS major line (**v18**)
- `support/17.x` = the **v17** line

Releases are cut as `release/YYYY.MM.N` branches. `N` is a single counter shared across **all** lines
in a given month (e.g. `release/2026.07.1` for v19, `release/2026.07.2` for v18 in the same month) —
not a separate counter per line.

## Workflow

Read and follow this skill text from `main` (the current one): the skills on a support branch may
still describe the old branch model.

1. **Ask which line to release** using AskUserQuestion:
   - v19 (from `main`) — see "v19 path" below
   - v18 (from `support/18.x`)
   - v17 (from `support/17.x`)

2. **Fetch latest state:**
   ```bash
   git fetch origin --tags
   ```

3. **Determine the next release number for the current month.** Release branches are deleted after
   merge-back (see `/post-release-cleanup`), so there is no live `release/*` branch or date-based tag
   to list. Instead scan merge commit messages on all lines for this month's releases:
   ```bash
   git log origin/main origin/support/18.x origin/support/17.x --merges --oneline \
     --grep="Merge release/$(date +%Y.%m)\." -E
   ```
   Find the highest `N` used this month across all lines and use `N+1`. If none this month, `N=1`.

4. **Confirm the branch name** with the user (default: computed name, e.g. `release/2026.07.3`).

5. **Create and check out the release branch** from the correct base:
   ```bash
   git checkout -b release/<name> origin/main            # v19
   git checkout -b release/<name> origin/support/18.x    # v18
   git checkout -b release/<name> origin/support/17.x    # v17
   ```
   Cutting the branch moves the current checkout. To keep the `main` checkout where it is, work in a
   separate worktree instead: `git worktree add <tmp> -b release/<name> origin/<line>`, run steps
   6-8 there, and remove it after the push (`git worktree remove <tmp>`).

6. **Bump `Directory.Packages.props`:** every `PackageVersion` for `Umbraco.Automate`, `.Core`, or
   `.Testing` → range `[X.0.0, X.999.999)` where `X` is the target line's major version (19, 18 or
   17). Usually it already holds that range, so this changes nothing. NuGet resolves a range to its
   floor, so this is what pulls the stable `X.0.0` package rather than a prerelease. Floating `X.0.0-*` does NOT work here — it resolves to the highest *prerelease*, never
   the stable release. Leave the Deploy range (`Umbraco.Deploy.Core`, `Umbraco.Deploy.Infrastructure`)
   untouched — it is a product dependency with its own floor, managed separately (`[18.2.0, 18.999.999)`
   on v18: `ITreeServiceConnector` doesn't exist in 18.0).

7. **Set `version.json` `"version"`** to the next unpublished version for that line: keep it or set
   it (e.g. `19.0.0` on `main`, `18.1.1` on `support/18.x`). A `release/*` build packs exactly this
   version (`release/*` is in `publicReleaseRefSpec`), so check **both feeds** (MyGet and nuget.org)
   first: it must not already be published.

8. **Show the diff and commit.** If steps 6 and 7 change nothing, commit with
   `--allow-empty`. A plain commit fails with "nothing to commit", and without a commit
   the release branch has nothing of its own, `/post-release-cleanup`'s merge says "Already up to
   date", and there is no merge commit to tag or for step 3's monthly counter scan.
   ```bash
   git add Directory.Packages.props version.json
   git commit [--allow-empty] -m "build(deps): Release v<version> against Umbraco.Automate <floor>"
   ```
   `<version>` is the `version.json` version (e.g. `19.0.0`, `18.1.1`), `<floor>` the Automate floor
   (e.g. `19.0.0`).

9. **Report next steps:**
   ```
   ✓ Created release branch: release/2026.07.3
   ✓ Release commit on release/2026.07.3, version.json at 18.1.1 (empty commit if nothing changed)

   Next steps:
   - Push: git push -u origin release/2026.07.3
   - CI (azure-pipelines.yml, the shared Umbraco.Build template) runs on push: Build, SBOM and Test,
     then Prerelease pushes the package to MyGet, then Release waits for manual approval and pushes
     it to NuGet.org
   - Approve "Wait for manual approval" in the run's Release stage to push to NuGet.org
   - Once both publish stages are green, run /post-release-cleanup to merge back, tag, and create the GitHub Release
   ```

## v19 path (from `main`)

`19.0.0-rc1` shipped as a pre-release on 13-11-2026, cut from the former `v19/dev` line (retired
10-12-2026; `main` is now v19). A stable v19 release takes the same pipeline path
as v18 and v17: the `release/*` branch makes it a public build, the Prerelease stage pushes to MyGet,
and the Release stage pushes to NuGet.org after the manual approval. Steps 1-5 and 9 are the same.
Steps 6-8 add this for v19:

- **Base branch must exist.** If `origin/main` is missing, stop and ask: don't create it.
- **Floors are already stable.** `main` holds `[19.0.0, 19.999.999)` for Automate and Deploy and
  `version.json` `19.0.0`, so steps 6 and 7 change nothing. Check that each floor is listed on
  nuget.org (not just MyGet): a stable package can't depend on a pre-release (NU5104).
- The `nuget.config` here lists nuget.org only. If a needed package (CMS, Licenses, Deploy, Automate)
  isn't on nuget.org, stop and ask: don't add a feed to the shipped repo without a decision.
- After the release, `/post-release-cleanup` patch-bumps `version.json` on `main` (`19.0.0` → `19.0.1`).

## Notes

- Always run from repository root.
- Do not add changelog generation, release manifests, or dependency cascade logic — none of that
  exists in this repo, and adding it is out of scope for this skill.
- If `Directory.Packages.props` has no matching `Umbraco.Automate*` entries for some reason, stop and
  ask the user rather than guessing.
