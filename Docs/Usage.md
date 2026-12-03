# Usage

Runnable examples of the app in different situations.

## Build a bundle on the online computer

```
./Bundler build git
```

Needs the .NET SDK and the recipes folder (`Recipes` next to the app, or `--recipes PATH`). Writes `git@ubuntu-24.04-amd64.bundle` (the bundle's id: its name and the system it is made for) into the `Bundles` folder next to the app (`--bundles PATH` picks another folder). The app asks for the administrator password first, because it always runs as root. Building `all` builds every bundle. Building again replaces the file with one built from the latest versions; when nothing upstream changed the file is left as it is.

### Splitting for FAT32 drives

`--max-size 4G` (or the Max file size box in the window) keeps every file at or under that size: a bigger bundle is written as `git@ubuntu-24.04-amd64.bundle.001`, `.002`, ... with every part exactly that big except the last. A FAT32 USB drive cannot hold a file of 4 GiB or more, so build with `--max-size 4G` (decimal, under the limit) when the drive is formatted that way; drives formatted exFAT, NTFS or ext4 need no limit. Building again with another size re-cuts an unchanged bundle without downloading it again.

## Move it to the offline computer

Copy the `.bundle` files you want into the `Bundles` folder next to the app on the offline computer. A file with the same name is replaced. `list` and the window name any file in the folder that cannot be installed and why (made by an older build, for example). A bundle in parts needs all of its `.001`, `.002`, ... files in the same folder (spread over several drives, for example); the app reads them as one bundle and refuses an install while one is missing.

The app can also run straight from a USB drive that holds `Bundler` and a `Bundles` folder side by side: it finds `Bundles` next to itself, whatever the mount point. Nothing is copied beforehand, but an install unpacks each bundle into `/var/tmp` first, so the computer needs the bundle's size plus 0.5 GB free there (the `gemma` model, 18.7 GB, then moves into place and needs only 2 GB more when `/var/tmp` and `/usr/share/ollama` are on the same disk, the whole model size again when they are not). If the drive is mounted `noexec`, copy `Bundler` to the computer and start it with `--bundles` pointing at the folder on the drive.

## Trust the build computer (once)

Every bundle is signed when it is built, and the signature verifies on a computer that trusts the key. The build computer makes its signing key at the first build. Write the public half to a file there:

```
./Bundler key export desktop.pem
```

Take that file to the offline computer separately from the bundles (a key that travels with them proves nothing), and trust it:

```
./Bundler key trust desktop.pem
```

It shows the key's name and fingerprint: compare the fingerprint with the one the export printed. A key's name is a label for people, the computer's name unless changed, and the exported file carries it; `key trust desktop.pem office` trusts it under another name. `./Bundler key` lists the trusted keys, `key rename <key> <name>` renames one and `key untrust <key>` removes one, where `<key>` is a name or a fingerprint. In the window, Keys does the same: add, rename, remove, and export this computer's key. The offline computer's copy of Bundler has to be trustworthy too, since it does the checking.

The private key stays in root's app data folder (`keys/signing.pem`). Back it up: with a new key, every offline computer has to trust it again and every bundle has to be built again.

## Bundles without a verified signature

A bundle that is unsigned, signed by a key that is not trusted, or changed after signing is marked (`UNVERIFIED` in `list`, a warning triangle and text in the window) and can still be installed. The command line asks after showing the warning; with `-y` there is nobody to ask, so it needs `--allow-unverified` as well. The window asks in a second dialog whose default answer is Cancel. Accept only a file whose origin you know: its script runs with full rights, and nothing shows that it is the one that was built. A file whose content does not match its own checksums is damaged and is never installed.

## Install

```
./Bundler install vs-code
```

Installs `git`, `dotnet` and `ollama` first when `vs-code` needs them and they are not installed yet (its file must be in the folder too). A bundle that is installed already is skipped (see Update). Every service is compared with what is on the computer and the log says what happened to each: installed, replaced with the newer one, skipped (same version) or kept (the computer has a newer one). Per-user setup (VS Code, NuGet and Cline settings and so on) is done for every normal user on the computer.

## Update

Bundles have no version numbers, so the app does not say which file is newer: the window and `list` (which also has a TARGET column) show when the bundle file was last changed, and you decide. To update, copy the new `vs-code@ubuntu-24.04-amd64.bundle` in and reinstall `vs-code` (`reinstall vs-code`, or tick it and press Reinstall in the window): it is uninstalled and installed again from the file. Reinstall refuses, before changing anything, if another installed bundle needs `vs-code` and is not reinstalled with it. Installing a bundle that is installed already is skipped.

## Uninstall

```
./Bundler uninstall vs-code
```

Removes only what the bundle itself installed or replaced, by running the script the install saved with its records, so it works the same with any later Bundler build and with any other bundle file in the Bundles folder. A bundle that another installed bundle needs is refused.

## Recipe bundles

Every bundle comes from a recipe, a folder of files, so a new bundle needs no change to Bundler. On the online computer (with the .NET SDK):

```
./Bundler --recipes /path/to/Recipes build gimp
```

Copy the `.bundle` file as usual. The offline computer needs no recipe and no .NET SDK:

```
./Bundler install gimp
```

## The window

Run the app without arguments. The window is laid out like VS Code: the bundle list on the left (tick any number with the check boxes; each row shows the name and a badge: `missing` when there is no file in the Bundles folder, `available` when there is a file that is not installed yet, `installed`, `outdated` when it is installed but the bundle file is newer than the install: reinstall it), the highlighted bundle's details on the right under the Build, Install, Uninstall and Cancel buttons, the output log at the bottom and a status bar that is gray when Ready and blue while Building, Installing or Uninstalling. The window has no title bar of its own: the minimize, maximize and close buttons are at the right end of the bar with the Build, Install, Uninstall and Cancel buttons, which is also where the window is dragged (double click maximizes) and they stay usable while an action runs. Dragging the dividers resizes the panels. While an action runs every control except Cancel is disabled.

The details show the bundle's name and badge, what it is for, the system it is made for (Target, such as `ubuntu 24.04 amd64`), when the bundle file was last changed (Bundle File), its dependencies and its services table (the table of its recipe: service, version, description, licenses, usage). The Reinstall button in the top bar uninstalls the ticked bundles that are installed and installs all the ticked ones again, asking once. Clicking a license opens its full text in a viewer window, with one tab for each license of that service. Keys in the top bar opens the trusted keys. A notice above the details names bundle files that cannot be installed.

## Things to know

- Workspace trust is off in VS Code (`security.workspace.trust.enabled=false`); without it the C# extension runs in limited mode. Remove that line from `assets/vscode-settings.json` in the vs-code recipe before building if you want the prompts.
- VS Code settings are merged into each user's `settings.json`; comments in an existing file are dropped (a copy is kept as `settings.json.bundler.bak`).
- `dotnet new xunit3` defaults to net8.0, which is not installed; use `dotnet new xunit3 -f net10.0`. The xunit3 and Avalonia templates do not offer net11.0 yet: create the project for net10.0 and change `TargetFramework` to `net11.0` (it builds offline). Both the .NET 10 and the .NET 11 SDK are installed; `dotnet` uses the newest, and a `global.json` picks the other.
- The C# extension tries to download a Blazor WebAssembly debugging helper on first start and logs an error when offline; everything else works.
- The `a2000` bundle brings signed modules for the kernel of its id and no kernel, so restart afterwards; on a computer that runs another kernel Bundler refuses to install it, because the driver only loads with that kernel (build a bundle for the kernel the computer runs). It has not been run on a real RTX A2000 or with Secure Boot enforced; check `nvidia-smi` after the restart.
- The `auto-remote` bundle needs `git`, `dotnet`, `ollama`, `gemma` and `open-code`, so workspaces run the local Gemma model with no network: the bundle writes each account's AI environment (`~/.local/share/AutoRemote/environment.json`, only when missing) with local models as the provider of new workspaces, and `opencode` is on the server's path. OpenCode stays on 2.x, which the Live AI library of Auto Remote drives, and GitHub's "latest" for that repository is a 1.x release. It sets up the server as a systemd user service for every normal account (config in `~/.config/auto-remote/config.json`, created with a new key when missing and never overwritten; the second account's server uses the next port after 52679; its data is in `~/.local/share/AutoRemote`, which the bundle makes sure exists so the data does not move after a first login) and puts the desktop client in the app finder, which connects to the account's own server with its Connect to Local Server button (no key to type). The server's voice input model is downloaded from the internet when it starts, so without a network there is no voice input until a model file is named in `speechModel` in the config; everything else works offline. An uninstall keeps each account's config and data.
- Podman is the Ubuntu 24.04 archive version (4.9.3), not upstream (6.x), because upstream publishes only the remote client for Linux.
- Avalonia's `dotnet new` templates are modified at build time: the stock ones reference the paid-tool bridge package `AvaloniaUI.DiagnosticsSupport`, which has no stated license.
- The `ollama` bundle puts Ollama Control Panel in the app finder. Changes to the service ask for an administrator password, and its log view needs an account in the `adm` or `systemd-journal` group (the first account of an Ubuntu install is in `adm`). Settings made in it win over the bundle's and stay after an uninstall; delete `/etc/systemd/system/ollama.service.d/zz-ollama-control-panel.conf` to drop them. Downloading a model in it needs a network.
- Gemma 4 26B needs about 24 GB of RAM or more. Ollama uses a GPU when the NVIDIA driver is installed (the `a2000` bundle).
