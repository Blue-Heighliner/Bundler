# License review of a2000

## What the bundle does

The NVIDIA Linux driver for the RTX A2000. The kernel modules are prebuilt and signed by Canonical, so they load with Secure Boot on and need no compiler, but each build is for one kernel. The bundle brings the modules for the kernel `system` in `recipe.json` names (the only place it is written, apart from the folder name that follows from it) and no kernel of its own; the build fails if the modules are built for another version of that kernel package than the system's package list has, or if a kernel package would come along. DKMS also compiles a copy during the install and leaves it unused because it matches the prebuilt one, which `dkms status` reports as a difference between built and installed modules. The series is the newest one, at most the series NVIDIA lists as its latest stable release, whose driver packages and modules for that kernel fit together: Ubuntu stops building modules for a kernel once a newer one is out, so the newer series (590, 595, 610, 615) have none that fit 7.0.0-31 and the build takes 580 (580.178.04 at the last build; NVIDIA's own latest was 620 at the last build). The build says which series it skipped and why. After the install, restart. The id names the kernel, so Bundler refuses the install on a computer that runs another one, because the driver only loads with the kernel the modules are for.

The install reports the NVIDIA GPU it finds and warns if there is none or if it is not an RTX A2000 (it installs anyway). A newer driver that is already installed is kept. An older driver of another series cannot be installed next to the bundle's, so its packages are removed first, logged, and not brought back by an uninstall; the same series is simply upgraded. The driver itself could not be tried on a real A2000 (see `Docs/Usage.md`).

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **NVIDIA driver**: `assets/licenses/NVIDIA-Driver-License.txt`; the 580 package (`nvidia-utils-580` copyright file, read in the 2026-11-15 rebuild) has 79 of 92 license paragraphs identical to the text on file; the other 13 are Debian packager commentary (a README question and answer and a 2003 email in which NVIDIA allows redistribution), not license terms
