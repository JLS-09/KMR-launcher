<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/logo/logo-dark.svg">
    <img src="docs/logo/logo-light.svg" alt="KMR Launcher" width="420">
  </picture>
</p>

<p align="center">
  <strong>A KSP 1 launcher and mod manager for Linux</strong>
</p>

<p align="center">
  <a href="https://github.com/JLS-09/KMR-launcher/releases/latest"><img src="https://img.shields.io/github/v/release/JLS-09/KMR-launcher?label=release" alt="Latest release"></a>
  <img src="https://img.shields.io/badge/platform-Linux-informational" alt="Platform: Linux">
  <a href="LICENSE"><img src="https://img.shields.io/github/license/JLS-09/KMR-launcher" alt="License: MIT"></a>
</p>

<p align="center">
  <a href="https://github.com/JLS-09/KMR-launcher/releases/latest"><strong>Download</strong></a> |
  <a href="#features">Features</a> |
  <a href="#roadmap">Roadmap</a> |
  <a href="#installing">Installing</a> |
  <a href="#reporting-problems">Reporting problems</a>
</p>

Keep separate KSP installs side by side, each with its own mods, Wine prefix and launch options, and install mods from the same metadata [CKAN](https://github.com/KSP-CKAN/CKAN) uses, with dependencies resolved according to the [CKAN spec](https://github.com/KSP-CKAN/CKAN/blob/master/Spec.md).

![Discover: finding mods for an instance](docs/screenshots/discover.png)

> [!WARNING]
> **Version 0.2: early release.** KMR Launcher is made by one person (JLS-09) on Linux.
> - **Linux only.** KSP runs through Wine or Proton. Windows and macOS aren't supported yet.
> - **Not there yet:** backups. See the [roadmap](#roadmap).
> - **Not affiliated with CKAN.** If a mod installed by KMR misbehaves, please [report it here](#reporting-problems), not to the mod's author or to CKAN.

### Try it with your current CKAN install

Already using CKAN? Choose **New instance → From a KSP folder → Copy into KMR** and point it at your KSP folder. KMR makes its own copy and reads CKAN's registry, so your mods come along as picked mods and dependencies, ready to update or remove. **Your original folder isn't changed**, and CKAN keeps working with it.

## Features

- **Home:** continue with your last-played instance, with a pre-flight check of its mods; see updates, mods not listed for your KSP version, replaced mods and unused downloads across all instances; see what's new on CKAN since your last sync, with updates for your mods one click away; and find the most downloaded mods for your primary instance.
- **Startup window:** fetches CKAN-meta and checks your instances for updates before the main window opens, or skips the fetch and uses the cached mod list.
- **Offline:** when GitHub can't be reached, retry or continue with the last synced mod list. A banner shows which list you're using, and mods that are already downloaded can still be installed.
- **Instances:** create one from a KSP zip, or from a KSP folder you already have (copied into KMR or used in place, with CKAN-installed mods imported). Each instance has its own mods, runner (Wine or Proton), prefix, launch arguments and compatible KSP versions.
- **Discover:** search and filter every mod in [CKAN-meta](https://github.com/KSP-CKAN/CKAN-meta), with each mod and version marked against your instance: fits, installed, update available, or not for this KSP version. Sort by downloads, name, last updated or author.
- **Dependencies like CKAN:** version ranges, KSP compatibility, conflicts, `provides`, recommendations and suggestions, and choices between alternatives. Problems are shown before anything is installed.
- **Safe installs:** parallel downloads with mirrors, hash checks and a shared cache, CKAN install directives, and a full rollback if something fails or you cancel.
- **Installed mods:** see why each mod is there, update one or all, replace mods that were renamed (`replaced_by`), and remove mods together with dependencies nothing needs anymore.
- **Launching:** start and stop KSP through Wine or through Proton (via `umu-run`, with GE-Proton, UMU-Proton or any Proton build you already have: KMR finds the ones in Steam (all libraries), Heroic, umu and `compatibilitytools.d`, and you can add your own folders in Settings), with playtime per instance. While umu-run downloads Proton or the Steam Runtime, the sidebar shows what it's doing until KSP starts.
- **Logs:** every launch keeps its own logs: the Wine or umu-run output, and copies of KSP.log and Player.log taken when KSP exits. The Logs tab on the Instances page shows them live while KSP runs, marks crashes and launches that didn't start, groups errors by mod, and filters by text and level. Settings decides how many launches are kept (the last 20 by default).

## Roadmap

The plan for the next versions. The order can still change.

| Version | Focus | What's coming |
|---|---|---|
| **0.3** | Launching and logs | • ✅ **Proton:** launch through Proton (via `umu-run`) instead of Wine, per instance<br>• ✅ **Logs:** KSP's and Wine's output saved per instance, with a log viewer<br>• ✅ **Sorting:** the mod list by name, downloads, last updated or author |
| **0.4** | Sharing and backups | • **Export and import** instances as a `.ckan` modpack, compatible with CKAN<br>• **Backup and restore** an instance's mods and saves<br>• **KSP zips from an instance:** a modded instance as a starting point for new ones |
| **0.5** | More mod sources | • **Extra metadata repositories** next to CKAN-meta<br>• **Compact layout** and quick search across mods, instances and actions |
| Later | Other platforms | • **Windows and macOS** support |

## Installing

**Requirements**
- Linux (x64)
- Wine on your `PATH`, or [umu-launcher](https://github.com/Open-Wine-Components/umu-launcher) (`umu-run`) to run with Proton
- A KSP 1 zip, or a KSP folder you already have (for example Steam's)

Download `KMR-launcher-<version>-linux-x64.tar.gz` from the [latest release](https://github.com/JLS-09/KMR-launcher/releases/latest), then:

```bash
tar -xzf KMR-launcher-*-linux-x64.tar.gz
cd KMR-launcher
./KMRLauncherMvvm
```

The build is self-contained: you don't need to install .NET.

On first start, the launcher clones CKAN-meta before the main window opens. This can take some time depending on your internet speed; the startup window shows the progress. On later starts it only fetches what changed since the last sync. You can skip that with **Skip, use cached list**, or turn it off with **Fetch on startup** in Settings.

To uninstall, delete the `KMR-launcher` folder, `~/.local/share/kmrLauncher` (mod list and download cache) and `~/.config/kmrLauncher` (settings and the Wine prefixes). Your instances are in `~/.local/share/KMR/instances/` (or the folder you picked) and stay until you delete them.

If a heavily modded instance (such as RP-1) crashes while loading under Wine, switch it to Proton in its Settings tab on the Instances page. Proton brings DXVK, so KSP renders through Vulkan instead of Wine's Direct3D 11 layer. Switching the runner deletes the instance's prefix and makes a new one on the next launch. Your saves and mods stay, only KSP's own settings such as the resolution start over.

## Reporting problems

Please [open an issue](https://github.com/JLS-09/KMR-launcher/issues/new) and include:
- what you did and what happened
- the KSP version of the instance and the mods involved (the instance's Mods tab)
- the launcher's output: start it from a terminal (`./KMRLauncherMvvm`) and copy what it prints around the problem

KMR Launcher is not CKAN. If a mod doesn't install or behave correctly when installed by KMR, report it here first, not to the mod's author or the CKAN team.

## Building from source

Besides the requirements above, you need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/JLS-09/KMR-launcher.git
cd KMR-launcher
dotnet run
```

If the app still shows an old screen after pulling changes, run `dotnet clean` and build again: Avalonia can keep old compiled XAML around.

**Running the tests**

The xUnit tests in `KMRLauncherMvvm.Tests` cover the dependency resolver, the install flow and pipeline, instance management, the startup and Home data (update checks, the CKAN-meta changes since the last sync, popular mods), offline mode, the Proton settings and the launch logs:

```bash
dotnet test
```

## Where data is stored

<details>
<summary>Files and folders KMR Launcher uses on Linux</summary>

| Path | Contents |
|---|---|
| `~/.config/kmrLauncher/settings.json` | App settings, KSP zips, the list of instance folders, which one is primary, and the folder new instances go in |
| `<instance>/.kmr/instance.json` | The instance's name, KSP version, compatible KSP versions, launch arguments, runner and Proton version, prefix path, playtime and last played |
| `<instance>/.kmr/mods.json` | The instance's installed mods and the files each one owns |
| `<instance>/.kmr/logs/<date-time>/` | One folder per launch: `session.json` (start, end, status), `launch.log` (Wine or umu-run output) and copies of `KSP.log` and `Player.log` |
| `~/.local/share/kmrLauncher/mods.json` | Cached, parsed mod list |
| `~/.local/share/kmrLauncher/cache/ckan-meta/` | Local clone of CKAN-meta |
| `~/.local/share/kmrLauncher/cache/downloads/` | Verified mod downloads, shared by all instances |
| `~/.local/share/KMR/instances/` | New instances, unless you pick another folder in the New instance dialog |
| `~/.config/kmrLauncher/prefixes/<instance folder>/` | Wine or Proton prefix for each instance (the path is saved per instance and can be changed in its Settings tab) |
| `~/.local/share/kmrLauncher/sync.json` | Time and commit of the last CKAN-meta fetch, and the last fetch error |
| `~/.local/share/kmrLauncher/home.json` | What the Home page shows: update checks per instance, unused downloads, what changed in CKAN-meta at the last sync, and popular mods for the primary instance |

An instance folder carries its own mod information, so it can be moved, copied or backed up with its mods. If a folder is moved or deleted, the instance shows as missing on the Instances page, where you can locate the folder or remove the instance from the list. Don't edit `.kmr/` by hand.

During an install, files of mods that are being removed or replaced are kept in `.kmr/staging/` inside the instance folder until the install has finished.

</details>

## Built with

- [Avalonia UI](https://avaloniaui.net/) 12 for the user interface
- [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/) for the MVVM structure
- [LibGit2Sharp](https://github.com/libgit2/libgit2sharp) to clone and update CKAN-meta
- [Humanizer](https://github.com/Humanizr/Humanizer) to format times and sizes
- `Microsoft.Extensions.DependencyInjection` for dependency injection
- [xUnit.net](https://xunit.net/) for the unit tests

## Acknowledgements

Mod metadata comes from the [CKAN](https://github.com/KSP-CKAN) project and its contributors. Some behaviour, such as install directives, importing a CKAN install and detecting mods installed by hand, follows CKAN's own implementation ([MIT License](https://github.com/KSP-CKAN/CKAN/blob/master/LICENSE.md)). KMR Launcher is not affiliated with CKAN or with Squad / Private Division.

## About this project

KMR Launcher is a personal project. I started it for fun and to learn: about C#, Avalonia, and how a mod manager like CKAN works under the hood.

I use AI to help write code and documentation. I review every part of the code myself, and I test every change on my own modded KSP installs before it goes in. The project also has unit tests for the parts that matter most, like the dependency resolver and the install pipeline.

## License

KMR Launcher is released under the [MIT License](LICENSE).