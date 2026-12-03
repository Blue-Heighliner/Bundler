# License review of python

## What the bundle does

The newest stable CPython (3.15) from python-build-standalone, an Astral project that builds Python so that it needs nothing from the computer but the C library, with pip, venv, the headers and Tcl/Tk. It is installed in `/opt/python/<version>` with the commands `python`, `python3.15`, `pip` and `pip3.15` in `/usr/local/bin`. The command `python3` stays the system's Python 3.12, which the operating system itself uses. A Python of the same or a newer version that is already there is kept. Without a network, `pip` installs from wheels that were brought along (`pip install --no-index --find-links FOLDER NAME`); the wheels of the `chroma-db` bundle are an example.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **CPython and the libraries built in**: `licenses/LICENSE.cpython.txt` and the other texts in the `licenses` folder of the full build of the same python-build-standalone release (20261110): Python-2.0 and CNRI-Python for the interpreter; OpenSSL 3 (Apache-2.0), SQLite (public domain), zlib, zlib-ng, bzip2, xz (0BSD), zstd, libffi, expat, libedit, ncurses (X11), mpdecimal, libuuid, libX11, libXau, libxcb, Berkeley DB (Sleepycat), Tcl/Tk and Tix (TCL) read; pip's own `licenses` folder inside the archive read for the packages it carries
