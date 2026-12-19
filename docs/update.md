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

In the `Control Panel` action, select **Convert legacy profiles**. This converts jarex985 actions and supported mhwlng static actions across your profiles. For mhwlng actions, first configure the desired game channel so its game data is available. The converter uses the active channel shown in Control Panel. Unsupported, unconfigured, or unrecognized actions remain unchanged and are reported. This does not change your in-game keybindings.

Before confirming, you can export each profile as a backup using Stream Deck: **Settings → Profiles → select the device → right-click the profile → Export**. To import a backup later, double-click the exported file.

After confirming, quit Stream Deck completely, including its system-tray icon, when the conversion window asks. Do not reopen it until conversion finishes. Before changing files, the converter makes an automatic backup and displays its location.

To restore that backup, quit Stream Deck completely. In `%APPDATA%\Elgato\StreamDeck\ProfilesV3`, move the folders matching the backed-up `.sdProfile` folders to another location, then copy the backup folders into `ProfilesV3`. This restores those profiles to their state before conversion; later changes remain in the folders you moved. Restart Stream Deck afterward. An exported backup can instead be imported by double-clicking it.

After conversion, check the affected profiles and test their actions in game. Adaptive Keys may use telemetry instead of keybindings, depending on your settings; see [Adaptive Key](usage.md#adaptive-key). Once everything works and no needed actions still depend on the old plugins, uninstall those plugins in Stream Deck under **Settings → Plugins**: right-click each old plugin and choose **Uninstall**. Keep your backups. Actions left unchanged may still require an old plugin.

The **Open plugin folder** button opens the folder containing `pluginlog.log`.

## Uninstall

1. Open Stream Deck.
2. Open `Settings`.
3. Go to the `Plugins` tab.
4. Select `Star Citizen Stream Deck`.
5. Right-click and choose `Uninstall`.
6. If this doesn't work, preserve any [diagnostic logs](troubleshooting.md#find-diagnostic-logs), then quit Stream Deck completely. As a last resort, delete `com.robdk97.scstreamdeck.sdPlugin` from `%APPDATA%\Elgato\StreamDeck\Plugins`. Plugin-local settings and logs in that folder will be removed.


