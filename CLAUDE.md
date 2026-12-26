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
the next version number, except the signing stop (step 5), which needs the owner's passphrase. Stop
also if a step fails, and say which. A release is not done until it is published and the next branch
exists. This is adapted from Dunbrec's and Angland's. These steps have not yet been run for Styria:
if one doesn't fit, say so rather than improvising.

1. **Check.** The tree is clean but for what is meant to go. `dotnet build Styria.slnx` (warnings
   are errors) and `dotnet test` pass. The version in `Directory.Build.props` is not that of a
   published release (`gh release list`). `src/Styria.Code/update-key.pub` holds a real key, not the
   `REPLACE_ME` placeholder (the Release workflow fails while it does).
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
5. **Signing stop (the one place to stop and ask).** Installed copies install an update only if
   `SHA256SUMS.txt` carries the owner's minisign signature, and only the owner has the key's
   passphrase. **Open a terminal for them at the repo root** (`Start-Process powershell.exe -WorkingDirectory
   <repo> -ArgumentList '-NoExit'`), then tell the owner to run
   `powershell -ExecutionPolicy Bypass -File ./tools/sign-release.ps1` in it (it checks the draft's files against `SHA256SUMS.txt`, asks for
   the passphrase, signs, checks the signature against the key in the repo and uploads
   `SHA256SUMS.txt.minisig`), and wait. Then check `gh release view v<version> --json assets` lists
   `SHA256SUMS.txt.minisig`. Never ask for the passphrase, read the secret key, copy
   `%USERPROFILE%\.minisign` anywhere, or put the key in a workflow. Re-running the Release
   workflow on the draft deletes the signature: sign again.
6. **Publish it:** `gh release edit v<version> --draft=false --latest`. Not before the draft lists
   `SHA256SUMS.txt.minisig`: an unsigned release can't be installed by anyone. Check the tag
   `v<version>` is on the pushed commit. A published release and its tag can't be changed; if
   something is wrong, raise the version.
7. **Start the next version branch** from `main`: `git switch -c <next> main`, `<next>` being the
   next minor number unless told otherwise. First commit: raise `<Version>` in
   `Directory.Build.props` to `<next>`, stage that file by name and commit as
   "Start X.Y.Z: bump the version", then `git push -u origin <next>`. The release workflow refuses
   to build while the version matches a published release. The release is not done until the bump
   commit is on GitHub: check with `git status -sb` that the branch is not ahead of
   `origin/<next>`.
8. **Move open pull requests** to the new branch (`gh pr list`, then `gh pr edit <number> --base
   <next>`).
9. **Delete the old version branch**, locally and on GitHub, only if no open pull request targets
   it and all its commits are in `main` (`git branch --merged main`). If GitHub refuses, say so;
   don't edit its rules.
10. **Report** the link, the checksum and workflow results, which branch is current, that the bump
   commit was pushed, and anything left undone.
