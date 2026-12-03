# License review of virtual-testing

## What the bundle does

The packages for testing programs automatically on virtual screens, from the Ubuntu 24.04 archive: Xvfb with xauth and the Openbox window manager (a virtual X11 screen), Cage (a virtual Wayland screen), the tools that type, click and move windows (xdotool for X11, wtype and wlrctl for Wayland) and the tools that take and compare pictures of the screen (scrot for X11, grim for Wayland, ImageMagick). Nothing starts by itself: a test starts what it needs, for example `Xvfb :99 &` and `DISPLAY=:99 openbox &`, or `WLR_BACKENDS=headless cage -- PROGRAM`.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **all packages**: Debian copyright files of every package and of the ImageMagick, wlroots and X.Org libraries that come with them (Expat/MIT, BSD-3-Clause, GPL-2+, GPL-3+, LGPL-2.1+, LGPL-3+, CC0-1.0; ImageMagick is "Apache-2.0 with an additional preamble"; scrot's `MIT-feh` is an MIT variant), searched for non-commercial, research-only or similar terms and have none
