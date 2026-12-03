# API

The surface of Bundler is its command line and the bundle files it reads and writes; the window is a front end to the same engine. This document covers the design and flow of that surface, not the internals.

## Shape

One executable. Without arguments it opens the window; with arguments it runs a command and exits with `0` (done), `1` (failed, the reason is on stderr) or `2` (usage error). Everything that changes the computer goes through the same engine in both front ends, so they behave the same. Log lines go to stderr in a fixed format (`==> ` headings, indented details, `WARNING:` and `ERROR:`) because the window reads exactly that format back from the elevated child process.

| Command | Where | What it does |
|---|---|---|
| `list` | anywhere | One row per bundle: `not built`, `available` (file in the Bundles folder), `installed` or `outdated` (installed, but the bundle file was changed after the install), with its target system and when the bundle file was last changed. A bundle file whose signature does not verify is marked `UNVERIFIED`; after the rows, why, and the files in the folder that cannot be installed, grouped by reason. |
| `build <bundle...\|all>` | online computer | Downloads the latest stable version of everything the bundle needs and packs it into `<name>.bundle` in the Bundles folder (or `<name>.bundle.001`, `.002`, ... with `--max-size`), replacing the files there, or does nothing if they already hold exactly that in that layout. |
| `install <bundle...>` | offline computer | Installs the bundle file found in the Bundles folder, after the bundles it needs. A bundle that is installed already is skipped: reinstall it to use a different file. |
| `reinstall <bundle...>` | offline computer | Uninstalls the bundles that are installed and installs all of them again from their files, asking once. Refuses before changing anything if another installed bundle needs one of them. |
| `uninstall <bundle...>` (`remove`) | offline computer | Removes what the bundle installed. Refuses while another installed bundle needs it. |
| `key` | anywhere | Lists the trusted keys: name, fingerprint, and which is this computer's. |
| `key export <file>` | online computer | Writes the public key of this computer's signing key (made when there is none) and prints its name and fingerprint. |
| `key trust <file> [name]` | offline computer | Trusts a key, under the name in the file unless one is given. Shows name and fingerprint and asks unless `-y` is given. |
| `key rename <key> <name>` / `key untrust <key>` | anywhere | Renames or stops trusting a key, given by name or fingerprint. |

Options: `-y/--yes` (do not ask), `--allow-unverified` (install bundles without a verified signature after warning, without asking; `-y` alone refuses them), `--bundles PATH` (the folder with the bundle files), `--recipes PATH` (the folder with the recipes), `--max-size SIZE` (build only: no bundle file may be bigger than SIZE, a bigger bundle is split into parts of exactly SIZE with a smaller last part; `4G` and `700M` are decimal, `4GiB` and `700MiB` binary, plain numbers are bytes, at least 1 MB).

On Linux the app always runs as root. If it is started as anyone else it asks for the password (`sudo` in a terminal, `pkexec` otherwise), starts itself again as root with the same arguments and returns that run's exit code.

## Bundle ids

Every bundle is named by an id, `name@requirements` (such as `gimp@ubuntu-24.04-amd64`), and `list` shows every one that has a recipe in the recipes folder (`Recipes` next to the executable, or `--recipes PATH`), a file in the Bundles folder or an install on this computer. They work with the same commands, by id or by name without what it needs when that is unambiguous; `build` needs the recipe and the .NET SDK, and `build all` leaves out those without a recipe here. `install` refuses one whose requirements this computer does not meet. `run-script` is how Bundler hosts an install script in a second process and is not meant to be typed.

## Bundles folder

The Bundles folder is `Bundles` next to the executable, or the folder given with `--bundles PATH`. A bundle file is named `<name>.bundle`, or `<name>.bundle.001`, `.002`, ... when it is in parts; all commands read parts as if they were one file, and `list` shows the number of parts and marks an incomplete set. Bundles have no revision numbers: a file holds the versions that were latest when it was built. To move a computer to a newer file, reinstall the bundle. A file is signed by the computer that built it; `install` and `reinstall` warn about one that no trusted key verifies and ask before anything changes.

## Where the app keeps its files

The app reads no environment variables as settings. Because it always runs as root, what it keeps for itself is in `BlueHeighliner.Bundler` inside root's app data folder (`/root/.config` on Linux):

| Folder | Content |
|---|---|
| `cache/` | Build cache: downloads, the private .NET SDKs used to mirror NuGet packages, apt state, the scratch folders of recipe builds. |
| `state/` | What is installed, per bundle. |
| `keys/` | `signing.pem`, this computer's private signing key (readable by root only, made at the first build), `signing.name`, its name if one was given, and `trusted/<name>.pem`, the public keys it trusts (numbered, `<name>-2.pem`, when two share a name). |

The bundle files are in `Bundles` next to the executable, or in the folder given with `--bundles`; they are the only thing a person moves around. Fixed places elsewhere: `/var/tmp` for unpacking a bundle while it installs, and `/opt/bundler/nuget-feed` for the offline NuGet feed.
