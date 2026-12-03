# License review of sqlite

## What the bundle does

Install the EF tool with `dotnet tool install --global dotnet-ef`; it comes from the offline feed.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **SQLitePCLRaw**: LICENSE.txt in the packages (MIT for the wrappers; SQLite is public domain)
- **System.Data.SQLite**: SQLite copyright page and the nuspec copyright field
- **sqlite-net-pcl**: license text
- **DB Browser for SQLite**: Debian copyright file (GPL-3.0-or-later and MPL-2.0)
