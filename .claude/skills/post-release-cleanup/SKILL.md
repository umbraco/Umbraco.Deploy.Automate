---
name: post-release-cleanup
description: Merges a released release/* branch back into the line it was cut from (main, support/18.x, or support/17.x), tags the merge commit, creates the GitHub Release, bumps version.json for the next cycle, and deletes the release branch. Use after the release build has published the package to MyGet and NuGet.org.
allowed-tools: Bash, Read, Edit, AskUserQuestion
---

# Post-Release Cleanup (satellite)

Run this **after** the release branch's CI build has published the package: its Prerelease stage
(MyGet) and its Release stage (NuGet.org, after a manual approval in the run) both succeeded. This is
the point where a version is actually shipped, so tagging and creating the GitHub Release happen here,
not on branch push.

## Workflow

Read and follow this skill text from `main` (the current one): the skills on a support branch may
still describe the old branch model. Steps 4-10 need the target branch checked out. For a support
line, run them in that line's worktree (`git -C <worktree> ...`), or in a temporary one if none exists
(`git worktree add <tmp> support/18.x`, removed afterwards with `git worktree remove <tmp>`).
Git refuses `git checkout support/18.x` when another worktree already has it checked out, and doing it
in the `main` checkout would leave that checkout on a support branch. Before step 4, check the
worktree is on the target branch: `git -C <worktree> branch --show-current` must print it (a support
worktree may be on a fix branch). Otherwise the merge and tag land on the wrong branch.

1. **Confirm the release actually shipped.** Ask the user (AskUserQuestion) to confirm the release
   branch's build published to MyGet and NuGet.org (Prerelease and Release stages green). If not
   confirmed, stop — do not tag or merge an unpublished release.

2. **Identify the release branch and its target:**
   - `release/*` branches cut from `main` merge back into `main` (v19)
   - `release/*` branches cut from `support/18.x` merge back into `support/18.x` (v18)
   - `release/*` branches cut from `support/17.x` merge back into `support/17.x` (v17)

   `19.0.0-rc1` was a pre-release cut from the former `v19/dev` line, which is retired.

   If ambiguous, ask the user.

3. **Fetch latest state:**
   ```bash
   git fetch origin --tags
   ```

4. **Merge the release branch into its target:**
   ```bash
   git checkout main                  # main checkout only; for a support line use its worktree
   git pull origin main                # or `git -C <support worktree> pull origin support/18.x`
   git merge --no-ff origin/release/<name> -m "Merge release/<name> into <target branch>"
   ```

   If git says "Already up to date", there is no merge commit to tag. Usually the release commit in
   `/release-management` was empty and `--allow-empty` was skipped, or the branch was already merged
   (for example on a re-run). Stop and report.

5. **Read the shipped version** from `version.json` on the merge commit (this is the released version set
   by `/release-management`, e.g. `19.0.0` on `main`, `18.1.1` on `support/18.x`).

6. **Tag the merge commit and push the tag:**
   ```bash
   git tag release-<version>          # tags HEAD: main checkout, or `git -C <support worktree> tag ...`
   git push origin release-<version>
   ```
   Tag naming is `release-<version>` (e.g. `release-18.0.0`, `release-17.0.0`, `release-19.0.0`)
   — matches the existing tag convention in this repo.

7. **Create the GitHub Release:**
   ```bash
   gh release create release-<version> --target main --generate-notes
   ```
   For a release off a support line (`--target support/18.x` for v18, `--target support/17.x` for v17),
   add `--latest=false`: GitHub marks a new release as Latest by default, so without it v18 or v17
   would replace v19 as the repo's Latest release:
   ```bash
   gh release create release-18.1.1 --target support/18.x --latest=false --generate-notes
   ```
   Always pass `--generate-notes` (GitHub's auto-generated summary of merged PRs since the previous
   release). For the first stable `19.0.0`, also pass `--notes-file` with a short intro, a
   `## Breaking changes` section copied from "Breaking changes for consumers" in
   `docs/upgrades/v19.md`, and a link to the README's "Upgrading from version 18" section at the tag
   (`https://github.com/umbraco/Umbraco.Deploy.Automate/blob/release-19.0.0/README.md#upgrading-from-version-18`;
   keep the tag in the link so it still points at the 19.0.0 README after `main` moves on). gh puts the
   `--notes-file` text above the generated notes. The notes are public: show `notes.md` to the user
   and wait for their approval before running the command:
   ```bash
   gh release create release-19.0.0 --target main --generate-notes --notes-file notes.md
   ```
   The v19 release is Latest, so it has no `--latest=false`. Patch and minor releases on v19, v18 and v17 stay generated-only. Never add `--prerelease` to a stable release. The pipeline has no
   `github_release_connection` set, so it creates no GitHub Release itself: this step is manual.

8. **Push the merge commit:**
   ```bash
   git push origin main               # or `git -C <support worktree> push origin support/18.x`
   ```

9. **Bump `version.json` on the target branch** for the next cycle:
   - **Stable release:** patch-bump (e.g. `19.0.0` → `19.0.1` on `main`, `18.1.1` → `18.1.2` on `support/18.x`) so the
     next cycle's builds carry a version above the just-shipped one. (`main` is in `publicReleaseRefSpec`,
     so its builds pack the bare `version.json` version, not a `--preview.*` one. `support/*` isn't, so
     its builds get a non-release version with a git-height suffix. Read `PackageVersion`, not NBGV's
     `NuGetPackageVersion`.) The next `release/*` branch must carry a version that isn't published yet.

   Commit as:
   ```bash
   git commit -am "chore(release): Bump <branch> to <new-version> after <release-branch-name> release"
   git push origin main                # or `git -C <support worktree> push origin support/18.x`
   ```

10. **Delete the release branch, local and remote:**
    ```bash
    git branch -d release/<name>       # same checkout as step 4; then remove any temporary worktree
    git push origin --delete release/<name>
    ```

11. **Report summary:**
    ```
    ✓ Merged release/2026.07.3 into main
    ✓ Tagged release-19.0.0 and pushed
    ✓ Created GitHub Release release-19.0.0 (breaking-changes notes + auto-generated notes)
    ✓ Bumped main to 19.0.1 for the next cycle
    ✓ Deleted release/2026.07.3 (local + remote)
    ```

## Notes

- Always run from repository root.
- This is a light version of the core Umbraco.Automate `post-release-cleanup` skill — no changelog
  files, no release manifest, no multi-product tag scanning (single product, one `version.json`).
- Do not tag or create a release for a branch whose package was not actually published.
- If no `release/*` branch matches, or the merge conflicts, stop and report — do not force-resolve
  conflicts silently.
