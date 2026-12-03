# NuGet

Covers `RecipeNuGet`, `RecipeDotNet`, `RecipeNuGetPackages`, `RecipeNuGetLayout`, `RecipeNuGetLicenses`, `RecipeTemplatePatcher` (RecipeKit) and `NuGetFeed` and `NuGetBundleScript` (ScriptKit): an offline package feed that behaves like nuget.org.

## Mirror

`RecipeDotNet` finds the latest SDK of each channel (10.0 and 11.0), downloads it into the cache and runs it privately. `RecipeNuGet` restores, once per SDK, a scratch project for that SDK's own target framework that references the requested packages (latest stable unless `Id@version` for one exact version, `Id@10.*` for the newest stable 10.x, or `Id@dotnet` for the newest stable one that goes with the target framework being restored, which packages that follow the .NET release use; `?Id` optional; `=Id` without dependencies), plus the runtime packs for linux-x64 and win-x64. Every restore lands in one package folder, so the feed is the union. The packages are copied into the layout `id/version/id.version.nupkg` with `.sha512` and `.nuspec` (NuGet only treats a folder as a hierarchical feed when those hash files exist). The package list of a recipe is its `assets/packages.txt`.

## Feed on the offline computer

`/opt/bundler/nuget-feed` is shared by all NuGet bundles. Installing adds only the versions the feed does not have; older versions stay, and only versions the bundle added are removed on uninstall. A version two bundles ship is recorded by the second as shared; when the first is uninstalled the version is handed over to the second (the records of all bundles are siblings in the state folder). The `dotnet` recipe writes machine-wide and per-user `NuGet.Config` files that list only this feed.

## Templates

Template packs (such as `xunit.v3.templates`) are kept in the records and installed for every user with `dotnet new install`, compared by version. `RecipeTemplatePatcher` rewrites a pack at build time: it removes the `PackageReference` of packages whose license is unclear (`AvaloniaUI.DiagnosticsSupport`) and the calls that use them, and fails the build when something it was asked to remove is no longer in the pack.

## Licenses

`RecipeNuGetLicenses` reads each package's `.nuspec`: an SPDX expression of permissive licenses is OK, everything else is REVIEW unless the id is in the recipe's `assets/reviewed.tsv`, which lists packages a person has read. The report is stored in the bundle as `nuget-licenses.tsv`.
