# Download & Installation

Before installing, read the [privacy notice](privacy.md): the plugin uses local game telemetry, game configuration and Stream Deck profiles to provide its controls. Logs, profiles and exports can contain sensitive information.

For support or general privacy questions, use [GitHub Issues](https://github.com/ROBdk97/SCStreamDeck/issues) without sensitive details. Report security vulnerabilities or sensitive privacy incidents privately via [GitHub Security](https://github.com/ROBdk97/SCStreamDeck/security/advisories); choose **Report a vulnerability**. Do not post passphrases, credentials, captures or unredacted logs publicly.

## Choose an installation method

Both packages provide the same plugin features. Choose one:

| Method | Best for | Trade-off |
| --- | --- | --- |
| **Simple** | Most users: the required .NET runtime is included. | Larger plugin download. |
| **Advanced** | Users who already have the required runtime or prefer a smaller plugin package. | Install and maintain **.NET 11 Desktop Runtime x64** separately. |

Advanced uses a shared Windows runtime, so the runtime can be updated independently of the plugin and reused by other compatible apps. It does not provide extra plugin features. Simple avoids the separate runtime installation and is the easiest choice if you are unsure.

## Download the Plugin

- [Download Simple](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-included.streamDeckPlugin)
- [Download Advanced](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin)

Alternatively, open the [latest GitHub release](https://github.com/ROBdk97/SCStreamDeck/releases/latest) and expand **Assets**. Choose the `runtime-included` package for Simple or `runtime-required` for Advanced.

## Requirements

| Install method | Requirements |
| --- | --- |
| Simple | Windows 10+, [Stream Deck App 6.4+](https://www.elgato.com/s/stream-deck-app) |
| Advanced | Windows 10+, [Stream Deck App 6.4+](https://www.elgato.com/s/stream-deck-app), [.NET 11.0 Desktop Runtime x64](https://aka.ms/dotnet/11.0/windowsdesktop-runtime-win-x64.exe) |

## Install the runtime for Advanced

Skip this section for Simple.

1. If you already installed a runtime, check Windows **Settings → Apps → Installed apps** for **Microsoft Windows Desktop Runtime - 11.0.x (x64)**.
2. If it is not installed, download the latest [.NET 11 Desktop Runtime for Windows x64](https://aka.ms/dotnet/11.0/windowsdesktop-runtime-win-x64.exe) and run the installer.

The link downloads the correct Desktop Runtime and architecture directly. Other runtime types, architectures, or .NET major versions do not replace it. Keep the .NET 11 Desktop Runtime x64 installed and updated while using the Advanced package.

## Installation

1. Install the [Stream Deck app](https://www.elgato.com/s/stream-deck-app) and confirm that you meet the requirements above.
2. If this plugin is already installed, see [Update & Uninstall](update.md) for update instructions.
3. Download your chosen package above and double-click the `.streamDeckPlugin` file to install it.
4. Open Stream Deck and select or create a profile.
5. In the actions panel on the right, look for `Star Citizen Stream Deck`.
6. Drag the desired action from the right panel onto a key slot on the left.

If existing keys show green text and a question mark, see [Troubleshooting](troubleshooting.md#keys-show-green-text-with-a-question-mark).

!!! tip "The plugin needs a moment to initialize."
    - Wait until the loading spinner on the keys disappears.  
    - If it can’t detect your Star Citizen installation, it will show an error message.  
    - In this case, open the `Control Panel` key and set a custom installation path for your desired channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`, or `TECH-PREVIEW`).

Next, [configure your controls](usage.md), adjust [Control Panel settings](usage.md#control-panel-key), or [set up telemetry](usage.md#telemetry).
