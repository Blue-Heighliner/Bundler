# License review of ollama

## What the bundle does

The latest stable Ollama Control Panel (`Markwardt-Labs/Ollama-Control-Panel`, 1.0.1 at the last build) in `/opt/ollama-control-panel` with an app finder entry; its icon (`assets/ollama-control-panel.svg`) was drawn for this recipe, since the app ships none. It runs as the user who starts it and asks for an administrator password through polkit for each change to the service; only members of the `adm` or `systemd-journal` group see the log in it. Settings made in it are written to `zz-ollama-control-panel.conf`, which sorts after the bundle's drop-ins and so wins over them; an uninstall leaves that file and says so. Ollama as a local-only systemd service on `127.0.0.1:11434` (no cloud features, one model at a time, kept loaded for 30 minutes). It runs the models of other bundles, such as `gemma`. A computer with an NVIDIA GPU makes the service wait for the driver before it starts.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **Ollama**: upstream repository license (MIT); not read in full: the tarball's third-party notices for llama.cpp, ggml and others, and the CUDA terms (from the previous project's review, not re-read)
- **Ollama Control Panel**: the repository `LICENSE` (MIT) and the release's `THIRD-PARTY-NOTICES.txt`, for 1.0.1. Read in the notices: the shared MIT text, the OFL-1.1 of the Inter font and the Avalonia, CommunityToolkit.Mvvm, MicroCom and Tmds.DBus blocks. The Skia and HarfBuzz section is identical, library for library, to the one of the Auto Remote notices, whose review (see that recipe) was relied on and not repeated. The .NET runtime's third-party notices (58 entries) were not read line by line: they were listed and searched by program for non-commercial, research-only, evaluation-only and field-of-use terms, with none found. Which of the listed libraries are really built into the app was not checked, so all that the notices name are recorded
