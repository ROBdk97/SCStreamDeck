# Update / Uninstall

## Update

1. Download the latest-release package:
   - [Simple / runtime included](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-included.streamDeckPlugin)
   - [Advanced / runtime required](https://github.com/ROBdk97/SCStreamDeck/releases/latest/download/com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin)
2. Double-click it to install. If its version is higher than the installed version, Stream Deck updates the plugin without uninstalling it first.

If Stream Deck does not accept a package with the same or an older version, uninstall the existing plugin first as described below. Keep any useful logs before uninstalling.

!!! note
    Your Stream Deck profile keeps the action placements. After an update or reinstall, check `Control Panel` settings if anything looks unexpected.

## Convert legacy profiles

In the `Control Panel` action, select **Convert legacy profiles**. This converts jarex985 actions and supported mhwlng static buttons and dials across your profiles. For mhwlng actions, first configure the desired game channel so its game data is available. The converter uses the active channel shown in Control Panel. Unsupported, unconfigured, or unrecognized actions remain unchanged and are reported. This does not change your in-game keybindings.

Supported mhwlng dials map counterclockwise, clockwise, push, and short touch to Adaptive Dial assignments. The touch assignment is copied to all three touch areas. **Behavior changes:** rotation sends one press per tick instead of holding the key until rotation stops; push uses the game's activation mode, touch uses the Adaptive Dial press duration, and a long touch also triggers the short-touch assignment. Dials with a long-touch assignment, a custom touch delay, an empty touch assignment, unknown settings or unresolved functions remain unchanged. Review migrated dials and test them in game.

Before confirming, export each profile as a backup using Stream Deck: **Settings → Profiles → select the device → right-click the profile → Export**. To import an exported profile later, double-click the exported file.

After confirming, quit Stream Deck completely, including its system-tray icon, when the conversion window asks. Do not reopen it until conversion finishes. Before changing files, the converter also creates an automatic emergency backup and displays its location.

### Restore the emergency backup

Prefer the exported profiles above. If you did not export them, the automatic backup can restore the affected profiles:

1. Quit Stream Deck completely, including its system-tray icon.
2. Open the backup location shown after conversion. It contains the affected `.sdProfile` folders, named by profile ID.
3. Open `%APPDATA%\Elgato\StreamDeck\ProfilesV3`. Move the folders with the same names as those in the backup to a safe location outside `ProfilesV3`. Leave other profiles alone.
4. Copy the backed-up `.sdProfile` folders into `ProfilesV3` and restart Stream Deck.

The restored profiles return to their state before conversion. Any later changes remain in the folders you moved; they are not merged into the restored profiles.

After conversion, check the affected profiles and test their actions in game. Adaptive Keys may use telemetry instead of keybindings, depending on your settings; see [Adaptive Key](usage.md#adaptive-key). Once everything works and no needed actions still depend on the old plugins, uninstall those plugins in Stream Deck under **Settings → Plugins**: right-click each old plugin and choose **Uninstall**. Keep your backups. Actions left unchanged may still require an old plugin.

## Update profile actions

Telemetry Stat, Action, Toggle, and Dial instances remain supported in existing profiles but are hidden from the action list. The **Update profile actions** button in Control Panel converts supported Stat and Action entries to Adaptive Keys, supported Telemetry Toggles to Toggle Keys, and supported Telemetry Dials to Adaptive Dials in telemetry mode. Their selected fields or actions, display settings, custom images and titles are retained. Unsupported entries and entries missing required settings are skipped and remain unchanged; a Stat or Dial with empty settings can still be converted.

The confirmation shows how many actions and profiles will change. Export your profiles first and quit Stream Deck when prompted; an automatic emergency backup is also created before changes are written. Restore it using the instructions above if necessary. Check updated keys in Stream Deck before making further changes.

The **Open plugin folder** button opens the folder containing `pluginlog.log`.

## Uninstall

1. Open Stream Deck.
2. Open `Settings`.
3. Go to the `Plugins` tab.
4. Select `Star Citizen Stream Deck`.
5. Right-click and choose `Uninstall`.
6. If this doesn't work, preserve any [diagnostic logs](troubleshooting.md#find-diagnostic-logs), then quit Stream Deck completely. As a last resort, delete `com.robdk97.scstreamdeck.sdPlugin` from `%APPDATA%\Elgato\StreamDeck\Plugins`. Plugin-local settings and logs in that folder will be removed.

Uninstalling does not necessarily remove Stream Deck profiles, exported files, profile backups or saved passphrase overrides. See [Privacy and security](privacy.md#storage-and-deletion) for their locations and deletion options.


