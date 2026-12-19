# Usage

Screenshots show example settings and simulated telemetry status. Displayed keybindings are illustrative, not game defaults.

!!! note "Example images"
    Some examples use optional **StarCitizen Kommand Kontrol Kit (SC-K3)** icons by **KVT Korp**, available separately on [Ko-fi](https://ko-fi.com/s/31ad64a606). This third-party artwork is not covered by the plugin's software license. Hide Stream Deck titles or labels when your chosen image already contains text.

!!! tip "Recommended companion resources"
    For more Star Citizen icon packs, color variants, and Stream Deck profiles, browse [KVT Korp's shop](https://ko-fi.com/kvtkorp/shop). Prebuilt profiles can target other plugins; check the creator's compatibility instructions before importing them.

Have a profile for an older plugin? See [Convert legacy profiles](update.md#convert-legacy-profiles).

## Example Stream Deck+ layout

An example combining all eight control types with sample readings.

![Illustrated Stream Deck+ with eight configured keys, four populated touch-display segments, and four rotary dials](assets/images/streamdeck-plus-example.png){ style="width:1080px; max-width:100%; height:auto;" }

Positions below are listed from left to right:

| Position | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| Top keys | Adaptive Key: Flight Ready | Toggle Key: lights on | Telemetry Action: Wave | Control Panel |
| Bottom keys | Telemetry Toggle: on | Telemetry Toggle: off | Telemetry Stat: vehicle health | Telemetry Stat: heart rate |
| Dials / touch display | Adaptive Dial: targeting | Telemetry Dial: speed | Telemetry Dial: health gauge | Telemetry Dial: jurisdiction details |

The telemetry dials are read-only in this example. Rotate to browse pages; press or tap to switch views. The Adaptive Dial uses the targeting assignments described below.

## Adaptive Key

Use `Adaptive Key` for bindings you want to trigger in Star Citizen.

Basic flow:

1. Drag `Adaptive Key` onto a Stream Deck key.
2. Click on it to open the Property Inspector.
3. Select the Star Citizen function you want.
4. (Optional) Select a sound file (.wav/.mp3) from your system.

**Prefer telemetry** is enabled by default in **Control Panel**. Adaptive Keys use telemetry for supported single-press actions and keybindings otherwise; held or timed bindings keep their activation modes.
**Execution** in each key's Property Inspector shows the selected route. Attempted telemetry requests are never repeated as keybindings. Use **Telemetry Action** to require telemetry.

![Adaptive Key with automatic telemetry execution](assets/images/adaptive-key.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom icon example**, using the SC-K3 Flight Ready image with the Stream Deck title hidden:

![Adaptive Key using the SC-K3 Flight Ready icon](assets/images/adaptive-key-face.png){ style="width:144px; max-width:100%; height:auto;" }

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

![Adaptive Dial with separate rotate-left, rotate-right, and push assignments](assets/images/adaptive-dial.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom icon example**, using the SC-K3 hostile-target cycling image and the title `Targeting`:

![Adaptive Dial with an SC-K3 hostile-target icon, previous and next target rotation, and nearest target on push or tap](assets/images/adaptive-dial-device.png){ style="width:360px; max-width:100%; height:auto;" }

**Show touch text** adds a caption below the icon. It uses your custom Stream Deck title, or `Adaptive Dial` when no title is set. Disabling it leaves a larger icon:

![Adaptive Dial touch display with an SC-K3 targeting icon, with the Targeting caption enabled and disabled](assets/images/adaptive-dial-displays.png){ style="width:440px; max-width:100%; height:auto;" }

!!! tip "Rotation step size"
    Each physical tick of the dial fires the function exactly once, so fast spins will queue multiple executions automatically.

## Toggle Key

Use `Toggle Key` for bindings that have two states (e.g., landing gear up/down).
It can track the state locally or synchronize with telemetry.

Basic flow:

1. Drag `Toggle Key` onto a Stream Deck button.
2. Click on it to open the Property Inspector.
3. Select the Star Citizen function you want.
4. (Optional) Select the matching telemetry state to synchronize the key with the game. Choose `None` to use the local state instead.
5. (Optional) Set a Reset threshold (from 0.2 to 10 seconds, default is 1). Without telemetry, holding for this duration flips the displayed state without sending the binding. With telemetry selected, the hold is suppressed without changing either state.
6. (Optional) Select a Sound file (.wav/.mp3) from your system.

Telemetry must be enabled as described below. A short press still executes the selected keyboard or mouse binding; it does not send a telemetry action. If telemetry is unavailable, the key retains its last displayed state until a new value arrives.

![Toggle Key with telemetry state synchronization](assets/images/toggle-key.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom state examples**, with the SC-K3 Light On and Light Off images. Assign separate images to each state in Stream Deck to distinguish them.

![Toggle Key using SC-K3 Light On and Light Off images](assets/images/toggle-key-face.png){ style="width:328px; max-width:100%; height:auto;" }

## Telemetry

Telemetry provides live readings and supported game actions. **Prefer telemetry** affects only Adaptive Keys, not dedicated telemetry controls.

### Setup

1. Enable the game's telemetry service using the [telemetry setup guide](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).
2. Add **Control Panel**. The plugin follows the running game's channel; your manual selection is used when the game is closed.
3. Check connection, passphrase, and action status. The passphrase is read from the channel's game profile. To override it, enter a value in the masked field and choose **Save Passphrase**.

![Control Panel telemetry status and passphrase input](assets/images/telemetry-setup.png){ style="width:420px; max-width:100%; height:auto;" }

Overrides are encrypted for the current Windows user and stored outside the plugin installation, separately for each channel. **Clear override** restores the passphrase from that channel's game profile. Passphrases must contain 1-128 printable ASCII characters; surrounding whitespace is trimmed. Saved passphrases are not displayed in the input field.

Readings can work even when game actions are unavailable. An available action may still be blocked by the current game context.

Automatic reconnection pauses after authentication fails. Correct the passphrase in the game's profile and choose **Retry now**, or save a manual override. See [Troubleshooting](troubleshooting.md#telemetry-is-unavailable-or-a-toggle-does-nothing) if the connection or readings do not recover.

### Telemetry Action

Add `Telemetry Action` and select an action, such as **Player Emotes / Wave**. Each press sends one request without a keybinding or held input. The searchable picker marks unavailable entries and keeps saved selections.

The session must be connected, authenticated, and not frozen. The game must support the action and allow it in the current context. Failures show an alert; see **Last action** in the Control Panel. Repeated presses while a request is pending are ignored, with no automatic retries or keybinding fallback.

Hide **Label** or the Stream Deck title when using an image with its own text.

![Telemetry Action configured for the Wave emote](assets/images/telemetry-action.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom icon example**, using the SC-K3 Wave image with **Label** hidden to avoid duplicating its text:

![Telemetry Action using the SC-K3 Wave image with its label hidden](assets/images/telemetry-action-face.png){ style="width:144px; max-width:100%; height:auto;" }

### Telemetry Toggle

Add `Telemetry Toggle` and select a toggle. It displays the reported state and requests the opposite state on press. Labels and state text can be hidden independently.

Unknown or transitioning states show `--`, even when state text is hidden. No request is sent until the state is known; after sending, the key waits for confirmation. Pressing while it waits shows an alert.

Both actions for the selected toggle must be available in the game. Unsupported selections stay saved but cannot execute. **Last action** in the Control Panel explains rejections such as an inactive input map, filtering, or rate limiting.

Rapid repeated presses may be ignored, especially after rate limiting. Requests are never automatically retried.

![Telemetry Toggle label, state text, and appearance settings](assets/images/telemetry-toggle.png){ style="width:420px; max-width:100%; height:auto;" }

**Key faces** for reported on, reported off, and unknown states, with **Instrument style** enabled:

![Exterior Lights telemetry toggle showing green On, muted Off, and amber unknown states](assets/images/telemetry-toggle-faces.png){ style="width:488px; max-width:100%; height:auto;" }

!!! warning "Game build support"
    Depending on the game version, telemetry or telemetry actions may be unavailable.

### Telemetry Stat

Add `Telemetry Stat` and select a reading. The value is always shown; hide the label to make more room. Missing values appear as `--`.

Choose readings from `Fields / ...` for automatic units, percentages, descriptive labels, and values such as ready weapon counts. Available readings and units depend on what the game supplies.

Readings become unavailable if telemetry freezes during active play; menus and loading do not count as a frozen stream. Tracked contract details also remain unavailable while updated details are pending.

The `Life` group shows the latest lifecycle event and its sequence number. These are kept across reconnects, but reset when you change channel or passphrase.

![Telemetry Stat reading and appearance settings](assets/images/telemetry-stat.png){ style="width:420px; max-width:100%; height:auto;" }

**Key faces** for vehicle health, heart rate, and an unavailable reading:

![Telemetry Stat examples showing 75 percent health, 90 BPM heart rate, and an amber unavailable reading](assets/images/telemetry-stat-faces.png){ style="width:488px; max-width:100%; height:auto;" }

### Key appearance

Telemetry keys use instrument panels by default: cyan for stats, green or muted for active or inactive toggles, and amber for unavailable readings. Progress bars require a real gauge maximum or known ratio. Disable **Instrument style** for a plain background.

Custom images, including separate toggle-state images, replace the instrument backgrounds. Change label and value fonts or visibility using Stream Deck's title settings.

### Field display and warnings

Selecting a `Fields / ...` entry exposes optional decimal places, a multiplier, unit, and number format. Leave entries empty for automatic formatting. **Compact key text** uses shorter formatting on keys; touch displays keep the fuller text.

Warning, danger, and critical thresholds are optional and expressed in **displayed units after the multiplier**, before compact notation. For example, a ratio displayed as a percentage can use low thresholds of 30, 20, and 10. Low thresholds must decrease in severity order; high thresholds must increase. Invalid threshold sets are ignored.

Stat accents and touch readouts change from cyan to yellow, orange, or red as severity increases. Warning colors can be disabled. Amber still means unavailable, never a real zero. Custom key images take precedence over generated colors.

Display and warning settings apply only to the selected field.

Example percentage display with user-defined low thresholds of 30, 20, and 10; these are not game-recommended limits:

![Field display formatting and warning thresholds](assets/images/telemetry-field-display.png){ style="width:420px; max-width:100%; height:auto;" }

With these example thresholds, health readings of 75%, 25%, 15%, and 5% produce the following key faces:

![Health key faces showing cyan normal, yellow warning, orange danger, and red critical accents with range-aware progress bars](assets/images/telemetry-warning-faces.png){ style="width:648px; max-width:100%; height:auto;" }

### Telemetry Dial (Stream Deck+)

Add `Telemetry Dial` to a dial. Each touch-display segment shows a reading, label, page indicator, and a progress bar when the reading has a known range.

1. Select a value and choose `Add selected field`. Repeat for up to 16 pages.
2. Use `Up`, `Down`, and `Remove` to arrange the pages.
3. Rotate to browse pages; navigation wraps at either end.
4. Press or tap to switch between the large readout and details. Long text and enum labels wrap to two lines, or three in details; excess text is truncated. Gauge details show current and maximum values.

Captions show field context or units, and indicate unavailable readings. Contract pages also show objective progress or contract status.

Without a page list, the selected value is shown; a new dial defaults to flight speed. The selected field's display settings also apply when that field is a page; other pages use automatic formatting.

The dial is **read-only by default**. With **Enable mapped game actions** selected, press for a mapped toggle or hold and rotate for a mapped cycle action. Unmapped presses still switch views; normal rotation browses pages, and tapping always switches views. Unknown states and unsupported actions cannot execute. Requests are never automatically retried.

![Telemetry Dial pages with mapped game actions disabled](assets/images/telemetry-dial.png){ style="width:420px; max-width:100%; height:auto;" }

**Dial example** in the default read-only mode:

![Telemetry Dial with a health touch readout and illustrated knob showing page navigation and push or tap to switch view](assets/images/telemetry-dial-device.png){ style="width:360px; max-width:100%; height:auto;" }

**Touch-display examples:** a numeric reading, a gauge, gauge details, wrapped text, a critical reading, and missing telemetry. The critical example uses the user-defined health thresholds above.

![Telemetry Dial screens showing speed, health gauge, current and maximum details, wrapped jurisdiction text, critical health, and unavailable telemetry](assets/images/telemetry-dial-displays.png){ style="width:656px; max-width:100%; height:auto;" }

## Control Panel Key

Use `Control Panel` for global plugin settings:

- Theme
- Preferred channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`, `TECH-PREVIEW`)
- Plugin Language (auto-detect or manual override)
- Telemetry connection, action availability, and saved passphrase controls
- Prefer telemetry for all Adaptive Keys (enabled by default)
- Custom installation paths (if auto-detection fails)
- Convert supported legacy profiles and open the plugin folder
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

The plugin automatically switches to the running game's channel when it recognizes the installation.
Keybindings and telemetry use that channel's settings and passphrase.
The running game takes priority over manual channel selection; manual selection is saved as the fallback for when the game exits.
If the installation cannot be identified or multiple channels are running, the active channel is left unchanged.

![Control Panel global settings, telemetry controls, and installation paths](assets/images/control-panel.png){ style="width:420px; max-width:100%; height:auto;" }

**Key preview:**

![Control Panel key](assets/images/control-panel-face.png){ style="width:144px; max-width:100%; height:auto;" }


!!! note "What Force Redetection & Factory Reset do"
    - **Force Redetection**: Re-runs the auto-detection of your Star Citizen installation path and keybindings. Use this if you moved your installation or changed keybindings in-game.
    - **Factory Reset**: Clears installation data, path overrides, theme, language, and channel preferences, then rebuilds keybindings. Telemetry preference returns to enabled. Saved passphrase overrides are kept; use **Clear override** to remove them.

!!! tip "Plugin language"
    The plugin UI supports English, German, French, and Spanish. By default it follows the detected language, but you can change it from the `Control Panel` if you want to use a different language.
