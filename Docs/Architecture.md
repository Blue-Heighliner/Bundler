# Architecture

This document explains why Bundler is built the way it is.

## One engine, two front ends, always root

The window and the command line call the same `IBundleEngine`; neither has logic of its own beyond asking questions and showing the log. The alternative, a GUI that shells out to the command line, was rejected because cancellation, progress and errors would then have to be parsed from text.

On Linux the whole app runs as root. Started as anyone else, `Program` starts the same executable again through `sudo` (when there is a terminal to ask in) or `pkexec` and returns its exit code, forwarding the arguments, the absolute Bundles folder and the display variables a window needs. The alternative, elevating only for install and uninstall, would leave two app data folders (the user's and root's), root-owned install records inside a user's home, and a different "installed" answer per user. Always running as root gives one place for state and cache, whoever starts the app. The cost is that the window itself runs as root: the window is an X11 client (through XWayland on a Wayland desktop) and an X server only lets root in when it is given the user's X authority file or told to, which is why the `XAUTHORITY` variable is forwarded to the root copy (GNOME's XWayland uses such a file, so the default Ubuntu desktop works) and why a compositor without one needs `xhost +si:localuser:root` (the app says so when it cannot connect), and files the build writes into the Bundles folder are root-owned.

## Self-contained single file, Debian-based Linux only

The app ships as one self-contained executable so an offline machine needs no .NET runtime. Bundler and every bundle assume a Debian-based Linux system (apt, dpkg, systemd, chown, `/var/lib`), checked once from `os-release` and the presence of `dpkg` and `apt-get`, so nothing has to be ported or guarded per system. A bundle then names the specific distribution it is made for. The alternative, a Windows or macOS build, would need apt reimplemented in C# with its own dependency resolver and signature checking, for no computer that needs it; a Windows user runs Bundler in WSL. Globalization is invariant so the binary also starts on a minimal system without ICU.

## One file per bundle, no versions of bundles

A bundle is the file `<name>.bundle` (or its numbered parts when a size limit split it), built from the latest stable versions of its services. There is no revision number: a second build replaces the file, and a build that would produce exactly the content of the existing file (same checksums) leaves it alone. The alternative, numbered revisions with upgrade and downgrade rules at install, needed the app to decide what is newer and to reconcile two files of the same bundle. Leaving that to the person keeps the app simple: it shows what is installed and what the file holds, install skips an installed bundle, and an update is a reinstall: an uninstall followed by an install of the new file.

## Ubuntu packages resolved in a private apt root

Packages are resolved against the archive named by a recipe's baseline, in a private apt root in the cache, so a build works from any Debian-based host. The baseline's installed state is the package list of the one system a recipe is made for, for the shipped recipes the Ubuntu the installer USB drive installs (24.04.5 desktop, kernel 7.0.0-31-generic), kept in the recipe: the build computes exactly what that system lacks, so nothing guessed from a bare release can conflict with the desktop that is really there (a bundle built against a fresh 24.04 could not install krita on it without removing evince and nautilus). The build refuses a bundle whose install would remove a package of the target. It downloads the `.deb` files and indexes them as a flat local repository. Installing points apt at that folder only, so it works with no network and with apt's own dependency solver.

## NuGet mirrored with a real restore

A hand-written dependency walker would drift from NuGet's resolution rules. The build instead runs a real `dotnet restore`, once with a private SDK of each supported channel (10.0 and 11.0) against a scratch project for that SDK's own target framework, and collects what the global packages folder ends up holding, including runtime packs, then lays it out as a v3 feed. Template packs stay in the bundle, not the feed, because `dotnet new` installs them from files.

## Installs only undo what they did

Every install writes records under `state/<bundle>/` in root's app data folder: what apt added, which packages were added to the feed, which templates and extensions, which settings values. Install also saves the compiled script that undoes it with the records. The alternative, uninstall code that is read from the current bundle file or Bundler, would remove what the current rules say, which is wrong the moment a later build changes a path, a record name or a rule; the saved script removes what the installed version did, whatever bundle file or Bundler build is around. Uninstall removes exactly those records, so a component that was kept because the computer already had a newer one stays. Settings files are edited by key and only removed when the value is still the one the bundle wrote.

## Recipes and compiled install scripts

A recipe bundle keeps what is specific to it out of Bundler: facts in JSON, the build in a C# file and the install in a C# file that is compiled on the build computer and run by a second copy of Bundler on the target. This keeps one language without an SDK on the target and without a second runtime in every bundle. The alternatives were an interpreter for another language (a second language to maintain), compiling on the target (a compiler in Bundler) and a self-contained program per bundle (a runtime copied into every file). The price is that saved scripts depend on the .NET runtime Bundler carries. Every bundle is a recipe; Bundler contains none.

## Bundles are signed, and trust is set up out of band

A bundle carries the code that installs it, which runs as root, and travels on a USB drive. Checksums inside the file only catch damage, so a build signs them and an install tells when no trusted key verifies the signature. The public key reaches the offline computer once, apart from the bundles: a key taken from the bundle, or trusted the first time it is seen, would let whoever can change the drive choose the key. An unverified bundle is a warning and a question, not a refusal, so that a bundle from another build computer or without a key at hand can still be used; the protection is therefore only as good as the person reading the warning, which is why No is the default and `-y` alone does not accept it. The signature is plain ECDSA from the .NET libraries, without certificates or expiry: one organization with a few computers needs to know that a bundle came from its build computer and nothing more, and an offline computer cannot check revocation anyway.

## Verification runs the real thing

Unit tests cover Bundler and the kits, not what a recipe does to a system. `Scripts/Verify.cs` installs the built files on a copy of the target in a virtual machine with no network, which is where wrong files in a bundle, a package that no longer resolves for the kernel and a broken reinstall show. It is a script run before shipping and not part of the test suite or CI, because it needs the built bundles, the target system, KVM and half an hour.

## Licenses are part of the build

NuGet packages and Python wheels have their licenses read at build time and anything outside a permissive SPDX allowlist is reported for a person to review; the result is kept in the bundle. Every other component is reviewed by a person and recorded in the `info/review.md` of its recipe.
