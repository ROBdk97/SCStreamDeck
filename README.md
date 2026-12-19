![Star Citizen Stream Deck Plugin](./docs/assets/images/scsd-banner.png)

Control Star Citizen with adaptive keybindings, telemetry-backed actions, and live displays on Stream Deck and Stream Deck+.

User Guide: https://robdk97.github.io/SCStreamDeck/  
Download latest Release: [Here](https://github.com/ROBdk97/SCStreamDeck/releases/latest)  
Report bugs / feature requests: https://github.com/ROBdk97/SCStreamDeck/issues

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
| Advanced | [`com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin`](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin) | Install [.NET 11 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/11.0) |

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
### Support / Funding
[![PayPal](https://img.shields.io/badge/PayPal-Support-blue?style=flat&logo=paypal&logoColor=white)](https://www.paypal.me/robdk97)



## Current Features

### Controls

- **Adaptive Key**: Uses telemetry for supported single-press actions and keybindings otherwise. The global preference is enabled by default; held and timed bindings retain their activation modes.
- **Adaptive Dial** *(Stream Deck+)*: A dial that maps separate Star Citizen functions to rotate left, rotate right, and dial push. Rotation fires the assigned function once per tick; push respects the action's activation mode.
- **Toggle Key**: Executes a keybinding and displays a local toggle state or, optionally, the state reported by telemetry.
- **Telemetry Action**: Triggers a supported game action, including emotes, without a keybinding.
- **Telemetry Toggle**: Controls selected game actions and displays their actual reported state with a status-colored instrument panel.
- **Control Panel Key**: Manage the global telemetry preference, connection status, per-channel passphrase overrides, and other plugin settings.

### Live displays

- **Telemetry Stat**: Game-reported values, schema-aware units, and derived readings, with progress bars for known ratios and gauges.
- **Telemetry Dial** *(Stream Deck+)*: Up to 16 ordered readings with context-aware labels, wrapped text, and detail views. Mapped game actions are optional and disabled by default.
- **Field formatting**: Precision, scaling, units, compact text, and warning thresholds. Overrides stay scoped to the selected field.
- **Appearance**: Optional instrument backgrounds and severity colors. Custom images and native Stream Deck title settings take precedence.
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

[StarDeck](https://github.com/cig-oss/sc-stardeck-plugin) and SCStreamDeck are separate plugins with different strengths:

| | SCStreamDeck | StarDeck |
| --- | --- | --- |
| **Controls** | `Adaptive Key` automatically chooses telemetry or keybindings. `Adaptive Dial` uses keybindings; dedicated telemetry actions and toggles are also available. | Built-in telemetry actions such as `Trigger Action` and `State Toggle`, alongside instrument and status actions. |
| **Displays** | Telemetry stats and toggles on keys, plus a configurable `Telemetry Dial` with up to 16 selectable pages and per-field display options. | Ready-made gauges, annunciators, flight instruments, ship and pilot status, navigation, missions, and context-aware deck profiles. |
| **Setup** | Windows and Stream Deck app 6.4+. Runtime-included and runtime-required packages. Telemetry credentials come from the game profile or an encrypted per-channel override. | Windows and Stream Deck app 7.1+. Native Rust plugin with no separate .NET runtime; its README documents telemetry setup through `user.cfg` and passphrase entry in Global Plugin Settings. |

Both use the game's local telemetry service. Choose the plugin whose controls and displays best fit your setup.

## Installation

See the full installation guide: https://robdk97.github.io/SCStreamDeck/install/

For telemetry setup and controls, see the [usage guide](https://robdk97.github.io/SCStreamDeck/usage/#telemetry).

## Known Limitations

Telemetry requires the game service to be enabled; follow the
[telemetry setup guide](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).
The plugin reads the passphrase from the active channel's game profile. To override it,
enter a passphrase in the Control Panel and choose **Save Passphrase**. Overrides are
encrypted for the current Windows user and saved per channel; **Clear override** restores
profile-based credentials. The Control Panel shows connection, authentication, and action
status. Credential setup does not require environment variables or editing `user.cfg`.
Depending on the game version, telemetry or telemetry actions may be unavailable.
Unavailable values appear as `--`; the game does not document all units.

Source builds use the `ROBdk97.ScLocalTelemetry` **1.0.0** package. Integration tests
use an in-repository loopback telemetry fixture.

**Mouse buttons (mouse1 - mouse5) don't work while moving the mouse in Star Citizen**  

Star Citizen can ignore synthetic mouse button events sent by Windows user-mode injection (the plugin uses `SendInput`) while the game is actively reading mouse movement for aiming/flying (relative mouse input).   
This can make Stream Deck-triggered mouse clicks (mouse1–mouse5, including MMB/mouse3) unreliable unless the mouse is perfectly still.

Workarounds:

- Prefer binding Stream Deck actions to **keyboard keys** in Star Citizen.

Why not “fix” it in the plugin?

- The "reliable" approach is HID-level injection (virtual mouse / driver). This plugin intentionally avoids driver-based input injection due to potential anti-cheat / ToS risk.

## Credits

Star Citizen Stream Deck Plugin uses the following open-source projects and libraries:

- [streamdeck-tools by BarRaider](https://github.com/BarRaider/streamdeck-tools) - for the excellent C# library.
- [sdpi-components by GeekyEggo](https://github.com/GeekyEggo/sdpi-components) - for the excellent Stream Deck Property Inspector components.
- [InputSimulatorPlus by TChatzigiannakis](https://github.com/TChatzigiannakis/InputSimulatorPlus) - (although i think this might be a modified fork of BarRaider, will verify later)
- [NAudio by Mark Heath](https://github.com/naudio/NAudio) - for audio playback support.
- [Star Citizen Local Telemetry](https://github.com/ROBdk97/star-citizen-local-telemetry) ([ROBdk97.ScLocalTelemetry on NuGet](https://www.nuget.org/packages/ROBdk97.ScLocalTelemetry)) - for the local telemetry and action APIs.

## Acknowledgements

The following repositories provided inspiration, technical references, or the starting point for this fork:

- [Star Citizen SDK](https://github.com/cig-oss/starcitizen-sdk) and [CIG StarDeck plugin](https://github.com/cig-oss/sc-stardeck-plugin) - protocol and behavior references for telemetry integration.
- [unp4k by dolkensp](https://github.com/dolkensp/unp4k) - for letting me browse through the P4K file and understand its structure.
- [SCJMapper-V2 by SCToolsfactory](https://github.com/SCToolsfactory/SCJMapper-V2) - for the great work on Star Citizen keybindings extraction.
- [streamdeck-starcitizen by mhwlng](https://github.com/mhwlng/streamdeck-starcitizen) - for the initial idea of a Stream Deck plugin for Star Citizen. :)
- [SCStreamDeck by Jarex985](https://github.com/Jarex985/SCStreamDeck) - Original project; forked and further developed by ROBdk97.
