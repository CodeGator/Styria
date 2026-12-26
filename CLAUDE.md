# Styria

## Git commits

- Never list Claude as a contributor in any git commit. Do not add a `Co-Authored-By: Claude ...` trailer or any other attribution line to commit messages.

## Versions and branches

- The release version is `<Version>` in `Directory.Build.props`. The app, the About window and the
  update check all read it. It is three numbers (`0.2.0`).
- Work happens on the current **version branch** (named for its version, such as `0.2.0`), made by
  a release (below). `main` holds the last release and is kept linear. Never merge an older version
  branch into a newer one.
- Until the first release, the work is on `main` itself.

## "Release to GitHub"

Means every step below, in order, **without stopping to ask in between**, and without asking for
the next version number. Stop only if a step fails, and say which. A release is not done until it
is published and the next branch exists. This is adapted from Dunbrec's and Angland's, without the
signing step: Styria's update check only tells the user a newer release exists and links to its
page; nothing is downloaded or installed. These steps have not yet been run for Styria: if one
doesn't fit, say so rather than improvising.

1. **Check.** The tree is clean but for what is meant to go. `dotnet build Styria.slnx` (warnings
   are errors) and `dotnet test` pass. The version in `Directory.Build.props` is not that of a
   published release (`gh release list`).
2. **Merge the version branch into `main`** and push it as the release: `git switch main`,
   `git pull --ff-only`, `git merge --ff-only <version>`, `git push origin main`, then
   `git push origin main:release`. This starts the **Release** workflow. (Before the first release
   the work is on `main`: skip the merge and push `main`, then `main:release`.) If GitHub's rules
   refuse a push to `main` or `release`, say so and stop; don't work around them.
3. **Wait for both workflows** (`gh run list`, `gh run watch <id>`): **Release**, which builds,
   tests, builds the installer and the portable zip, and drafts `Styria v<version>`, and **Check** on `main`. Look at both.
4. **Check the draft's assets and checksums** (`Styria-<version>-x64.msi`, `Styria-<version>-x64-portable.zip` and
   `SHA256SUMS.txt`): download them into a new, empty folder in the system temp folder, and run `sha256sum -c SHA256SUMS.txt` there. Don't run what was downloaded; delete
   that folder once the check has passed.
5. **Publish it:** `gh release edit v<version> --draft=false --latest`. Check the tag
   `v<version>` is on the pushed commit. A published release and its tag can't be changed; if
   something is wrong, raise the version.
6. **Start the next version branch** from `main`: `git switch -c <next> main`, `<next>` being the
   next minor number unless told otherwise. First commit: raise `<Version>` in
   `Directory.Build.props` to `<next>`, stage that file by name and commit as
   "Start X.Y.Z: bump the version", then `git push -u origin <next>`. The release workflow refuses
   to build while the version matches a published release. The release is not done until the bump
   commit is on GitHub: check with `git status -sb` that the branch is not ahead of
   `origin/<next>`.
7. **Move open pull requests** to the new branch (`gh pr list`, then `gh pr edit <number> --base
   <next>`).
8. **Delete the old version branch**, locally and on GitHub, only if no open pull request targets
   it and all its commits are in `main` (`git branch --merged main`). If GitHub refuses, say so;
   don't edit its rules.
9. **Report** the link, the checksum and workflow results, which branch is current, that the bump
   commit was pushed, and anything left undone.
