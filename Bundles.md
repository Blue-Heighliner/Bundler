# Bundles

Every bundle is a recipe in `Recipes/` (see `Docs/Components/Recipes.md`): its `recipe.json` has what it installs and the services table with licenses and usage of each component, and its `info/review.md` says where each license was read and where it was not. A bundle is built on an online computer into one file, `<id>.bundle` (numbered parts when built with a size limit), in the `Bundles` folder next to the app, and that file is copied to the offline computer. A build downloads the latest stable release of each component, so a file holds the versions that were latest when it was built. Bundles have no version numbers of their own. Whether a file is newer than what is installed is for the person to judge; moving to it means reinstalling the bundle, which uninstalls it and installs the new file.

Scope: internal use inside one organization, on machines it owns, nothing redistributed (see `AGENTS.md`). In the services tables **License** lists the licenses by short name (in the app, clicking one opens its full text, from the recipe's `assets/licenses/`) and **Usage** says "Free use" when the licenses put no restriction on that scope, otherwise it lists the restrictions. This is not legal advice.

How installs treat what is already on the computer: a missing component is installed, an older one is replaced, the same version is skipped, and a newer one is kept (it is never replaced by an older one).

| Bundle | Needs | What it is for |
|---|---|---|
| `git` | none | Version control for your projects with the current git release. |
| `a2000` | none | Makes the NVIDIA RTX A2000 graphics card work for the display and for running AI models. |
| `dotnet` | none | Write and build C# without internet: the .NET 10 and .NET 11 SDKs and an offline package feed. |
| `ollama` | none | Run AI models on this computer with Ollama, as a background service that only this computer can reach, with a control panel app to manage it. |
| `vs-code` | `git`, `dotnet`, `ollama` | Edit code in VS Code with C# support, git history and a local AI coding assistant, all working without internet. |
| `python` | none | Write and run Python programs with the newest Python, pip and virtual environments, with no network. |
| `node` | none | Run JavaScript programs and manage packages with Node.js and npm. |
| `gemma` | `ollama` | A local AI model for writing code and working on projects, running entirely on this computer. |
| `chroma-db` | `ollama` | Store and search text by meaning on this computer: the ChromaDB vector database as a background service, with the Nomic embedding model for Ollama. |
| `open-code` | `git` | Let an AI agent work on code from the command line with models that run on this computer: OpenCode. |
| `xunit` | `dotnet` | Unit testing for C# projects: xunit v3 with mocking and code coverage. |
| `avalonia` | `dotnet` | Build cross-platform desktop apps in C# with Avalonia, with project templates. |
| `protobuf` | `dotnet` | Fast, compact data serialization for C# with Protocol Buffers. |
| `sqlite` | `dotnet` | Use SQLite databases from C# and look inside them with a graphical tool. |
| `godot` | `dotnet` | Make games with the Godot engine and C#. |
| `podman` | none | Run containers without a background service or root access. |
| `gimp` | none | Retouch photos and make graphics with GIMP. |
| `krita` | none | Draw, paint and make textures with Krita. |
| `libre-office` | none | Write documents, spreadsheets, presentations, drawings, formulas and databases with LibreOffice. |
| `blender` | none | Model, sculpt, texture and animate 3D objects with Blender, and export them for games and apps. |
| `xwayland` | none | Run X11 programs on a Wayland desktop with Xwayland. |
| `virtual-testing` | none | Test programs automatically on virtual X11 and Wayland screens: Xvfb, Openbox and Cage, with tools to type, click and take screenshots. |
| `auto-remote` | `git`, `dotnet`, `ollama`, `gemma`, `open-code` | Use AI coding assistants on this computer from your phone, browser or another computer, also without a network on the local Gemma model: the Auto Remote server as a background service and its desktop app. |

A bundle needs another only when its content or its setup uses it: the NuGet bundles and `godot` add to the feed of `dotnet`; `vs-code` configures the .NET SDK, git and Ollama; `gemma` and `chroma-db` put a model into Ollama; `open-code` runs `git`; `auto-remote` uses `git`, `dotnet`, `ollama`, `gemma` and `open-code`. `install <bundle>` installs the bundles it needs first if they are not installed yet (their files must be in the Bundles folder), and a bundle cannot be uninstalled while another installed bundle needs it.

## Left out on purpose

| Name | Why |
|---|---|
| C# Dev Kit (ms-dotnettools.csdevkit) | Free only for individuals, academic and open-source work, and commercial teams up to 5 developers. |
| AvaloniaUI.DiagnosticsSupport, Avalonia.Controls.TreeDataGrid, Avalonia Developer Tools | AvaloniaUI paid products or packages with no stated license. |
| Avalonia.ReactiveUI, Avalonia.Diagnostics | Only exist for Avalonia 11, not compatible with the 12.x packages. |
| FluentAssertions 8 and later | Commercial license. Not requested, not included. |
| Docker Engine | Replaced by Podman. |

## If the scope changes

If any bundle ever leaves the organization, redo the license review first. At minimum: Visual Studio Code and the C# extension may not be shared, Git Graph's derivative-work ban applies, the GPL source offer applies to git, crun, GIMP, Krita and others, the CC-BY-SA artwork in GIMP and Krita needs attribution and share-alike when it is passed on, Ubuntu's trademark rules apply to Ubuntu packages, the NVIDIA driver may only be redistributed under its own section 1.1d (unmodified binaries and the license text with each copy), and NVIDIA's redistribution terms apply to the CUDA libraries inside Ollama.
