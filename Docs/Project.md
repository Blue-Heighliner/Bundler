# Project

Documentation for this repository's own tooling and workflow.

## Scripts

`Scripts/` holds file-based C# apps (`dotnet run Scripts/<Name>.cs`, from the root) and tasks for automated repository actions. Only what a developer runs by hand is in the folder itself.

- `Scripts/Publish.cs` - cuts a release (see Publishing below). A manual, human-only action.
- `Scripts/Run.cs` - runs the app locally with `dotnet run`, using the repository's `Bundles/` and `Recipes/` folders (`--bundles`, `--recipes`).
- `Scripts/Baseline.cs` - trims a system's `/var/lib/dpkg/status` into the package list of a recipe's baseline.
- `Scripts/UsbTarget.cs` - rebuilds the system the installer USB drive installs (for testing bundles on exactly the target, in `/var/tmp/usb-target`) and refreshes the package lists of the recipes.
- `Scripts/Verify.cs` - end to end verification of the built bundles: installs, checks and uninstalls each alone and all together on the target system in a QEMU virtual machine without network, with a reboot, and checks that unsigned and changed bundles are refused. Run it before shipping a new set of bundles; it needs the system `UsbTarget.cs create` makes, `sudo`, KVM and the bundles built on the same computer. Per-bundle checks are in `Scripts/Verify/checks.sh`, what the machine does in `Scripts/Verify/guest.sh`.
- `Scripts/Chroot.cs` - test harness that installs bundles with the published executable inside a throwaway Ubuntu 24.04 chroot under `/var/tmp` (`create`, `sync`, `run`, `user`, `destroy`; `sync` links (or copies, across disks) the repository's `Bundles/` files into `/srv/bundler/Bundles` in the chroot, next to the app, and has the chroot trust this computer's signing key). `create` makes a plain 24.04 chroot; to test on the target system instead, point `BUNDLER_TEST_ROOT` at the copy `UsbTarget.cs reset` makes. Needs `sudo` and `mmdebstrap`; nothing it does as root leaves the chroot folder.

## Publishing

Run `Scripts/Publish.cs` locally to cut a release:

1. It prompts for the version to publish (e.g. `1.2.3`) - `App/App.csproj` carries no `<Version>` of its own, so this is what actually gets built and published.
2. It creates the GitHub Release (and its underlying tag) for that version locally via `gh release create` - done locally because a repo ruleset blocks the default `GITHUB_TOKEN` from creating tags.
3. It dispatches `build.yml`'s `workflow_dispatch` trigger with the version as input. The workflow verifies the dispatcher has Admin permission on the repo, refuses to run from anything but `main`, publishes the self-contained single-file executable for Linux (x64), and uploads them alongside `THIRD-PARTY-NOTICES.txt` as release assets.
4. It waits for that run to finish, rolling the release/tag back if the workflow fails, so a failed publish never leaves one behind. If it can't confirm the run happened at all, it leaves the release in place instead, rather than risk deleting one that's still running.

## Workflows

- `.github/workflows/build.yml` - builds, verifies formatting (`dotnet format --verify-no-changes`, never applies fixes), and runs tests on every push/PR to `main`; its `publish` job (see Publishing above) only runs on `workflow_dispatch`, gated on the dispatcher having Admin permission on the repo and the run being on `main`.
- `.github/workflows/codeql.yml` - CodeQL security analysis on push/PR to `main` and a weekly schedule.

## Tests

`Recipes/` holds the bundles and `Kits/` the libraries their scripts use (projects in the solution, so they are built, formatted and tested with it); Kits are embedded into the app and a recipe carries its own baseline, so a build needs only the app and a recipes folder. `Tests/src/Unit` holds tests without real I/O against external systems (mocks for the dependencies under test; the archive and file tests use temporary folders) and `Tests/src/Integration` the ones that compile or read the real recipes: every recipe's `build.cs` and `install.cs` is compiled the way a build compiles it, with warnings counted as errors and nothing run, which is the only check of a script short of building its bundle and takes about a minute. The window is tested headless with Avalonia.Headless. Installs and builds against the real system are tried with `Scripts/Chroot.cs` and verified with `Scripts/Verify.cs`, not in the test project.
