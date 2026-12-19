# Usage

## Adaptive Key

Use `Adaptive Key` for bindings you want to trigger in Star Citizen.
This is the most common key type you will use.

Basic flow:

1. Drag `Adaptive Key` onto a Stream Deck key.
2. Click on it to open the Property Inspector.
3. Select the Star Citizen function you want.
4. (Optional) Select a sound file (.wav/.mp3) from your system.

**Prefer telemetry** is enabled by default in **Control Panel**. Adaptive Keys use telemetry for supported single-press actions and keybindings otherwise; held or timed bindings keep their activation modes.
**Execution** in each key's Property Inspector shows the selected route. Attempted telemetry requests are never repeated as keybindings. Use **Telemetry Action** to require telemetry.

![Adaptive Key](assets/images/adaptive-key.png){ style="width:50%; height:auto;" }

## Adaptive Dial *(Stream Deck+)*

Use `Adaptive Dial` on a **Stream Deck+** device to map Star Citizen functions to the physical dial.

Each dial slot is independent:

| Slot | Trigger | Behaviour |
|---|---|---|
| **Rotate Left** | Turn dial counter-clockwise | Executes the assigned function once per tick |
| **Rotate Right** | Turn dial clockwise | Executes the assigned function once per tick |
| **Push** | Press the dial down / release | Executes the assigned function using its activation mode (e.g., Tap vs Hold) |

Basic flow:

1. Drag `Adaptive Dial` onto a dial slot on your Stream Deck+.
2. Click on it to open the Property Inspector.
3. Select a Star Citizen function for each slot you want to use (slots left empty are ignored).
4. (Optional) Select a sound file (.wav/.mp3) to play on dial press.

![Adaptive Dial](assets/images/adaptive-dial.png){ style="width:50%; height:auto;" }

!!! tip "Rotation step size"
    Each physical tick of the dial fires the function exactly once, so fast spins will queue multiple executions automatically.

## Toggle Key

Use `Toggle Key` for bindings that have two states (e.g., landing gear up/down).
By default, you can set a Reset threshold to resync the key state if it gets out of sync with the game.
While you can use all functions with Toggle Keys, they are best suited for functions that have a clear On/Off state.

Basic flow:

1. Drag `Toggle Key` onto a Stream Deck button.
2. Click on it to open the Property Inspector.
3. Select the Star Citizen function you want.
4. (Optional) Select the matching telemetry state to synchronize the key with the game. Choose `None` to use the local state instead.
5. (Optional) Set a Reset threshold (from 0.2 to 10 seconds, default is 1). Without telemetry, holding for this duration flips the displayed state without sending the binding. With telemetry selected, the hold is suppressed without changing either state.
6. (Optional) Select a Sound file (.wav/.mp3) from your system.

Telemetry must be enabled as described below. A short press still executes the selected keyboard or mouse binding; it does not send a telemetry action. If telemetry is unavailable, the key retains its last displayed state until a new value arrives.

![Toggle Key](assets/images/toggle-key.png){ style="width:50%; height:auto;" }

## Telemetry

Telemetry provides live readings and supported game actions. **Prefer telemetry** affects only Adaptive Keys, not dedicated telemetry controls.

### Setup

1. Enable the game's telemetry service using the [telemetry setup guide](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).
2. Add **Control Panel**. The plugin follows the running game's channel; your manual selection is used when the game is closed.
3. Check connection, passphrase, and action status. The passphrase is read from the channel's game profile. To override it, enter a value in the masked field and choose **Save Passphrase**.

Overrides are encrypted for the current Windows user and stored outside the plugin installation, separately for each channel. **Clear override** restores profile-based credentials for that channel. Passphrases must contain 1-128 printable ASCII characters; surrounding whitespace is trimmed. They are never sent back to the Property Inspector. An older shared credential is migrated only to the initially selected channel. No environment variable or `user.cfg` changes are required.

Action discovery runs once per connection. Its status indicates whether the game advertises actions, not whether the current game context allows them. Stats can work without action discovery; telemetry actions cannot.

Authentication rejection pauses reconnection. Correct the game profile and choose **Retry now**, or save a manual override. Retry rereads profile credentials and skips a pending reconnect delay; it does not restart a connected or frozen stream or resubmit unchanged rejected credentials.

### Telemetry Action

Add `Telemetry Action` and select an action, such as **Player Emotes / Wave**. Each press sends one request without a keybinding or held input. The searchable picker includes cached functions and game-advertised actions, marks unavailable entries, and retains saved selections.

The session must be connected, authenticated, and not frozen. The game must support the action and allow it in the current context. Failures show an alert; see **Last action** in the Control Panel. Duplicate in-flight presses are ignored, with no automatic retries or keybinding fallback.

Hide **Label** or the native Stream Deck title when using an image with its own text.

### Telemetry Toggle

Add `Telemetry Toggle` and select a toggle. It displays the reported state and requests the opposite state on press. Labels and state text can be hidden independently.

Unknown or transitioning states show `--`, even when state text is hidden. No request is sent until the state is known; after sending, the key waits for confirmation. Pressing while it waits shows an alert.

Both mapped actions must be advertised by the game. Unsupported selections are retained but cannot execute. Field-backed toggles use the SDK's mappings, including inverted booleans. **Last action** explains rejections such as an inactive input map, filtering, or rate limiting.

Requests for the same action are coalesced while in flight and for at least 200 ms afterward; rate limiting extends this window. Requests are never automatically retried.

!!! warning "Game build support"
    Depending on the game version, telemetry or telemetry actions may be unavailable.

