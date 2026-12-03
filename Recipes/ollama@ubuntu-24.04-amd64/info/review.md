# License review of ollama

## What the bundle does

Ollama as a local-only systemd service on `127.0.0.1:11434` (no cloud features, one model at a time, kept loaded for 30 minutes). It runs the models of other bundles, such as `gemma`. A computer with an NVIDIA GPU makes the service wait for the driver before it starts.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **Ollama**: upstream repository license (MIT); not read in full: the tarball's third-party notices for llama.cpp, ggml and others, and the CUDA terms (from the previous project's review, not re-read)
