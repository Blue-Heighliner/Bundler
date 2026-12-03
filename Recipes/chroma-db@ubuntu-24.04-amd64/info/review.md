# License review of chroma-db

## What the bundle does

The ChromaDB vector database and the Nomic embedding model (`nomic-embed-text`) that turns text into the vectors it stores. ChromaDB comes as Python wheels that install, with no network, into a virtual environment of its own in `/opt/chroma-db/venv`, with the `chroma` command in `/usr/local/bin`. It runs as the systemd service `chroma-db`, enabled at boot, as the `chroma` user on `127.0.0.1:8000` (nothing else on the network can reach it), with its data in `/var/lib/chroma-db` and no telemetry. The model goes into Ollama (needs the `ollama` bundle), which serves the embeddings at `http://localhost:11434`; ChromaDB's own default embedding model is downloaded from the internet, so collections are made with the Ollama embedding function and `nomic-embed-text:latest` (`chromadb.utils.embedding_functions.OllamaEmbeddingFunction`, which needs the `ollama` Python client that is installed with ChromaDB). An uninstall removes the service, the environment and the model and keeps the data folder and the `chroma` user while there is data in it.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **ChromaDB and its Python packages**: the wheel metadata of all 84 wheels (SPDX expression, license field or classifiers, written into `python-licenses.tsv`; all permissive or MPL-2.0 at file level); `LICENSE` of the chromadb wheel not read in full
- **Nomic embed text**: `LICENSE.txt` of the model in the Ollama registry (Apache-2.0, read)
- **Python virtual environments**: Debian copyright files of `python3.12`, `python3-pip-whl`, `python3-setuptools-whl` and `python3-pkg-resources`, searched for non-commercial, research-only or similar terms and have none
