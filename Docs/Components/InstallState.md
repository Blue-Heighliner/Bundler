# Install state and elevation

Covers `StateStore`, `BundleState`, `Users`, `Machine`, `Paths` and `Elevator` in Bundler, and `ScriptRecords`, `ScriptUsers`, `ScriptJson`, `ScriptFiles`, `Systemd` and `SystemAccounts` in ScriptKit, which an install script uses.

## Records

`state/<bundle>/` in root's app data folder holds an `installed` file (accounts, time) written last, so a half-finished install is not "installed", the saved install script and manifest, plus record files a script chooses (added apt packages, added feed packages, owned markers, the model name). A marker like `owned-tool` means "this install put it there", the condition for removing it later. The records of all bundles are siblings in one folder, which shared things (the NuGet feed) rely on.

## Uninstall

An uninstall runs the script saved by the install, not the bundle file and not the running Bundler. The script removes what the records say it added; whatever depends on the computer at uninstall time (what apt can remove, which other bundle shares a feed package, whether a folder still holds models) is decided then. `ScriptJson.Unset` removes a key only if it still has the value the install wrote, `ScriptFiles.RemoveBlock` takes out the `# bundler <tag> begin/end` blocks of `SetBlock`, and `RestoreBackup` puts a file's backup back only when the file still holds the marker of the install. An install made by an older Bundler build with built-in bundles keeps its recorded `uninstall.sh`, which still runs.

## Per-user setup

Settings for VS Code, NuGet and Cline are written for every normal account (UID 1000 and up with a home folder, passed to the script as `--user`); files are created with the account's ownership. `ScriptJson.Set` merges keys into JSONC settings files (comments and trailing commas tolerated; a backup is kept only when the original had them).

## Running as root

`Machine.IsPrivileged` is true for root. On Linux `Program` checks it first: when it is false, `Elevator` runs the same executable again through `sudo env ...` (sharing the terminal when stdin is a terminal) or `pkexec env ...` (output read back line by line, parsed with `LogFormat`), passing the original arguments, `--bundles` and `--recipes` full paths and the display variables (`DISPLAY`, `XAUTHORITY`, `WAYLAND_DISPLAY`, `XDG_RUNTIME_DIR`). The root copy resolves its data folder from root's entry in `/etc/passwd`, not from `HOME`.
