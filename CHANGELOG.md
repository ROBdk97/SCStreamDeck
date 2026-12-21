# Changelog

**Version format:** `MAJOR.MINOR.PATCH.BUILD`

| Position  | Meaning                                            | Example / Usage                                                                                                                          |
| --------- | -------------------------------------------------- |------------------------------------------------------------------------------------------------------------------------------------------|
| **MAJOR** | Major product milestone or breaking change in behavior | `1.0.0.0` = First stable, feature-complete release for the planned scope; a later major version may also mark a significant product milestone. |
| **MINOR** | Big user-facing release / new feature line         | `0.1.0.0` = New features, UX overhauls, or major internal changes that affect users. Breaking changes will be called out with a warning. |
| **PATCH** | Smaller compatible improvements + bug fixes        | `0.0.1.0` = Small UX improvements and bug fixes. Existing settings shouldn't be affected.                                                |
| **BUILD** | Internal-only / no user-visible changes            | `0.0.0.1` = Code cleanup, refactors, tests without functional changes.                                                                   |

Notes:
- Versions below `1.0.0.0` are pre-release.
- A tag with a prerelease suffix, such as `v2.0.0.0-rc.1`, creates a GitHub prerelease.
  Stream Deck receives the numeric version (`2.0.0.0`), so each subsequent update,
  including the final release, needs a higher numeric version for automatic upgrades.
- If a release resets settings or requires manual steps, it will be explicitly highlighted.

---

## v2.2.0.0 - Minor Release

### Controls and customization

- Added direct telemetry actions, optional readings, and conditional rules to Adaptive Keys. Rules can override titles, theme-dependent accents, images, press actions, and ordered action sequences; entry sounds and blinking are optional.
- Added direct telemetry toggles to Toggle Keys, alongside their existing local and telemetry-synchronized keybinding modes.
- Added three independent touch areas and optional telemetry displays to Adaptive Dials. In Functions mode, touch areas inherit the rotate-left, push, and rotate-right bindings unless individually overridden. The new telemetry dial mode brings page browsing and optional mapped actions while preserving normal bindings for when the mode is turned off.
- Added a mouse-axis rotation mode to Adaptive Dials, with adjustable sensitivity and direction. Choose game functions with a mouse axis or wheel step, optionally combined with keyboard keys. It simulates mouse movement or wheel input while retaining existing dial assignments; joystick and gamepad axes are not supported. The sensitivity slider follows the selected theme.
- Choose Functions, Mouse axis, or Telemetry dial mode above the Adaptive Dial settings; an optional telemetry value remains available in the first two modes.
- Added selectable instrument designs to Adaptive and Toggle Keys and cockpit displays to Adaptive Dials, including a heading compass and field-scoped raw-value scales. Styles use the selected theme and show progress only for known or explicitly configured ranges.
- Added four themes: the light Origin Starlight, Terra Verdant, Banu Amethyst, and Pyro Ember. Theme colors now also apply to supported key and dial instruments.
- Newly selected rule images are embedded in action settings for profile exports.
- Expanded searchable dropdown menus that adapt to available space and make long selected entries easier to read. Large searchable selections, including bindings and telemetry fields and actions, can be cleared individually; binding hints and a Control Panel file status are also available without a profile name.
- Reorganized Property Inspectors with settings summaries, collapsible keybindings, and consistent searchable pickers. New controls use a neutral placeholder except Control Panel; custom images retain priority.
- Set a transparent default for the dial icon shown in the Stream Deck application's circular dial view. User-selected icons remain supported.
- Hid the older separate telemetry actions from the action list while keeping existing profile instances supported. Control Panel can optionally update supported instances to the adaptive controls, with a backup and unsupported settings left unchanged.
- Legacy profile conversion supports compatible mhwlng dials, with behavior differences and unsupported configurations explained before conversion.

### Telemetry and tools

