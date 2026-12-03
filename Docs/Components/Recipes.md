# Recipe bundles

Covers `Recipes/`, `Kits/` and `App/src/Scripted/`: how every bundle is defined. Bundler has no bundles of its own; the ones in the repository are the folders of `Recipes/`.

## Layout

A build needs only Bundler and the recipe: the libraries come with Bundler and the baseline is part of the recipe.

```
Recipes/                       what a build is given (--recipes), nothing else
  <name>@<requirements>/
    recipe.json                name, description, system, order, requires, services table and, to download Debian packages, the baseline
    build.cs                   fills the payload, on the build computer (plain code: no directives, no usings)
    install.cs                 install and uninstall, compiled at build time (the same)
    info/                      about the recipe, for people: nothing in it is part of a build
      review.md                where the licenses were read and where they were not
    assets/                    text and image files the build uses (its working folder is the recipe folder)
      licenses/<name>.txt      the full text of every license the services table names
    installed-packages.txt     required with a baseline: the packages the baseline system has
    repository-keys.gpg        required with a baseline: the public keys its repositories are signed with
Kits/ScriptKit/                built into Bundler: what install scripts use (protocol, records, apt, tools, systemd, accounts, users and their files, JSON, NuGet feed, Ollama models)
Kits/RecipeKit/                built into Bundler: what build recipes use (downloads, GitHub releases, apt against a baseline, Python wheels, NuGet mirror, Ollama registry, Marketplace)
```

`Kits/` is the source of what is embedded into the executable, kept in the repository as projects in the solution, so they are built, formatted and tested with it; it is not read at run time. A build puts the kits into its scratch folder as `Kits/` beside `Recipes/<id>/` and writes a `Directory.Build.props` into that `Recipes/` folder. The file adds the kit as a project reference and its namespaces as global usings (`build.cs` gets `RecipeKit`, `install.cs` gets `ScriptKit`), so the scripts carry no `#:project` line and no usings. It exists only in the scratch folder, so a script is compiled by Bundler: in the repository an editor sees neither the reference nor the usings, and `dotnet build` of a script fails there. The tests compile every script in a scratch folder laid out like a build's. Bundler also passes `PublishAot=false` and `UseAppHost=false` to both commands as properties: a script is plain managed code that Bundler loads into its own runtime (the default for file-based apps is native AOT, and a launcher executable nothing uses would end up in the bundle), and a property on the command line cannot be overridden by a script. The kits are of the Bundler that builds, so a bundle rebuilt with a newer Bundler gets newer kits, while an installed bundle keeps the DLLs it was installed with.

A recipe bundle's services table is in `recipe.json`, which also lists under `licenses` the file of every license name the table uses (short name to a path inside the recipe, kept in `assets/licenses/`): Bundler carries no license texts. The build copies them into the manifest, and the window shows the ones of the selected bundle (from its file or install records, else from the recipe).

## The id says what the bundle needs

