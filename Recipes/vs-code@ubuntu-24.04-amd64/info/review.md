# License review of vs-code

## What the bundle does

VS Code for every user, set up to work offline: it finds the .NET SDK and git, telemetry and update checks are off, workspace trust is off so the C# language server starts without a prompt, Cline talks to the local Ollama and has rules for working offline, and git defaults to branch `main` with VS Code as its editor. Needs `git`, `dotnet` and `ollama`.

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **Visual Studio Code**: `info/VSCode-License.rtf`
- **C# extension**: `assets/licenses/CSharp-Extension-License.txt`
- **.NET Install Tool**: license text
- **Git Graph**: `assets/licenses/GitGraph-License.txt`
- **Cline**: `info/Cline-LICENSE.txt`
