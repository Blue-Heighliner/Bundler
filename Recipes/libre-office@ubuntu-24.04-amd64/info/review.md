# License review of libre-office

## What the bundle does

LibreOffice (24.2) from the Ubuntu 24.04 archive: Writer (documents), Calc (spreadsheets), Impress (presentations), Draw (drawings), Math (formulas) and Base (databases), with Base's embedded Firebird database engine, Python macros and the English grammar checker. The installer USB drive already has every tool but Base, so the bundle adds Base and brings the others to the archive's newest version. Java is not included (the HSQLDB engine and the few functions that need a Java runtime do not work); the embedded Firebird engine is what Base uses without it.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **LibreOffice**: Debian copyright file of `libreoffice-core`, shared by the other packages (MPL-2.0 with Apache-2.0, MIT, LGPL, GPL, CC0, CC-BY-SA-3.0 and BSD parts), searched for non-commercial, research-only or similar terms and has none
- **Firebird embedded**: Debian copyright file of `firebird3.0-common-doc` (IDPL-1.0 and IPL-1.0, whose texts are in it and in the recipe's `assets/licenses/`; MPL-1.1, LGPL and public domain parts) and of `libtommath1` (public domain)
- **Python macros and grammar checker**: Debian copyright files (MPL 1.1, GPL-3+ and LGPL-3+ for Lightproof)
