![Star Citizen Stream Deck Plugin](assets/images/scsd-banner.png)

Welcome to the Star Citizen Stream Deck Plugin!
This plugin lets you control various aspects of Star Citizen from your Elgato Stream Deck.

## Quick Links

- [Download Simple](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-included.streamDeckPlugin)
- [Download Advanced](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin)
- [Install Guide](install.md)
- [Troubleshooting](troubleshooting.md)
- [FAQ](faq.md)

## Example Stream Deck+ layout

![Example Stream Deck+ layout with adaptive controls and live telemetry displays](assets/images/streamdeck-plus-example.png){ style="width:800px; max-width:100%; height:auto;" }

Combine adaptive keys, toggles, and dials with live telemetry displays. See the [control-by-control layout and setup guide](usage.md#example-stream-deck-layout).

Optional icon artwork: [SC-K3 by KVT Korp](https://ko-fi.com/s/31ad64a606).

## Quick Start

1. Choose an install method on the [installation page](install.md): **Simple** (runtime included) or **Advanced** (smaller package, runtime required).
2. Click either the `Download Simple` or `Download Advanced` button above.
3. Save the matching `.streamDeckPlugin` file.
4. Double-click the downloaded `.streamDeckPlugin` file.
5. Open Stream Deck and drag the desired key from the right panel onto a key slot on the left.

!!! tip "The plugin needs a moment to initialize."
    - Wait until the loading spinner on the keys disappears.  
    - If it can’t detect your Star Citizen installation, it will show an error message.  
    - In this case, open the `Control Panel` key and set a custom installation path for your desired channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`, or `TECH-PREVIEW`).


## Features

- **Adaptive Key**: Use keybindings or supported direct telemetry actions, live readings, conditional rules, and optional action sequences.
- **Adaptive Dial** *(Stream Deck+)*: Assign functions or a mouse axis to rotation, configure push and touch areas, show a reading, or browse up to 16 telemetry pages with optional mapped actions.
- **Toggle Key**: Toggle using a keybinding or direct telemetry action, with local or game-reported state.
- **Instrument displays**: Choose themed key styles and dial cockpit designs, including bars, a gauge, and a heading compass.
- **Control Panel Key**: Manage the telemetry preference, passphrase overrides, connection status, and installation settings.
- **Auto-Detection of Star Citizen Installation Path**: Automatically detects the installation path of Star Citizen.
- **Multiple Channels Support**: Supports LIVE, HOTFIX, PTU, EPTU, and TECH-PREVIEW.
- **Plugin UI Localization**: The plugin and Property Inspector support English, German, French, and Spanish. By default the UI follows the detected language, and you can override it in the Control Panel.
- **Mouse Wheel Support**: Supports mouse wheel actions for bindings that use mouse wheel input (Mouse Wheel Up/Down).
- **Custom Language Support**: Supports custom language files for localization when using custom global.ini from the community, e.g. [StarCitizen-Deutsch-INI by rjcncpt](https://github.com/rjcncpt/StarCitizen-Deutsch-INI).
- **Theme Support**: Themes for customizing the appearance of the plugin. Includes a template for creating your own themes!
- **Click Sound**: Provides audio feedback on key presses with configurable sound files (.wav and .mp3).

Existing standalone telemetry actions remain supported in profiles; new configurations use the adaptive controls. See [Update profile actions](update.md#update-profile-actions).

## Documentation

- [Download & Installation](install.md)
- [Update & Uninstall](update.md)
- [Usage](usage.md)
- [Themes](themes.md)
- [Theme Gallery](themegallery.md)
- [Troubleshooting](troubleshooting.md)
- [FAQ](faq.md)
- [Support the Project](support.md)