- Read the active game channel's telemetry schema when available, falling back to the bundled schema, and expose additional fields with generic formatting.
- Added a Control Panel export of function, telemetry, and profile identifiers for reference and automation, including generated base settings and documented telemetry and Dial options without personal keybindings.
- Improved telemetry state projection and action handling used by the adaptive controls.
- Updated `ROBdk97.ScLocalTelemetry` to 1.0.2.
- Updated documentation and example images for adaptive controls, rules, themes, and dial instruments.

### Privacy and security

- Added a privacy notice covering local data use, storage, deletion, and contact options, plus privacy and security guidance in Control Panel and the installation documentation.
- Added private vulnerability and sensitive privacy incident reporting through GitHub Security, with incident-handling guidance and reminders to review logs, profiles, and exports before sharing.

## v2.1.0.0 - Minor Release

- Added optional conversion of jarex985 and supported mhwlng Stream Deck profile actions, with backups and a report of actions left unchanged.
- Added a Control Panel shortcut to the plugin folder and a separate profile-conversion log.
- Clarified installation choices, startup troubleshooting, and how to find and share logs.

## v2.0.0.0 - Major Release

### Controls and Displays

- Added `Telemetry Action` for one-shot game actions, including emotes, without keybindings. Its searchable picker shows game support.
- Adaptive Keys now prefer telemetry for supported single-press actions, controlled by one default-on setting in the Control Panel. Each key's Property Inspector shows the route; other bindings retain their activation modes.
- Added `Telemetry Stat` and `Telemetry Toggle`. Existing `Toggle Key` can also display telemetry state while executing its keybinding.
- Added `Telemetry Dial` for Stream Deck+ with up to 16 ordered pages, detail views, and optional mapped toggle and cycle actions.
- Added schema-aware units, percentages, enum labels, derived readings, lifecycle events, revision-aware contracts, and game diagnostics.
- Added field-scoped precision, scaling, units, number formats, compact text, and warning thresholds. Saved model-path selections retain their value formatting.
- Generalized telemetry labels, dial captions, and long-text wrapping across readings, including jurisdiction and contract displays.
- Added optional instrument panels with toggle states, range-based progress bars, and severity colors. Custom images and native key-title settings take precedence.
- Expanded action mappings and cycle selections; older keybinding caches rebuild automatically.

### Setup and Customization

- Added Control Panel feedback for connection, authentication, action support, and request results, with manual retry.
- Added game-profile passphrase detection and a masked Control Panel input for encrypted per-channel overrides. The active channel follows a configured running game automatically.
- Improved Property Inspector dropdown layout, wrapped picker labels, field controls, and dial-page styling.
- Applied the selected theme across all Property Inspectors and added Crimson Corsair.

### Reliability

- Fixed saved dial actions, toggle reset duration, and asynchronous Property Inspector initialization. Late settings loads no longer overwrite newer edits.
- Serialized plugin-state updates and resets so concurrent settings changes no longer overwrite one another.
- Consolidated file-picker behavior and removed timing-based settings suppression, preserving both root-container and legacy element-ID wiring.
- Kept the chosen input route until release; attempted telemetry requests never fall back to keybindings.
- Added frozen-stream detection and clearer distinction between authentication failures, disconnects, unavailable readings, and unsupported actions.
- Cleared stale readings and action availability when telemetry expired, disconnected, or switched session; preserved telemetry watchers across channel and passphrase changes.
- Serialized passphrase updates and coalesced duplicate action requests while respecting game rate limits. Actions are not automatically retried.

### Release and Development

- Added validated four-part release tags with optional prerelease suffixes. GitHub prereleases retain numeric .NET and Stream Deck versions.
- Integrated the published `ROBdk97.ScLocalTelemetry` 1.0.1 SDK with its refreshed telemetry schema and action catalog; source builds do not require a sibling checkout.
- Updated setup, credential, control-selection, troubleshooting, and contributor guidance.
- Added loopback gRPC integration tests and capture/replay tests using synthetic telemetry frames in memory.
- Added regressions for concurrent state changes and asynchronous Property Inspector settings loading, covering source and generated JavaScript.

## v1.2.6.0 - Patch Release

### Features / Improvements

