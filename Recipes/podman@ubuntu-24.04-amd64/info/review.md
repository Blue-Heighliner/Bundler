# License review of podman

## What the bundle does

The Podman container engine with what rootless containers need. The version is the one in the Ubuntu 24.04 archive (4.9.3): upstream is at 6.x, but for Linux it only publishes `podman-remote`, a client that needs a Podman service somewhere else, so the newest complete engine packaged for 24.04 is used. Accounts without a range of subordinate user and group ids get one (recorded, and taken away again on uninstall). No container images are included: `podman load` needs images from files. Images and volumes stay on uninstall.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **Podman**: Debian copyright file of podman 4.9.3
- **conmon, netavark, aardvark-dns**: Debian copyright files
- **crun**: Debian copyright file (GPL-2.0+ and LGPL-2.1+)
- **passt**: Debian copyright file (GPL-2.0+ and BSD-3-Clause)
