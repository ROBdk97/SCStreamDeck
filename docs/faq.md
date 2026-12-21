# FAQ

## Where is the download?

Use the `Download Simple` or `Download Advanced` button on [Home](index.md), or go to [Download & Installation](install.md) for direct links and package details.

## Do I need a GitHub account?

No. You can download the plugin without an account.

## How do I update?

Install a package with a higher version number to update directly. See [Update & Uninstall](update.md).

## Which package should I install?

Use **Simple** for the easiest installation. **Advanced** is smaller and uses a shared .NET runtime that can be updated independently, but requires you to install and maintain **.NET 11 Desktop Runtime x64**. Both provide the same plugin features. See [Download & Installation](install.md#choose-an-installation-method).

## Which languages does the plugin support?

The plugin UI currently supports English, German, French, and Spanish.  
By default it follows the detected language, and you can override it from the `Control Panel` action.

## Which Star Citizen channels are supported?

`LIVE`, `HOTFIX`, `PTU`, `EPTU`, and `TECH-PREVIEW`.

## I want to create my own theme. How?

See [Themes](themes.md).

## Does every action need a keybinding?

No. Adaptive Keys prefer telemetry for supported single-press actions by default and use keybindings otherwise. For telemetry-only execution, select a **Direct telemetry action** on an Adaptive Key. See [Telemetry setup](usage.md#telemetry).

## Where do I change the telemetry preference?

In the **Control Panel**, under **Prefer telemetry**. It is enabled by default and applies to all Adaptive Keys.
Each key shows its execution route in the Property Inspector. Dedicated telemetry controls are not affected.

## Why does a telemetry selection appear under both Fields and another group?

Use **Fields** when you want automatic units and per-field display options.
Other groups can expose the same reading or toggle, so some selections overlap.
Your existing selections remain supported.

## Why does a telemetry toggle show an alert instead of changing state?

The toggle needs a known reported state, both mapped actions advertised by the game, and a connected, authenticated stream.
The game must also allow the request in its current input context. Check **Last action** in the Control Panel for a rejection.
An accepted request can still time out if the expected state is not reported; the plugin does not retry it as keyboard input.

## Where do I enter the telemetry passphrase?

The plugin reads the game's profile by default. To override that value, enter the passphrase in the Control Panel and choose **Save Passphrase**.
Overrides are encrypted and saved per game channel. **Clear override** restores profile-based credentials.

## I found a bug. Where do I report it?

Use GitHub Issues if possible:

- [https://github.com/ROBdk97/SCStreamDeck/issues](https://github.com/ROBdk97/SCStreamDeck/issues)

Include:

- Plugin version
- Stream Deck version
- What you expected vs what happened
- Screenshots (if UI-related)