- Updated the plugin and all solution projects to .NET 11.
- **Advanced installation:** the runtime-required package now requires the .NET 11 Desktop Runtime x64.

### Internal / Refactor

- Updated .NET dependencies and supporting build and test libraries.
- Removed the separate .NET analyzers package in favor of the SDK-provided analyzers.
- Updated CI and release workflows to use the .NET 11 SDK.

### Documentation

- Updated installation and troubleshooting instructions with the .NET 11 runtime requirement.

## v1.2.5.0 - Patch Release

### Security

- Updated .NET 10 package dependencies to `10.0.14` in response to Brotli2Shell (`CVE-2026-111497`).
- Raised the minimum `mkdocs-material` version to `9.7.7` to exclude releases affected by search-suggestion XSS (`CVE-2026-73295`).

### Internal / Refactor

- Updated the audio playback components and related dependencies.
- Improved audio data handling and added tests to verify it behaves correctly.
- Updated supporting libraries and refreshed the Property Inspector files.

## v1.2.4.1 - Patch Release

### Bug Fixes

- Fixed issue #7 where some mouse wheel/mouse-axis actions (for example `Mining Increase Laser Power`) were missing from the `Adaptive Dial` function dropdown.
- Fixed function details in the Property Inspector so mouse-axis bindings are shown under `Mouse` instead of incorrectly appearing as `Unbound`.

### Internal / Refactor

- Updated selected `PluginCore` NuGet dependencies to newer patch versions (`Microsoft.CodeAnalysis.NetAnalyzers`, `Microsoft.Extensions.DependencyInjection`, `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Win32.SystemEvents`, and `System.Drawing.Common`).

## v1.2.3.0 - Minor Release

### Features / Improvements

- Added a `Touch Strip Text` toggle for `Adaptive Dial` so the dial title can be shown or hidden on the Stream Deck+ touch strip.

### Bug Fixes

- Reworked the Adaptive Dial feedback layouts to remove the default grey bottom-right bar.
- Increased the usable icon area and balanced the captioned layout so the icon no longer looks cramped next to the touch-strip text.

## v1.2.2.1 - Build Release

### Internal / Refactor

- Updated multiple NuGet dependencies to their latest versions, including analyzers, DI, NLog, SystemEvents, ZstdSharp, FluentAssertions, and test tools. These updates bring bug fixes, improvements, and new features.

## v1.2.2.0 - Patch Release

### Bug Fixes

- Fixed a Property Inspector localization security issue by removing HTML-based translation rendering from the shared i18n helper and switching localized help text to plain text.

## v1.2.1.0 - Patch Release

### Features / Improvements

- Improved startup and refresh performance by reusing generated keybinding data in memory instead of immediately reloading it from disk after regeneration.
- Improved keybinding/profile detection performance by caching resolved `actionmaps.xml` paths and watching only the resolved profile directory instead of the full channel tree.
- Improved `Data.p4k` processing performance by reusing the active archive session and caching directory scan results during regeneration/localization work.

### Bug Fixes

- Fixed unnecessary repeated plugin state file reads/writes during normal operation by caching the active `PluginState` in memory.

### Internal / Refactor

- Updated the keybinding output pipeline to return the generated `KeybindingDataFile`, allowing downstream services to reuse the in-memory data directly.
- Expanded affected unit tests to cover the optimized initialization and keybinding processing flow.

### Documentation

- Updated the docs and README to use direct latest-release download links for both plugin packages:
  - `com.robdk97.scstreamdeck.runtime-included.streamDeckPlugin`
  - `com.robdk97.scstreamdeck.runtime-required.streamDeckPlugin`
- Updated the usage/install documentation to reflect the current `Control Panel` options, including `TECH-PREVIEW` channel support and the `Plugin Language` auto-detect/manual override setting.

## v1.2.0.0 - Minor Release

### Features / Improvements

