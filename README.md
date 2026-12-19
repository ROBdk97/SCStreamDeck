![Star Citizen Stream Deck Plugin](./docs/assets/images/scsd-banner.png)

Control Star Citizen with adaptive keybindings, telemetry-backed actions, and live displays on Stream Deck and Stream Deck+.

User Guide: https://robdk97.github.io/SCStreamDeck/  
Download latest Release: [Here](https://github.com/ROBdk97/SCStreamDeck/releases/latest)  
Report bugs / feature requests: https://github.com/ROBdk97/SCStreamDeck/issues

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

- **Adaptive Key**: Uses telemetry for supported single-press actions and keybindings otherwise. The global preference is enabled by default; held and timed bindings retain their activation modes.
- **Adaptive Dial** *(Stream Deck+)*: A dial that maps separate Star Citizen functions to rotate left, rotate right, and dial push. Rotation fires the assigned function once per tick; push respects the action's activation mode.
- **Toggle Key**: Executes a keybinding and displays a local toggle state or, optionally, the state reported by telemetry.
- **Telemetry Action**: Triggers a supported game action, including emotes, without a keybinding.
- **Telemetry Toggle**: Controls selected game actions and displays their actual reported state with a status-colored instrument panel.
- **Control Panel Key**: Manage the global telemetry preference, connection status, per-channel passphrase overrides, and other plugin settings.

### Live displays

- **Telemetry Stat**: Game-reported values, automatic units, and derived readings, with progress bars for known ratios and gauges.
- **Telemetry Dial** *(Stream Deck+)*: Up to 16 ordered readings with context-aware labels, wrapped text, and detail views. Mapped game actions are optional and disabled by default.
- **Field formatting**: Precision, scaling, units, compact text, and warning thresholds. Overrides stay scoped to the selected field.
- **Appearance**: Optional instrument backgrounds and severity colors. Custom images and Stream Deck title settings take precedence.
- **Diagnostics**: Connection and authentication status, frozen-stream detection, action availability, rejection details, and manual retry.

### Setup and customization

- Automatic installation detection for `LIVE`, `HOTFIX`, `PTU`, `EPTU`, and `TECH-PREVIEW`, with manual overrides and running-game channel detection.
- Passphrases read from the game's profile or entered directly in the Control Panel as encrypted per-channel overrides.
- English, German, French, and Spanish plugin UI, plus community `global.ini` support such as [StarCitizen-Deutsch-INI](https://github.com/rjcncpt/StarCitizen-Deutsch-INI).
- Shared Property Inspector themes, including Crimson Corsair, and a template for custom themes.
- Keyboard, mouse-button, and mouse-wheel bindings, with optional `.wav` or `.mp3` click sounds.

Configure **Prefer telemetry** once in the Control Panel; each Adaptive Key shows its execution route.
Telemetry is optional for keybinding controls. An attempted telemetry request is never replayed as a keybinding.

## How SCStreamDeck differs from StarDeck

**Star Citizen has far more keybindable functions than telemetry actions.** SCStreamDeck builds on that wider set of functions, using your game bindings and adding telemetry where supported. [StarDeck](https://github.com/cig-oss/sc-stardeck-plugin) provides specialized telemetry controls and cockpit displays. Both plugins let you build your own layouts.

| Area | SCStreamDeck | StarDeck |
| --- | --- | --- |
| **Game controls** | Select game functions and use their detected keyboard or mouse bindings, including functions telemetry does not expose. Adaptive Keys prefer telemetry for supported single presses; keybindings handle the rest, including held and timed input. | Telemetry actions, state switches, and dedicated mode controls. Gauge, Annunciator, and Game keys can also send configured keyboard shortcuts. |
| **Live displays** | Choose readings for keys, with configurable units, scaling, warning thresholds, and progress bars for known ranges. | Gauges with number, bar, ring, graph, and tape views; warning lamps; and dedicated flight, ship, pilot, navigation, and mission displays. |
| **Stream Deck+ dials** | Assign separate game bindings to left, right, and push with Adaptive Dial, or browse up to 16 readings with Telemetry Dial and optionally enable game actions. | Specialized dials for flight instruments, ship systems, navigation, missions, and more, with tabbed views and associated game controls. |
| **Layouts** | Build your own combination of keys and dials, choosing functions, readings, and images for each control. | Build your own layouts from keys and dials, or start with ready-made profiles for multiple deck models. Optional automatic page switching follows flight, on-foot, mining, salvage, and scanning. |

Both use the game's local telemetry service for live readings and direct game actions, and both can read its passphrase from the game profile or accept manual entry. **SCStreamDeck's keybinding controls work without telemetry.**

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