Bundler and every bundle assume Debian-based Linux. `system` in `recipe.json` declares which one a bundle is made for and nothing more: the `distribution` (`ubuntu`, `debian`, `linuxmint`, ...) and the `architecture` (dpkg's names, `amd64` or `arm64`) always, and when needed the `release` and the `kernel`. The id is built from the name and those parts, never typed: `node@debian-amd64`, `gimp@ubuntu-24.04-amd64`, `a2000@ubuntu-24.04-amd64-kernel-7.0.0-31`. A part that is not set does not matter to the bundle and is not in the id. How a system came to be (an installer drive, an image) is not a requirement and is never in an id. The recipe folder, the file name and the manifest all have to say the id that name and requirements make, so a recipe cannot claim one thing and name another.

A computer fits when every part that is set fits. The distribution fits when it is the computer's own or one it is based on: the computer's lineage is its `os-release` `ID` followed by `ID_LIKE` (`ubuntu, debian` on Ubuntu, `linuxmint, ubuntu, debian` on Mint), so a bundle for `debian` fits every Debian-based computer, one for `ubuntu` fits Ubuntu and its derivatives. A release fits only on the distribution itself, because a derivative numbers its releases differently (Mint 22 is not Ubuntu 22): it fits itself and its point releases (`24.04` fits `24.04.5`, `24.04.5` fits only itself). A kernel fits with any suffix (`7.0.0-31` fits `7.0.0-31-generic`). Only coarse parts belong in an id; finer requirements, such as minimum package versions, belong in the manifest.

Install, uninstall and reinstall take a bundle name without its requirements (`gimp`) as well as an id. The name then stands for one variant: the installed one, else the one that fits the computer best. Closer is better: a bundle for `ubuntu` beats one for `debian` on Ubuntu, and one that names a release or kernel beats one that does not. Nothing fitting, or several fitting equally, is an error that lists the variants. `build` of a name builds every variant that has a recipe.

The baseline is a different thing: an input of the build, the package list of one system that packages are resolved against (the bundle carries what that system lacks) and the apt repositories they come from. It belongs to the recipe, because it describes a system that only the recipe's author knows, and refreshing it should not need a new Bundler. The `baseline` object of `recipe.json` has an `id` and the `sources` (each an `uri`, its `suites` and `components`). Beside it the recipe has two files of fixed names: `installed-packages.txt`, the packages the system has installed in the format of `/var/lib/dpkg/status`, and `repository-keys.gpg`, the public keys the repositories are signed with, which the recipe carries so the build does not depend on the build computer having the right keyring package. The architecture is the one of `system`. The keys have to come from a source you trust, such as the distribution's keyring package. A recipe that downloads no Debian packages has no baseline. Recipes that build for one system each carry a copy of its list (about half a megabyte); `Scripts/Baseline.cs` trims any system's `/var/lib/dpkg/status` into a package list, and `Scripts/UsbTarget.cs status` refreshes the copies of the installer drive's system. The manifest records the baseline's id and the SHA-256 of its list, to tell which system a bundle was resolved against. A bundle built against a baseline works wherever its declared requirements fit and its packages' dependencies are met, which only a test on that system shows.

## Build

A build script is given the recipe's `system` (`build.Target`) beside its baseline, so what a recipe is made for, such as the a2000 recipe's kernel, is written once.

`recipe.json` is read without running anything. The build needs the .NET SDK. It puts the recipe and the kits into a scratch folder in the cache and, with its own `HOME` and NuGet folder and with no build server left running, runs `dotnet run build.cs` and compiles `install.cs` (both with those properties) to `install.dll`, with the libraries as DLLs beside it. The scratch folder is the same on every build because compiled DLLs contain source paths: moving it would make an unchanged bundle look changed. The compiled script is asked for its protocol version through the same host an install uses, so a script Bundler cannot load fails the build.

The bundle holds `manifest.json` (right after the checksums, so listing never reads further), `payload/` and `script/` (the DLLs, and `install.cs` for inspection, which nothing proves the DLL was built from). The manifest carries the id, name, requirements, protocol version, .NET version, services table and the full license texts, so an offline computer needs no recipe and no change to Bundler for a new bundle.

## Running a script

Bundler starts a second copy of itself, `Bundler run-script install.dll <verb> ...`, which does nothing but load the DLL into the .NET runtime Bundler carries and call its entry point. No SDK is needed. The process has the rights of its parent (root during an install): the separation keeps a script out of Bundler's process but is not a sandbox. Bundler and a script share no assemblies or types, only the protocol, which keeps a script independent of Bundler's code. It does depend on Bundler's .NET runtime, so Bundler must never be trimmed or compiled to native code (a trimmed runtime can miss what a script calls, and a native build cannot load a DLL).

Protocol version 1: the verbs are `info`, `install` and `uninstall`; the options `--records`, `--payload` and `--user`. The script writes one JSON object per line: `log` (`level`, `message`), `component` (`name`, `version`; build recipes use the same messages), `info` (`protocol`) and finally `result` (`success`, `message`). Other lines are logged as they are. A run has succeeded only with a successful `result` and exit code 0. Cancelling kills the process and what it started.

## Install and uninstall

Before unpacking, Bundler refuses a bundle whose format, protocol or .NET version it does not support, or whose requirements this computer does not meet, naming the first that fails. It compares only what the id can say: it does not check that the packages a bundle leaves out, because its baseline has them, are installed here. A computer without them makes apt refuse the install, which changes nothing. After the checksums are verified the engine asks the script for its protocol, copies `script/` and the manifest into the records, and only then runs `install`, so an install that stops part way can be uninstalled with its own script. Uninstall runs the saved script; it needs neither the bundle file nor the recipe, and the saved manifest keeps the bundle listed with the requirements of what is installed. A failed uninstall keeps the records.

`ScriptKit` records added apt packages, including the shared `apt-leftover`. A bundle that found a package already installed does not own it, so uninstalling the owner removes it from under the other.

## Limits

- The packages a bundle assumes are present are not recorded or checked before the install, so the declared requirements are a minimum and not a guarantee.
- Every recipe here declares Ubuntu 24.04 amd64 (the a2000 recipe also the kernel of the installer drive); support for another system means another recipe or a recipe with a baseline of that system.
- A build downloads the latest stable release of each component, except where one only works in one line: open-code takes the newest 2.x (Auto Remote drives it), the dotnet and NuGet recipes cover the 10.0 and 11.0 channels, avalonia brings the xunit v3 3.x line `Avalonia.Headless.XUnit` needs, and a2000 takes the newest driver series whose prebuilt modules fit the kernel.
- Recipes run as root, like every build, although nothing a recipe does needs it. A recipe is a program: only use ones you trust.
- A signature says which computer built a bundle, not that its recipe or downloads can be trusted. There is no license approval gate, provenance record, `check` verb or cooperative cancel.
- A later .NET runtime in Bundler could change how a saved script behaves; keeping built scripts to test new Bundler builds against is not automated.
- The logic in `install.cs` files has no unit tests of its own; the kits it calls do, and `RecipesTests` checks every recipe's files. `Scripts/Verify.cs` is how a recipe is verified: it installs, checks and uninstalls the built bundles on a replica of their system, so every recipe needs a check in `Scripts/Verify/checks.sh`.