- Added `Adaptive Dial` action for Stream Deck+ devices. Supports assigning separate Star Citizen functions to rotate left, rotate right, and dial push. Rotation executes the assigned function once per tick. Push respects the action's activation mode (e.g., Tap vs Hold).
- Click sound support for the `Adaptive Dial` (same `.wav`/`.mp3` configuration as `Adaptive Key`).
- Added dual release packages for installation:
  - `runtime-included` for the simple install path with the .NET runtime bundled
  - `runtime-required` for the smaller advanced install path that uses the system-installed .NET 10 Desktop Runtime x64
- Updated the plugin/runtime target to `.NET 10`.
- Added plugin UI localization for English, German, French, and Spanish.
- Added a `Plugin Language` setting in the `Control Panel` with auto-detect and manual override support.
- Added `TECH-PREVIEW` as a supported Star Citizen channel alongside `LIVE`, `HOTFIX`, `PTU`, and `EPTU`.

### Internal / Refactor

- `SCActionBase` and `ControlPanelKey` now inherit from `KeypadBase` instead of `KeyAndEncoderBase`, removing stub dial/touchpad overrides that were never used for key actions.
- Added explicit `Controllers` declarations (`Keypad` / `Encoder`) to all actions in `manifest.json`.
- Added unit tests for `AdaptiveDial` covering rotation resolution and executable binding resolution.
- Refactored Property Inspector function picker logic into shared helpers (`SCPI.functionPicker`) used by both key and dial scripts, reducing duplicated code.

### Documentation

- Updated the docs for the two install methods (`Simple` and `Advanced`) and the new release package names.
- Documented `Control Panel` language selection, plugin localization support, and `TECH-PREVIEW` channel support.

## v1.1.3.0 - Patch Release

### Features / Improvements

- Bindings that use mwheel_up/mwheel_down will be retriggered while key is held down.

### Bug Fixes

- Fixed an Issue where some modifier keys didn't properly execute when combined with a mouse button.
- Fixed an Issue where `Hold` ActivationModes triggered multiple times when a binding had a modifier key

## v1.1.2.0 - Minor Release

### Features / Improvements

- Added `ActionMapsWatcherService` to monitor changes in `actionmaps.xml` and auto-sync keybindings in Stream Deck profiles when changes are detected (e.g., after in-game rebinding).
- Toggle Key now only shows Actions that are considered to be a `Toggle` based on their metadata, improving usability and reducing confusion.

### Bug Fixes

- Fixed an issue where actions with the same name/binding but different category/map would not be parsed correctly, which could lead to one action incorrectly shown as `Unbound`.
- Fixed an issue where Toggle Key would not maintain its state when switching between different pages on the Stream Deck, leading to inconsistent behavior. Now only resets the state when the user explicitly triggers the reset, or the application restarts.
- Fixed an issue where some action bindings would not get parsed and show up as `Unbound` (e.g., `focus_on_chat_textinput` with `return` key).

### Documentation

- Added a note about mouse button bindings not working when moving the mouse. This is a Star Citizen (EAC) limitation which i can't do anything about.

### Internal / Refactor

- Introduced a keybindings JSON schema version to force-refresh cached keybindings when the data format changes.

## v1.0.2.0 - Patch Release
> [!NOTE]
> This update introduces a stable v2 identifier format for saved function bindings (v2|<actionName>|<mapName>).
> Existing Stream Deck profiles using the legacy format remain supported and will auto-migrate when the key becomes active/visible.

### Bug Fixes

- Fixed an issue where some keybindings would not get parsed correctly if it just contained a modifier (e.g. `Left Ctrl`), 
  or didn't have a UICategory assigned. 

## v1.0.1.0 - Patch Release

### Bug Fixes

- Fixed an issue where Data.p4k was not closed properly after reading, which could lead to file locks (e.g. when verifying game files in the launcher).

## v1.0.0.0 - Major Release
> [!NOTE]
> No breaking changes from v0.3.0.0. This is the first stable, feature-complete release for the planned scope.

### Features / Improvements

- Added `Toggle Key` to switch between two states, with an optional reset if the state gets out of sync
- Removed unbound functions category from the function dropdown
- Added a warning indicator for functions that have no keybinding
- Improved `Force Redetection` to re-scan `actionmaps.xml` from auto-detected installs and custom install paths, then refresh cached data

