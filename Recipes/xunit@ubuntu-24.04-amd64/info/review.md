# License review of xunit

## What the bundle does

xunit v3 only (no xunit 2.x), with Moq and coverlet.collector. Create projects with `dotnet new xunit3 -f net10.0` (the template defaults to net8.0 and offers frameworks up to net10.0; for net11.0 change `TargetFramework` in the project afterwards, which builds offline).

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **xunit.abstractions**: the license URL, `assets/reviewed.tsv` (.NET Foundation)
