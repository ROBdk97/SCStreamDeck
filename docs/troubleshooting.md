# Troubleshooting

## Keys show green text with a question mark

Green text with a question mark can mean that the action's plugin is not installed or could not start. This can happen with **Star Citizen Stream Deck** as well as the older **jarex985** or **mhwlng** plugins.

Select the affected key and check its action details, if shown. The profile's download page or creator may also identify the required plugin. Green text alone does not identify it.

For this plugin, follow [This plugin does not start](#this-plugin-does-not-start). For an older plugin, reinstall it or [convert supported legacy profiles](update.md#convert-legacy-profiles). Installing this plugin does not automatically replace legacy actions.

After testing converted profiles, uninstall the old plugins only if no needed actions still depend on them; see the conversion instructions above.

## This plugin does not start

1. Check that **Star Citizen Stream Deck** is installed and appears in the Stream Deck actions panel. If it is missing, install the [Simple or Advanced package](install.md).
2. If you installed **Advanced**, install **.NET 11 Desktop Runtime x64** (not x86 or just the regular .NET Runtime). See [Install the runtime for Advanced](install.md#install-the-runtime-for-advanced).
3. Quit Stream Deck completely, including its system-tray icon, and reopen it.
4. If the problem persists, [find the diagnostic logs](#find-diagnostic-logs). A log may be missing if the plugin cannot start.

You can switch to **Simple** to avoid the separate runtime installation. See [Update & Uninstall](update.md) for installation and update instructions. Stream Deck keeps the action placements in its profiles.

## Find diagnostic logs

Select **Open plugin folder** in Control Panel. If the plugin cannot start, press **Win+R**, enter `%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin\`, and press Enter. Open `pluginlog.log` with Notepad to see startup information, warnings, and errors.

Profile conversion writes a separate `migration.log` in the same folder. It lists profile names and skipped actions. `MissingFunction` means no function was configured; `UnavailableFunction` means the function could not be matched to the selected channel's game data.

Review logs before sharing them: `pluginlog.log` can contain local paths, keybindings, and exception details, and `migration.log` contains profile names and function identifiers. Never post passphrases, credentials, raw telemetry captures, full profiles or other sensitive information publicly. Report vulnerabilities or sensitive privacy incidents through [GitHub Security](https://github.com/ROBdk97/SCStreamDeck/security/advisories), not a public issue. If the required .NET runtime is missing, the plugin cannot start and may not produce a log.

## Plugin is stuck on "Loading functions..."

Follow [This plugin does not start](#this-plugin-does-not-start). If it starts but functions still do not load, check the game installation path in Control Panel and try **Force Redetection**.

## The plugin does not show up in Stream Deck

Confirm the Stream Deck app is version 6.4+, then follow [This plugin does not start](#this-plugin-does-not-start). If reinstalling is necessary, follow [Update / Uninstall](update.md); keep any useful logs before uninstalling.

## Double-clicking the downloaded `.streamDeckPlugin` file does nothing

1. Right-click the downloaded file and choose `Properties`.
2. If you see an `Unblock` checkbox, enable it.
3. Click `OK` and try again.
4. If the plugin is already installed, check the package version and see [Update & Uninstall](update.md).

!!! note
    Windows SmartScreen or antivirus can block new downloads. If the file was removed, download it again.

## Star Citizen path not detected

If a function selector shows **“No installation detected. Set custom path.”**:

1. Find `Control Panel` in your profile, or add it to a Stream Deck key, then select it.
2. Under **Custom Installation Paths**, find the channel you use, such as `LIVE` or `PTU`.
3. Select that channel's `Data.p4k` file from its Star Citizen installation folder.
4. Wait for the functions to load. If they still do not appear, try **Force Redetection** and check the [diagnostic logs](#find-diagnostic-logs).

## Profile conversion did not work

Check `migration.log` for skipped actions and reasons. Make sure the desired game channel is configured, then try the conversion again. Unsupported actions stay unchanged. See [Convert legacy profiles](update.md#convert-legacy-profiles) for details and backup restoration.

## The plugin is in the wrong language

1. Add the `Control Panel` action to a key.
2. Open the Property Inspector for that key.
3. Under `Plugin Language`, switch from `Auto` to your preferred language.
4. If `Auto` already looks correct, use `FORCE REDETECTION` and reopen the Property Inspector.

## Actions do nothing in game

For an `Adaptive Key`, check **Execution** in its Property Inspector. If it shows **Telemetry**, use the telemetry checks below. **Prefer telemetry** in Control Panel controls all Adaptive Keys; turn it off to require keybindings. Unsupported or disconnected telemetry falls back before a press, but an attempted telemetry request is never replayed as a keybinding.

For a direct telemetry action or toggle, see [Telemetry is unavailable or a toggle does nothing](#telemetry-is-unavailable-or-a-toggle-does-nothing).

- Make sure Star Citizen is the active window.
- If Star Citizen runs as Administrator, try running Stream Deck as Administrator too.
- If you changed any keybinding in-game while using the Plugin, you can either:

    1. Restart Stream Deck app.
    2. Use `Control Panel` and click `FORCE REDETECTION`.  
  

- If an action uses a mouse-button binding (`mouse1`-`mouse5`), Star Citizen may only register it while the mouse is still. Use a keyboard binding for better reliability.

## Telemetry is unavailable or a toggle does nothing

### Connection or authentication

Check the active channel, connection and passphrase status in Control Panel. Configure the channel's installation path if needed, and confirm [telemetry is enabled in the game](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).

If authentication fails, correct the passphrase in the game profile and select **Retry now**, or enter it manually and select **Save Passphrase**. Overrides are saved per channel. Automatic reconnect pauses after authentication failure; retrying an unchanged rejected passphrase will not help. **Retry now** can also skip a pending reconnect delay, but cannot restart a live or frozen connection.

### Missing or frozen readings

`--` and amber indicate an unavailable value, not zero or an inactive toggle. The game may not provide the value yet, or updated contract details may still be pending. If telemetry is frozen during active play, check the game; menus and loading do not count as a frozen stream. Telemetry support can vary by game version.

### An action or dial does nothing

Check **Last action** in Control Panel. An inactive input map needs the right game context, a filtered action is blocked by the game, and rate limiting requires waiting before pressing again. An unknown or transitioning toggle state cannot send a request. Requests are not automatically retried.

Readings can work even when game actions are unavailable. Unavailable picker entries are not advertised by the connected game; action availability refreshes on reconnect. Dedicated telemetry actions and toggles require telemetry; eligible Adaptive Keys can use keybindings instead.

On an `Adaptive Dial` in **telemetry dial mode**, rotation changes pages. Enable **Enable mapped game actions** to use supported mapped actions, or choose **Dial mode → Functions** or **Mouse axis** to restore the corresponding bindings.

### Appearance or warning thresholds

Custom images override instrument backgrounds. Remove the image and disable **Instrument style** for a plain background. Warning thresholds use displayed units after the multiplier; check the multiplier and low/high order in [Field display and warnings](usage.md#field-display-and-warnings).

## I can't see Toggle Key in the Multi Action list

Adaptive Key supports Multi Actions by default. Toggle Key is disabled by default. To enable Toggle Key:

1. Go to `%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin\`.
2. Open `manifest.json` in a text editor.
3. Find the Toggle Key entry and change `"SupportedInMultiActions": false,` to `"SupportedInMultiActions": true,`.

!!! note
    Toggle Keys can become out of sync in Multi Actions. Prefer Adaptive Keys for this use.

## Still need help?

Open a [bug report](https://github.com/ROBdk97/SCStreamDeck/issues/new?template=bug_report.yml) and include relevant [logs](#find-diagnostic-logs). Review and redact personal information and credentials before sharing.
