![Star Citizen Stream Deck Plugin](./docs/assets/images/scsd-banner.png)

Control Star Citizen with adaptive keybindings, telemetry-backed actions, and live displays on Stream Deck and Stream Deck+.

User Guide: https://robdk97.github.io/SCStreamDeck/  
Download latest Release: [Here](https://github.com/ROBdk97/SCStreamDeck/releases/latest)  
Report bugs / feature requests: https://github.com/ROBdk97/SCStreamDeck/issues

**Privacy and security:** Read the [privacy notice](docs/privacy.md) before installation. For support or general privacy questions, use [GitHub Issues](https://github.com/ROBdk97/SCStreamDeck/issues) without sensitive information. Report security vulnerabilities or sensitive privacy incidents privately through [GitHub Security](https://github.com/ROBdk97/SCStreamDeck/security/advisories); see [SECURITY.md](SECURITY.md). Never post passphrases, credentials, captures, or unredacted logs publicly.

![Example Stream Deck+ layout with adaptive controls and live telemetry displays](./docs/assets/images/streamdeck-plus-example.png)

Explore the [controls and example layout](https://robdk97.github.io/SCStreamDeck/usage/#example-stream-deck-layout). Optional icon artwork: [SC-K3 by KVT Korp](https://ko-fi.com/s/31ad64a606).

<br>

> [!WARNING]
> **This site is not endorsed by or affiliated with the Cloud Imperium or Roberts Space Industries group of companies. 
> All game content and materials are copyright Cloud Imperium Rights LLC and Cloud Imperium Rights Ltd.. Star Citizen®, 
> Squadron 42®, Roberts Space Industries®, and Cloud Imperium® are registered trademarks of Cloud Imperium Rights LLC. All rights reserved.**  

<br>

## Requirements

[![Windows 10+](https://img.shields.io/badge/Windows-10%2B-blue?logo=windows&logoColor=white)](https://www.microsoft.com/windows)
[![Stream Deck v6.4+](https://img.shields.io/badge/Stream%20Deck%20App-6.4%2B-purple?logo=elgato&logoColor=white)](https://www.elgato.com/s/stream-deck-app)

## Installation Options

| Method | Package | Runtime requirement |
| --- | --- | --- |
| Simple | [`com.robdk97.scstreamdeck.runtime-included.streamDeckPlugin`](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-included.streamDeckPlugin) | None |
| Advanced | [`com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin`](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin) | Install [.NET 11 Desktop Runtime x64](https://aka.ms/dotnet/11.0/windowsdesktop-runtime-win-x64.exe) |

Both packages provide the same features. Advanced is smaller and shares the separately maintained runtime; Simple is easier to install. See the [installation guide](docs/install.md) for details.

## Project Info

### Status
[![GitHub release](https://img.shields.io/github/release/ROBdk97/SCStreamDeck?include_prereleases=&sort=semver&color=2ea44f)](https://github.com/ROBdk97/SCStreamDeck/releases/)
[![License](https://img.shields.io/badge/License-MIT-2ea44f)](LICENSE.md)
[![Contributions - welcome](https://img.shields.io/badge/Contributions-welcome-2ea44f)](CONTRIBUTING.md)  

![Code scanning](https://github.com/ROBdk97/SCStreamDeck/workflows/CodeQL/badge.svg)
[![CI](https://github.com/ROBdk97/SCStreamDeck/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/ROBdk97/SCStreamDeck/actions/workflows/ci.yml)

### Programming Languages
[![C#](https://img.shields.io/badge/C%23-239120?logo=c-sharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp)
[![HTML5](https://img.shields.io/badge/HTML5-E34F26?logo=html5&logoColor=white)](https://developer.mozilla.org/docs/Web/HTML)
[![CSS3](https://img.shields.io/badge/CSS3-1572B6?logo=css3&logoColor=white)](https://developer.mozilla.org/docs/Web/CSS)
[![JavaScript](https://img.shields.io/badge/JavaScript-F7DF1E?logo=javascript&logoColor=black)](https://developer.mozilla.org/docs/Web/JavaScript)

## Current Features

### Controls

- **Adaptive Key**: Uses keybindings or supported telemetry actions, with optional readings, conditional rules and action sequences.
- **Adaptive Dial** *(Stream Deck+)*: Maps functions or mouse-axis and wheel-step bindings to rotation, with configurable push and touch areas; optionally displays telemetry or browses telemetry pages.
- **Toggle Key**: Executes a keybinding or a direct telemetry toggle and displays local or game-reported state.
- **Control Panel Key**: Manage global settings, telemetry, profile migration and reference export.

### Live displays

- **Readings**: Game-reported values, automatic units, and derived readings, with progress bars for known ratios and gauges.
- **Dial telemetry mode** *(Stream Deck+)*: Up to 16 ordered readings with context-aware labels, wrapped text, and detail views. Mapped game actions are optional and disabled by default.
- **Field formatting**: Precision, scaling, units, compact text, and warning thresholds. Overrides stay scoped to the selected field.
- **Appearance**: Optional themed key instruments and dial cockpit designs, including a heading compass and configurable raw-value scales. Custom images and Stream Deck title settings take precedence.
- **Diagnostics**: Connection and authentication status, frozen-stream detection, action availability, rejection details, and manual retry.

Older Telemetry Action, Stat, Toggle, and Dial instances remain supported in existing profiles, but are hidden from the action list. See [Update profile actions](docs/update.md#update-profile-actions).

### Setup and customization

- Automatic installation detection for `LIVE`, `HOTFIX`, `PTU`, `EPTU`, and `TECH-PREVIEW`, with manual overrides and running-game channel detection.
- Passphrases read from the game's profile or entered directly in the Control Panel as encrypted per-channel overrides.
- English, German, French, and Spanish plugin UI, plus community `global.ini` support such as [StarCitizen-Deutsch-INI](https://github.com/rjcncpt/StarCitizen-Deutsch-INI).
- Eight themes for Property Inspectors and supported key and dial instruments, including the light Origin Starlight, plus a template for custom themes.
- Keyboard, mouse-button, and mouse-wheel bindings, with optional `.wav` or `.mp3` click sounds.

Configure **Prefer telemetry** once in the Control Panel; each Adaptive Key shows its execution route.
Telemetry is optional for keybinding controls. An attempted telemetry request is never replayed as a keybinding.

## How SCStreamDeck differs from StarDeck

SCStreamDeck lets you select game functions using your detected bindings and adds telemetry where supported. [StarDeck](https://github.com/cig-oss/sc-stardeck-plugin) selects game actions through telemetry and provides specialized cockpit displays. Both plugins let you build your own layouts.

| Area | SCStreamDeck | StarDeck |
| --- | --- | --- |
| **Game controls** | Select game functions and use their detected keyboard or mouse bindings. Adaptive Keys can prefer available telemetry actions for supported single presses; held and timed input uses bindings. A telemetry request that fails is not repeated as a binding. | Select telemetry actions, state switches, and dedicated mode controls. Separately, Gauge, Annunciator, and Game keys can send configured keyboard shortcuts. |
| **Live displays** | Choose readings for keys, with configurable units, scaling, warning thresholds, progress bars, and themed instruments. Conditional rules can change a key's appearance and select a press action or action sequence. | Gauges with number, bar, ring, graph, and tape views; warning lamps; and dedicated flight, ship, pilot, navigation, and mission displays. |
| **Stream Deck+ dials** | Assign functions or mouse-axis and wheel-step bindings to rotation, configure push and touch areas, or browse up to 16 readings in telemetry dial mode with optional game actions. Cockpit display designs include bars, a gauge arc, and a compass. | Specialized dials for flight instruments, ship systems, navigation, missions, and more, with tabbed views selected by rotation or touch. Pushing changes the view style. |
| **Layouts** | Build your own combination of keys and dials, choosing functions, readings, and images for each control. Existing profiles can be updated with [Update profile actions](docs/update.md#update-profile-actions). | Build your own layouts from keys and dials, or start with ready-made profiles for multiple deck models. Optional automatic page switching follows flight, on-foot, mining, salvage, and scanning. |

Both use the game's local telemetry service for live readings and direct game actions, and both can read its passphrase from the game profile or accept manual entry. **SCStreamDeck's keybinding controls work without telemetry.**

You can use both plugins together and combine their actions in the same Stream Deck profile, for example SCStreamDeck keybindings alongside StarDeck instruments. Configure telemetry in each plugin as needed; StarDeck's automatic profile and page switching can change the layout shown.

For Star Citizen 5.0 LIVE, SCStreamDeck lists 746 game-function entries with 717 distinct action names; keyboard or mouse execution requires a usable binding. [StarDeck's published snapshot](https://github.com/cig-oss/sc-stardeck-plugin/blob/main/actions.toml) listed 193 telemetry action names, all present among those 717 names. SCStreamDeck loads functions and bindings for the selected game channel and checks telemetry action availability from the connected game; StarDeck also queries the game for its current telemetry action list. Both counts are snapshots, not fixed limits or counts of currently supported telemetry actions.

## Installation

See the full installation guide: https://robdk97.github.io/SCStreamDeck/install/

For telemetry setup and controls, see the [usage guide](https://robdk97.github.io/SCStreamDeck/usage/#telemetry).

## Known Limitations

Telemetry availability depends on the game version and whether its telemetry service is enabled. Follow the
[telemetry setup guide](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).
Unavailable values appear as `--`; the game does not document all units.

**Mouse-button bindings while moving**

Star Citizen may ignore mouse-button bindings (`mouse1`-`mouse5`, including middle-click) while the mouse is moving. Use keyboard bindings for reliable Stream Deck actions.

## Credits

Star Citizen Stream Deck Plugin uses the following open-source projects and libraries:

- [streamdeck-tools by BarRaider](https://github.com/BarRaider/streamdeck-tools) - for the excellent C# library.
- [sdpi-components by GeekyEggo](https://github.com/GeekyEggo/sdpi-components) - for the excellent Stream Deck Property Inspector components.
- [InputSimulatorPlus by TChatzigiannakis](https://github.com/TChatzigiannakis/InputSimulatorPlus) - for keyboard and mouse input support.
- [NAudio by Mark Heath](https://github.com/naudio/NAudio) - for audio playback support.
- [Star Citizen Local Telemetry](https://github.com/ROBdk97/star-citizen-local-telemetry) ([ROBdk97.ScLocalTelemetry on NuGet](https://www.nuget.org/packages/ROBdk97.ScLocalTelemetry)) - for the local telemetry and action APIs.

## Acknowledgements

The following repositories provided inspiration, technical references, or the starting point for this fork:

- [Star Citizen SDK](https://github.com/cig-oss/starcitizen-sdk) and [CIG StarDeck plugin](https://github.com/cig-oss/sc-stardeck-plugin) - protocol and behavior references for telemetry integration.
- [unp4k by dolkensp](https://github.com/dolkensp/unp4k) - for letting me browse through the P4K file and understand its structure.
- [SCJMapper-V2 by SCToolsfactory](https://github.com/SCToolsfactory/SCJMapper-V2) - for the great work on Star Citizen keybindings extraction.
- [streamdeck-starcitizen by mhwlng](https://github.com/mhwlng/streamdeck-starcitizen) - for the initial idea of a Stream Deck plugin for Star Citizen. :)
- [SCStreamDeck by Jarex985](https://github.com/Jarex985/SCStreamDeck) - Original project; forked and further developed by ROBdk97.
