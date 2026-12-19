# Troubleshooting

## Plugin is stuck on "Loading functions..."

1. If you installed the **advanced** package, make sure .NET 11 Desktop Runtime x64 is installed. [Requirements](install.md#requirements)
2. Close Stream Deck completely then open it again.
3. If the issue persists, go to `%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin\`.
4. Open the plugin log file (`pluginlog.log`) and check for errors.
5. If you installed the **advanced** package and there is no log file, this usually indicates that .NET 11 Desktop Runtime x64 is not installed correctly (x86 vs x64 issue). Reinstall the correct version.

## The plugin does not show up in Stream Deck

1. Confirm the Stream Deck app is version 6.4+.
2. If you installed the **advanced** package, confirm .NET 11 Desktop Runtime is installed. [Requirements](install.md#requirements)
3. Close Stream Deck completely then open it again.
4. Go to `%APPDATA%\Elgato\StreamDeck\Plugins`. If you see a folder named `com.robdk97.scstreamdeck.sdPlugin`, delete it and try reinstalling after confirming steps 1 and 2.

## Double-clicking the downloaded `.streamDeckPlugin` file does nothing

1. Right-click the downloaded file and choose `Properties`.
2. If you see an `Unblock` checkbox, enable it.
3. Click `OK` and try again.
4. Make sure that you uninstalled any previous versions of the plugin.

!!! note
    Windows SmartScreen or antivirus can block new downloads. If the file was removed, download it again.

## Star Citizen path not detected

1. Drag `Control Panel` from the right panel and drop it to a desired key on the left.
2. Set a custom installation path for your desired channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`, or `TECH-PREVIEW`).

## The plugin is in the wrong language

1. Add the `Control Panel` action to a key.
2. Open the Property Inspector for that key.
3. Under `Plugin Language`, switch from `Auto` to your preferred language.
4. If `Auto` already looks correct, use `FORCE REDETECTION` and reopen the Property Inspector.

## Actions do nothing in game

For an `Adaptive Key`, check **Execution** in its Property Inspector. If it shows **Telemetry**, use the telemetry checks below. **Prefer telemetry** in Control Panel controls all Adaptive Keys; turn it off to require keybindings. Unsupported or disconnected telemetry falls back before a press, but an attempted telemetry request is never replayed as a keybinding.

For `Telemetry Action` or `Telemetry Toggle`, see [Telemetry is unavailable or a toggle does nothing](#telemetry-is-unavailable-or-a-toggle-does-nothing).

- Make sure Star Citizen is the active window.
- Try running the Stream Deck app as Administrator.
- If you changed any keybinding in-game while using the Plugin, you can either:

    1. Restart Stream Deck app.
    2. Use `Control Panel` and click `FORCE REDETECTION`.  
  

- Mouse button binds don't work while moving (mouse1 - mouse5)
If an in-game action is bound to `mouse1`…`mouse5`, Stream Deck-triggered input may only register when the mouse is not moving. 
This is a Star Citizen (EAC) limitation with synthetic mouse events (`SendInput`) during relative mouse handling.
Use a keyboard bind for Stream Deck actions for best reliability.

## Telemetry is unavailable or a toggle does nothing

1. In `Control Panel`, select the channel you are using and check the telemetry connection and passphrase status. If the channel is missing, configure its installation path.
2. The passphrase is read from the selected channel's game profile. If necessary, enter it manually and choose `Save Passphrase`; manual overrides are saved separately per channel.
3. If authentication fails, correct the game profile and choose `Retry now`, or save a manual override. Automatic reconnection pauses after authentication rejection rather than repeatedly submitting invalid credentials.
4. If telemetry is frozen, check the game itself. Repeated frame sequences during active play are treated as stale even when the connection remains open; menus and loading are excluded.
5. A value of `--` means the game has not supplied a usable value, or newer tracked-contract details are still pending. Amber instrument panels indicate unavailable values, not an inactive toggle. A toggle with an unknown or transitioning state cannot send a request. Unavailable picker entries are not advertised by the connected game.
6. Check `Last action`: an inactive input map requires a suitable game context; a filtered action is blocked by the game; rate limiting requires waiting before pressing again. The plugin does not automatically retry actions.
7. Depending on the game version, telemetry or telemetry actions may be unavailable.

Use `Retry now` to reread the game profile or skip a pending reconnection delay after a disconnect. Unchanged rejected credentials remain paused; a live or frozen connection is not restarted. The feedback box above Custom Installation Paths is hidden when there is no message.

On `Telemetry Dial`, rotation changes display pages, not game settings. Game actions require explicit opt-in and SDK field mappings; unsupported cycle requests show an alert. `Adaptive Dial` remains available for arbitrary keybinding assignments.

Custom warning thresholds use displayed units, not necessarily raw protocol values. Check the multiplier and whether low/high thresholds have the correct order. Overrides apply only to the selected schema field.

The game action catalog is refreshed on connection, not polled continuously. Without action discovery, stats can still work, but telemetry actions and toggles stay disabled; Adaptive Keys use keybindings.

Custom images assigned in Stream Deck override the generated instrument background. To return to the original plain appearance, disable `Instrument style` in that key's Property Inspector. Native title visibility and font settings still apply.

See [Telemetry setup and controls](usage.md#telemetry) or the [manual setup guide](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).

## I can't see Adaptive Key / Toggle Key in the Multi Action list

This has been disabled by default, if you want to enable it:

1. Go to `%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin\`.
2. Open `manifest.json` in a text editor.
3. Find the line with `"SupportedInMultiActions": false,` and change it to `"SupportedInMultiActions": true,`.

!!! note
    I would recommend not using Toggle Keys in Multi Actions, as their state management can lead to unexpected behavior. Adaptive Keys are generally safe to use in Multi Actions.
