# License review of avalonia

## What the bundle does

Avalonia 12 packages for desktop targets (browser, Android and iOS need workloads that cannot be installed offline), the packages commonly used with them, and the `dotnet new` templates (`avalonia.app`, `avalonia.mvvm`, `avalonia.xplat` and the item templates).

The stock templates make every project reference `AvaloniaUI.DiagnosticsSupport`, the bridge to AvaloniaUI's paid Developer Tools, a package with no stated license, and call `.WithDeveloperTools()` from `Program.cs`. The template pack (MIT) is therefore installed with those references and calls removed (`TemplatePatcher`, done at build time); the pack is marked as modified in its description, and the generated projects build offline.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **Avalonia.Templates**: the repository's LICENSE at the packaged commit; the package itself declares no license; the template modification is allowed by the MIT license
- **Avalonia.Angle.Windows.Natives**: LICENSE inside the package
- **xunit v3 3.x line, xunit.runner.visualstudio 3.1.5**: the same Apache-2.0 packages as the xunit bundle at an older version; the build's NuGet license check reported nothing to review
