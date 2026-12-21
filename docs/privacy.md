# Privacy and security

This notice describes the plugin in this repository. It does not cover the separate practices of Star Citizen, Elgato Stream Deck, GitHub or other software. Those providers' own notices apply to their services.

## What the plugin uses and why

- **Game telemetry:** When the game's telemetry service is enabled, the plugin connects to its default local endpoint, `127.0.0.1:2942`, to show readings, evaluate configured display rules and offer game-reported actions. The connection uses local plaintext HTTP/2; it is not encryption against other software running on the same computer. Readings are held in the plugin's running state and may be displayed in Stream Deck and on connected devices.
- **Game installation and settings:** The plugin reads installation information, game data and user keybindings to identify channels and populate function selectors. It also reads the selected channel's game executable for its telemetry schema when available, falling back to the bundled schema. It does not need your RSI account password.
- **Passphrase:** The plugin can read the telemetry passphrase from the selected game's profile. If you choose a manual override in Control Panel, it is stored separately for each channel using Windows Data Protection for the current Windows user. It takes precedence over the game-profile value.
- **Stream Deck configuration:** Control assignments, titles, images, rules and settings are stored in Stream Deck profiles. Optional conversion and update tools read and modify supported profiles and create a local backup. User-selected images may be embedded in profiles; sound settings can contain local file paths.
- **Diagnostics and export:** Logs help diagnose startup and control problems. The optional profile-reference export lists function and telemetry identifiers and action availability, not live readings; it is designed not to include the passphrase or personal keybindings. Its contents can include the channel, export time and game-supplied descriptions.

The telemetry connection is local; this plugin does not offer a feature to upload telemetry to a remote service. Information you choose to post or upload to GitHub or another service is received and handled by that service and anyone permitted to view it. Other software on your computer, including Stream Deck and its plugins, has its own data handling.

## Storage and deletion

No automatic retention or deletion period is specified. Files and backups can remain until you delete them; reinstalling or resetting the plugin is not a substitute for checking each location.

| Data | Location or removal |
| --- | --- |
| Manual telemetry passphrase overrides | `%LOCALAPPDATA%\ROBdk97\SCStreamDeck`. In Control Panel select each channel and use **Clear override**. This removes that channel's saved override and returns to the game-profile value when available. It does not remove the game's value. |
| Plugin settings, generated keybinding cache and logs | In the plugin folder under `%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin`. Control Panel's **Open plugin folder** opens it. Factory Reset clears plugin state and regenerates keybindings, but retains saved passphrase overrides. See [Uninstall](update.md#uninstall). |
| Stream Deck profiles | Managed by Stream Deck, normally under `%APPDATA%\Elgato\StreamDeck\ProfilesV3`. Use Stream Deck's profile controls to remove unwanted profiles or assignments. |
| Conversion backups | `%LOCALAPPDATA%\SCStreamDeck\ProfileBackups`. The conversion dialog also shows the backup location. Delete unwanted backups yourself after confirming you no longer need them. |
| Reference exports and other copies | The destination you selected, plus any copies, screenshots, captures or backups you made. Remove them separately. |

You can stop using telemetry by disabling it in the game or stopping the plugin. Review local files and backups before sharing or deleting them. Profiles, captures, screenshots and logs may contain sensitive player data, paths, identifiers or other private information. Never post passphrases or credentials.

## Contact and your choices

For support or general privacy questions, open a [GitHub issue](https://github.com/ROBdk97/SCStreamDeck/issues) without personal or sensitive details; issues are public. For a vulnerability or sensitive privacy incident, use [GitHub Security](https://github.com/ROBdk97/SCStreamDeck/security/advisories) and choose **Report a vulnerability**. This private reporting channel requires a GitHub account. Do not include live credentials.

Depending on applicable law and the circumstances, you may have rights concerning personal data, including access, correction or deletion. Contact the maintainer using the appropriate channel above. The legal basis and any consent requirements depend on the actual processing and jurisdiction; this notice does not assume one basis applies to every use.