### Bug Fixes

- Various minor bug fixes and improvements

### Documentation

- Updated documentation to reflect new features and changes
- Added a legal note and “Made by the Community” badge to the docs site
- Minor spelling/grammar fixes across the docs

### Internal / Refactor

- Reduced technical debt (code cleanup + improved comments)

## v0.3.0.0 - Minor Release

### Features / Improvements

- Added a new `Control Panel` key along with a redesigned Property Inspector UI/UX
- Added theme switching support and a shared base CSS stylesheet so users can create custom themes
- Added the `Default` and `Crusader Blue` themes
- Added channel switching support to the `Control Panel` key
- Improved `Control Panel` UI/UX for channel overrides and state management (clearer loading/success/error states)
- Improved keybinding processing and action mapping (better label disambiguation and metadata usage)
- Improved installation detection UX/messaging
- Removed the `custom-paths.ini` workaround (custom paths are now managed via the `Control Panel` key)

### Bug Fixes

- None explicitly called out for this release (mostly new functionality plus stability/UX improvements)

### Internal / Refactor

- Major refactor/cleanup across keybinding services (executor/parser wiring simplifications; removed unused deps; some helpers moved to static)
- Reduced risk hotspots and improved maintainability by extracting logic into focused helpers/services
- Expanded and reorganized unit tests significantly (keybinding parsing/execution, activation modes, installation/state, localization, data parsing)
- Reduced reliance on `[ExcludeFromCodeCoverage]` by covering previously excluded logic with tests
- SonarQube/Rider-driven cleanup: reduced cognitive complexity, standardized formatting, removed dead code, tightened access modifiers
- DI/service initialization cleanup and consolidation

## v0.2.2.1

### Features / Improvements

- (Experimental) Added a click sound feature to provide audio feedback
- Sound file can be configured for every key in the Property Inspector
- Supported formats: `.wav` and `.mp3`
- Only supports the key press event for now; activation modes are ignored

### Bug Fixes

- None

### Internal / Refactor

- Major internal refactor of the test project structure and organization
- Removed `UnitTests` and added a `Tests` project with better structure
- Major refactor of the PluginCore project structure and organization
  (should not affect functionality; improves maintainability and readability)


## v0.2.1.0

### Features / Improvements

- Added `custom-paths.ini` as a backup plan if auto-detection still fails to locate the Star Citizen installation path
- Users can manually add installation paths to `custom-paths.ini` located in the plugin root folder
- The plugin checks these paths if auto-detection does not find a valid installation
- Instructions for editing `custom-paths.ini` are included in the file

Path to plugin: `%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin`

### Bug Fixes

- Fixed an issue where auto-detection was too restrictive and would miss valid installation paths

### Internal / Refactor

- Improved error handling and logging for installation path detection


## v0.2.0.0 - Minor Release

> [!WARNING]
> **Note: Keybindings from earlier Plugin Versions inside Stream Deck App will be reset due to internal changes.**

### Features / Improvements

- None

### Bug Fixes

- Corrected mouse wheel direction mapping for Star Citizen
- Fixed issues with action parsing and unbound actions
- Minor UI and CSS improvements

### Internal / Refactor

- Removed some debug logging and cleaned up comments
- Updated collection initializations
- Refactored handler registration and restricted visibility for cleaner architecture
- Streamlined `SmartToggleHandler` execution for clarity and reliability
- Modularized input executor and keybinding loader for better error handling
- Consolidated `ActivationModeHandler` metadata into the execution context

## v0.1.0.2

### Features / Improvements

- None

### Bug Fixes

- Press & Delayed Press now execute correctly as long as the key is held down
- Updated CSS to prevent pointer events on dropdown overlays

### Internal / Refactor

- Cleaned up comments and removed unused code
- Improved logging messages for better clarity

## v0.1.0.1

### Features / Improvements

- Added a basic UI theme (Concierge color scheme)
- Added the default key SVG

### Bug Fixes

- Minor bug fixes

## v0.1.0.0

### Features / Improvements

- Initial release
