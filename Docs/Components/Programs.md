# Programs that are not Debian packages

Covers `RecipePython`, `RecipeOllama`, `RecipeMarketplace`, `RecipeGitHub`, `RecipeWeb` (RecipeKit) and `ToolSetup`, `ArchiveToolScript`, `OllamaModels` (ScriptKit): how bundles carry what the archive does not provide. Everything is resolved or downloaded at build time and installs with no network.

## Downloads

`RecipeWeb` reads pages and downloads files through the cache, which keeps a file under its address and name (two programs may both call a file `LICENSE`): resumed when cut short, checked against the checksum the publisher states and hard-linked into the payload. `RecipeGitHub.Newest` takes the newest stable release whose tag matches a pattern and the assets wanted, with GitHub's own checksum.

## Python wheels

`RecipePython` runs `pip download` for the Python of the target (3.12, every glibc tag up to the target's) with `--only-binary`, so a package without a wheel fails the build. The license of each wheel comes from its `METADATA` and is judged against the permissive list; the table goes into the bundle as `python-licenses.tsv`. The install puts the wheels into a virtual environment of its own with `pip install --no-index --find-links`, so nothing touches the system Python.

## Archive tools

`ToolSetup` unpacks an archive into `/opt/<program>/<version>` (through a `.partial` folder, dropping the archive's top folders as asked) and links commands into `/usr/local/bin`. Versions sit next to each other; the newest folder counts as installed, and the decision (missing: install, older: replace, same: skip, newer: keep) is `InstallDecisions`. A command that exists and is not a link into the program's folder is left alone and reported; a command whose file is not in the archive is skipped. An uninstall removes the links that still point into the folder and the folder. `ArchiveToolScript` is the whole install script of a program that is one archive (node, python, open-code). The `python` recipe has no `python3` or `pip3` command on purpose: `python3` must stay the system's Python.

## Ollama models

`RecipeOllama` downloads a model from the registry in parallel resumable chunks, checked against their SHA-256 and kept in the cache. `OllamaModels` installs it on the offline computer (`ollama-models` and `model.info` in the payload), shared by the `gemma` and `chroma-db` recipes. Files are moved when the payload and Ollama's folder are on one disk. An identical model is skipped, a changed one of the same name replaces the old one and the files nothing uses any more are removed, and a model that was there before the bundle is never removed by it.

## VS Code extensions

`RecipeMarketplace` asks the Marketplace for the newest stable release for linux-x64 of each extension, follows `extensionDependencies` and `extensionPack` and writes `extensions.tsv` in install order.