### Telemetry Stat

Add `Telemetry Stat` and select a reading. The value is always shown; hide the label to make more room. Missing values appear as `--`.

The `Fields / ...` groups provide schema-aware units, percentages, enum labels, and derived readings such as ready weapon counts. Saved model-path selections retain their original value formatting. Frame and game diagnostics depend on what the game supplies; not all units are documented.

A frozen stream makes readings unavailable when frame sequences stop advancing during active play, with a content-based fallback for older builds. Menus and loading are excluded. Contract details remain unavailable while a newer revision is pending, rather than showing the previous contract.

The `Life` group shows the lifecycle sequence and latest event. These survive reconnects within a session; changing channel or passphrase creates a new session.

### Key appearance

Telemetry keys use instrument panels by default: cyan for stats, green or muted for active or inactive toggles, and amber for unavailable readings. Progress bars require a real gauge maximum or known ratio. Disable **Instrument style** for a plain background.

Custom images, including separate toggle-state images, override generated backgrounds. Labels and values remain native Stream Deck titles, so their font and visibility settings still apply.

### Field display and warnings

Selecting a `Fields / ...` entry exposes optional decimal places, a raw-value multiplier, unit, and number format. Leave entries empty for SDK defaults. `Compact key text` uses the SDK's compact surface; touch displays keep the fuller touch formatting.

Warning, danger, and critical thresholds are optional and expressed in **displayed units after the multiplier**, before compact notation. For example, a ratio displayed as a percentage can use low thresholds of 30, 20, and 10. Low thresholds must decrease in severity order; high thresholds must increase. Invalid threshold sets are ignored. No game-specific health or temperature limits are invented.

Stat accents and touch readouts change from cyan to yellow, orange, or red as severity increases. Warning colors can be disabled. Amber still means unavailable, never a real zero. Custom key images take precedence over generated colors.

Display overrides belong only to the selected field. Selecting a different field cannot apply the previous field's scale or warning limits. Saved model-path selections keep their original formatting.

### Telemetry Dial (Stream Deck+)

Add `Telemetry Dial` to a dial. Each **200 x 100 touch-display segment** shows a reading, label, page indicator, and a progress bar when a real range exists.

1. Select a value and choose `Add selected field`. Repeat for up to 16 pages.
2. Use `Up`, `Down`, and `Remove` to arrange the pages.
3. Rotate to browse pages; navigation wraps at either end.
4. Press or tap to switch between the large readout and details. Long text and enum labels wrap to two lines, or three in details; excess text is truncated. Gauge details show current and maximum values.

Captions show field context or units, and indicate unavailable readings. Contract pages also show objective progress or contract status.

Without an explicit page list, the selected value is shown; a new dial defaults to flight speed. The currently selected field's display overrides also apply when that field is a page; other pages use SDK defaults.

The dial is **read-only by default**. With **Enable mapped game actions** selected, press for a mapped toggle or hold and rotate for a mapped cycle action. Unmapped presses still switch views; normal rotation browses pages, and tapping always switches views. Unknown states and unsupported actions cannot execute. Requests are never automatically retried.

### Design and SDK usage

The official [CIG StarDeck plugin](https://github.com/cig-oss/sc-stardeck-plugin) informed the field-driven design: schema-owned formatting and action metadata, distinct missing values, surface-specific text, range-aware bars, severity colors, and display-first rotary navigation. This plugin's visuals and implementation are independent; no CIG artwork or implementation was copied.

The SDK's capture/replay API is exercised with synthetic in-memory recordings in integration tests. The plugin does not automatically record live player telemetry or add a capture upload feature.

## Control Panel Key

Use `Control Panel` for global plugin settings:

- Theme
- Preferred channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`, `TECH-PREVIEW`)
- Plugin Language (auto-detect or manual override)
- Telemetry connection, action availability, and saved passphrase controls
- Prefer telemetry for all Adaptive Keys (enabled by default)
- Custom installation paths (if auto-detection fails)
- Force Redetection
- Factory reset

### Where settings apply

| Scope | Settings |
|---|---|
| Plugin-wide | Theme, UI language, preferred channel, and **Prefer telemetry** |
| Per game channel | Installation path and encrypted passphrase overrides |
| Per control | Functions, readings, dial pages, display options, and click sound |

Set **Prefer telemetry** once, not on individual keys. It affects Adaptive Keys only:
dedicated telemetry controls still require telemetry, while Adaptive Dial and Toggle Key
continue to execute their configured keybindings.

### Automatic channel selection

The plugin checks the running game's executable path at startup and every two seconds.
When it matches a configured installation, keybindings and telemetry (including that channel's passphrase) switch together.
The running game takes priority over manual channel selection; manual selection is saved as the fallback for when the game exits.
If the process path is inaccessible, the installation is unknown, or multiple channels are running, the active channel is left unchanged.
No administrator privileges are requested.

![Control Panel](assets/images/control-panel.png){ style="width:50%; height:auto;" }


!!! note "What Force Redetection & Factory Reset do"
    - **Force Redetection**: Re-runs the auto-detection of your Star Citizen installation path and keybindings. Use this if you moved your installation or changed keybindings in-game.
    - **Factory Reset**: Clears installation data, path overrides, theme, language, and channel preferences, then rebuilds keybindings. Telemetry preference returns to enabled. Saved passphrase overrides are kept; use **Clear override** to remove them.

!!! tip "Plugin language"
    The plugin UI supports English, German, French, and Spanish. By default it follows the detected language, but you can change it from the `Control Panel` if you want to use a different language.
