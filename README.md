# Bundler

[![Release](https://img.shields.io/github/v/release/Blue-Heighliner/Bundler)](https://github.com/Blue-Heighliner/Bundler/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Build](https://github.com/Blue-Heighliner/Bundler/actions/workflows/build.yml/badge.svg)](https://github.com/Blue-Heighliner/Bundler/actions/workflows/build.yml)
![Coverage](.github/badges/badge_linecoverage.svg)

Bundler is a desktop app (and command line) that builds **bundles** on an online computer and installs, updates and removes them on an offline Debian-based computer. A bundle is one file (`git@ubuntu-24.04-amd64.bundle`, `dotnet@ubuntu-24.04-amd64.bundle`, ...; or numbered parts when built with a size limit) holding everything it needs: Debian packages, binaries, VS Code extensions, NuGet packages, models. It is built with [Avalonia](https://avaloniaui.net/) on .NET 10 as a self-contained single-file executable; the third-party licenses it ships with are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). For internal use inside one organization only, every bundle is a recipe under `Recipes/` (see [Bundles.md](Bundles.md) for the list and what was left out).

## Requirements

- A Debian-based Linux system (Debian, Ubuntu, Mint and so on; `os-release` says `debian` in `ID` or `ID_LIKE`), x86-64 or arm64, with `dpkg`, `apt-get`, `tar` and `sudo` or `pkexec`, to build or install bundles. On Windows run it in WSL. Each bundle names the distribution it is made for, such as Ubuntu 24.04, and refuses to install anywhere else; Bundler's own bundles are made for the Ubuntu 24.04.5 desktop (HWE kernel 7.0.0-31) that the installer USB drive installs. Installing needs free space in `/var/tmp` about the size of the bundle. No separate .NET runtime install is needed: the executable is self-contained.
- To build: internet access, the .NET 10 SDK (a build compiles the recipe), the recipe folders (`Recipes` next to the executable, or `--recipes PATH`; they are in this repository), `apt-get`, `apt-cache` and `dpkg-deb` for bundles that use Debian packages, `python3` with pip for `chroma-db`, and free disk space of about twice the bundle size (the `gemma` bundle is about 19 GB).

## Installing

Download the executable from the latest [Release](https://github.com/Blue-Heighliner/Bundler/releases/latest):

- **Linux** - download `Bundler`, mark it executable (`chmod +x Bundler`), and run it. The release holds the executable only: to build bundles, also take the `Recipes` folder of this repository.

## Using it

The app always runs as root: started as anyone else it asks for the password (`sudo` in a terminal, `pkexec` otherwise) and starts itself again, so it has one app data folder (root's) for its cache and install records. The bundle files are in a `Bundles` folder next to the executable (`--bundles PATH` uses another folder). **Build** on the online computer writes `<id>.bundle` (the name and the system it is made for) into it, replacing the file that is there; copy the files you want into the `Bundles` folder next to the app on the offline computer and **Install** them there. To move a computer to a newer bundle file, reinstall the bundle. Bundles are signed when built: bring the build computer's public key to the offline computer separately (`Bundler key export`, then `Bundler key trust`, or Keys in the window). A bundle whose signature does not verify can still be installed, after a warning. Running the app without arguments opens the window; with arguments it is a command line (`Bundler list`, `build git`, `install vs-code`, `uninstall vs-code`). Tick any number of bundles in the window, but only one action (build, install or uninstall) runs at a time. See [Docs/Usage.md](Docs/Usage.md) for the details.

## Documentation

| File | What it covers |
|---|---|
| [Bundles.md](Bundles.md) | The bundles, and what was left out on purpose |
| [Docs/Api.md](Docs/Api.md) | The command line, the bundle file format and where the app keeps its files; running as root |
| [Docs/Usage.md](Docs/Usage.md) | Worked examples: building, moving, installing, updating, reinstalling, uninstalling, the window |
| [Docs/Architecture.md](Docs/Architecture.md) | Why the app is built the way it is |
| [Docs/Project.md](Docs/Project.md) | Scripts, publishing and workflows of this repository |
| [Docs/Components/](Docs/Components/) | Internals: the bundle file and installing, recipes, apt, NuGet mirror, other programs and models, install state and elevation |
