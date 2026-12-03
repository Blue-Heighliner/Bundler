# License review of dotnet

## What the bundle does

The .NET 10 and .NET 11 SDKs side by side in `/usr/share/dotnet`, and the offline NuGet feed, set up so that C# builds without internet whichever SDK and target framework a project uses: NuGet restore uses only the offline feed (machine-wide and for every user), and .NET telemetry is off. `dotnet` runs the newest SDK (11); a `global.json` picks the 10 one. Both SDKs build net10.0 and net11.0 projects offline: the runtimes and targeting packs of both are in the same folder, and the feed holds the packages of a restore for net10.0 with the 10 SDK and of one for net11.0 with the 11 SDK, so packages that follow the .NET release (`Microsoft.Extensions.*`, the runtime packs, EF Core and so on) are there in their 10.x and their 11.x versions. A build takes the newest SDK of each of the two channels (10.0 is the long term support release, supported until 2028); other channels are not brought. The install adds what is missing next to what is already in the folder (an older patch version of a channel stays beside the new one, and the muxer is replaced only by one from a newer host), and an uninstall removes only what the install added, after stopping the build servers still running from the folder (a server left running without its files fails the builds after a reinstall).

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **.NET 10 and 11 SDKs**: `LICENSE.txt` in the tarball
- **Offline NuGet feed**: nuspec SPDX expressions, checked automatically at build time
