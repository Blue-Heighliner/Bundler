# License review of open-code

## What the bundle does

OpenCode, the AI coding agent for the command line, which runs the models of the local Ollama (such as `gemma`). It comes from the releases of `anomalyco/opencode` (the baseline x64 build, which runs on every x86-64 CPU), checked against the SHA-256 checksum GitHub publishes. Auto Remote drives OpenCode 2.x, so the newest stable 2.x release is taken (the repository's "latest" release is a 1.x one). It is installed in `/opt/open-code` with an `opencode` command in `/usr/local/bin`; an OpenCode that is the same or newer is kept. Needs `git`, which OpenCode runs for project detection and file status.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **OpenCode**: the repository `LICENSE` at the release tag (MIT) and the npm package metadata (MIT); not read: the licenses of the JavaScript dependencies compiled into the program, since the release carries no third-party notices file
