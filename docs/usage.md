# Usage

Screenshots show example settings and simulated telemetry status; they are not live game captures. Displayed keybindings are illustrative, not game defaults. New controls use a neutral placeholder image except Control Panel; add your own image or enable an instrument style.

!!! note "Example images"
    Some examples use optional **StarCitizen Kommand Kontrol Kit (SC-K3)** icons by **KVT Korp**, available separately on [Ko-fi](https://ko-fi.com/s/31ad64a606). This third-party artwork is not covered by the plugin's software license. Hide Stream Deck titles or labels when your chosen image already contains text.

!!! tip "Recommended companion resources"
    For more Star Citizen icon packs, color variants, and Stream Deck profiles, browse [KVT Korp's shop](https://ko-fi.com/kvtkorp/shop). Prebuilt profiles can target other plugins; check the creator's compatibility instructions before importing them.

Have a profile for an older plugin? See [Convert legacy profiles](update.md#convert-legacy-profiles).

## Example Stream Deck+ layout

An illustrated layout combining adaptive controls with sample readings.

![Illustrated Stream Deck+ with eight configured keys, four populated touch-display segments, and four rotary dials](assets/images/streamdeck-plus-example.png){ style="width:1080px; max-width:100%; height:auto;" }

Positions below are listed from left to right:

| Position | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| Top keys | Adaptive Key: Flight Ready | Toggle Key: lights on | Adaptive Key: direct Wave | Control Panel |
| Bottom keys | Toggle Key: lights on | Toggle Key: lights off | Adaptive Key: vehicle health | Adaptive Key: heart rate |
| Dials / touch display | Adaptive Dial: targeting | Telemetry mode: digital speed | Telemetry mode: speed gauge | Telemetry mode: heading compass |

The three right-hand Adaptive Dials use read-only telemetry mode in this example; the speed gauge uses an example raw range of 0–300. Rotate to browse pages; press or tap to switch views. The left dial uses the targeting assignments described below.

## Adaptive Key

Use `Adaptive Key` for bindings you want to trigger in Star Citizen.

Basic flow:

1. Drag `Adaptive Key` onto a Stream Deck key.
2. Click on it to open the Property Inspector.
3. Expand **Keybindings** and select the Star Citizen function you want.
4. (Optional) Select a sound file (.wav/.mp3) from your system.

Use the × button to clear this Stream Deck assignment without changing the game's bindings. The
inspector warns about unavailable or unsupported bindings; direct telemetry may still work.
The same button clears individual telemetry selections and searchable rule fields or actions;
it does not delete the rule or other settings.

**Prefer telemetry** is enabled by default in **Control Panel**. Adaptive Keys use telemetry for supported single-press actions and keybindings otherwise; held or timed bindings keep their activation modes.
**Execution** in each key's Property Inspector shows the selected route. Attempted telemetry requests are never repeated as keybindings. Select a **Direct telemetry action** to require telemetry instead of the configured function.

To display a live value without replacing the key, open **Telemetry display**, enable it, and select a value. The existing function and sound remain unchanged. The optional instrument image is off by default. Stream Deck's custom titles and images take precedence over plugin-generated text and images.

**Conditional rules** can replace the generated title when all or any configured conditions match. Rules are checked from top to bottom; the first match wins. Comparisons use raw field values (for gauges, the current value); unavailable fields never match. Use **Insert value in title** to include formatted field values. A rule can choose the theme's normal, warning, danger, or critical instrument accent; automatic uses the field's own severity. Unavailable readings retain their unavailable appearance.

For example, the following rule shows `HEALTH LOW` with the warning accent when vehicle health is below the raw value `0.3` (30%). Enable instrument style to see the accent. This threshold is illustrative, not a game recommendation.

![Conditional rule example with vehicle health below 0.3, a HEALTH LOW title and warning accent](assets/images/conditional-rule-example.png){ style="width:420px; max-width:100%; height:auto;" }

Rules can optionally blink the generated title and show a selected PNG or JPEG image. Newly selected images are resized to fit a key and embedded in the action settings, so they travel with exported profiles. Existing image paths remain supported but are not portable; select the image again to embed it. The Stream Deck icon catalog is not directly accessible from the rule picker; choose an image file available on your computer. Without a valid rule image, the configured appearance remains in place. Custom Stream Deck titles take precedence over generated titles.

Each rule can optionally select a local .wav or .mp3 **Entry sound** (none by default). If the file picker cannot provide the path, enter it manually. Entry sounds and click sounds are referenced by local path rather than embedded; they must also be available at that path on another computer. An entry sound plays once when that rule becomes the first matching rule, not on subsequent updates while it remains active. A different first match or no match followed by a match constitutes a new entry. The current match is established silently when the key starts or rules are changed or enabled; reconnecting telemetry can cause a new entry. Very brief transitions may be missed when telemetry updates are coalesced. Missing or unreadable files are skipped, and an already playing sound can finish after the key disappears. Rule sounds are separate from the key's click sound and do not change keyboard, mouse, or telemetry actions. Up to 32 rules with 8 conditions each can be configured.

Each rule can also optionally select a **Press action**. With no per-rule selection, the Adaptive Key keeps using its configured function or direct telemetry action. A keyboard/mouse function always uses its binding, regardless of the telemetry preference; a direct telemetry action sends one telemetry request and never falls back to keyboard input. A held key is released through the function selected when it was pressed.

An optional **Action sequence** replaces the rule's single press action. Add up to eight keyboard/mouse functions or direct telemetry actions, with an optional delay of 0–2000 ms before each step. Steps run once in order and stop on failure; keyboard/mouse steps are single presses rather than held inputs. A new press cannot start while a sequence is running.

![Adaptive Key overview with example execution, reading, rules and instrument style](assets/images/adaptive-key.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom icon example**, using the SC-K3 Flight Ready image with the Stream Deck title hidden:

![Adaptive Key using the SC-K3 Flight Ready icon](assets/images/adaptive-key-face.png){ style="width:144px; max-width:100%; height:auto;" }

## Adaptive Dial *(Stream Deck+)*

Use `Adaptive Dial` on a **Stream Deck+** device to map Star Citizen functions to the physical dial.

In **Functions** mode, each dial slot is independent:

| Slot | Trigger | Behaviour |
|---|---|---|
| **Rotate Left** | Turn dial counter-clockwise | Executes the assigned function once per tick |
| **Rotate Right** | Turn dial clockwise | Executes the assigned function once per tick |
| **Push** | Press the dial down / release | Executes the assigned function using its activation mode (e.g., Tap vs Hold) |

Basic flow:

1. Drag `Adaptive Dial` onto a dial slot on your Stream Deck+.
2. Click on it to open the Property Inspector.
3. Choose **Dial mode → Functions**, expand **Keybindings**, and select a Star Citizen function for each slot you want to use (slots left empty are ignored).
4. (Optional) Select a sound file (.wav/.mp3) to play on dial press.

For mouse-axis bindings, choose **Dial mode → Mouse axis**, then select a game function with a
mouse-axis or wheel-step binding, optionally combined with keyboard keys. Set sensitivity from 1× to 5× and optionally reverse its direction. Rotation sends
relative mouse movement for X/Y or mouse-wheel input for Z/wheel; it does not create joystick,
gamepad, or vJoy axes. Other game functions bound to the same input can also respond. The selected
binding is checked against the current extracted bindings before each rotation, so a removed or replaced
binding will not be sent. For a wheel-step binding, rotating in the opposite direction sends the opposite wheel step while holding the same keys; this can trigger a different game function. Inactive defaults and unsupported combinations are shown but cannot be selected.
Different game functions can share the same binding and remain separate options. Existing left/right assignments remain saved when switching modes.

Push, independent touch areas, sound, and the optional single-value telemetry display work in
either rotation mode. Full telemetry dial mode takes precedence over both rotation modes.

The following examples use illustrative bindings and telemetry fields:

??? example "Functions: keybindings and one telemetry value"
    Rotate left or right to execute the selected functions; push executes its own function. The selected speed value is displayed independently. Touch left and right inherit the rotation bindings; touch middle has an optional override.

    ![Functions mode with rotation and push bindings and a speed telemetry display](assets/images/adaptive-dial.png){ style="width:420px; max-width:100%; height:auto;" }

??? example "Mouse axis: wheel step and one telemetry value"
    Rotation sends the selected speed limiter wheel step with Alt held; push executes the selected function, and speed remains visible. Sensitivity and direction apply to the wheel steps.

    ![Mouse-axis mode with sensitivity, a push binding and a speed telemetry display](assets/images/adaptive-dial-axis.png){ style="width:420px; max-width:100%; height:auto;" }

??? example "Telemetry dial: navigate reading pages"
    Rotation browses the speed and health pages; push and touch switch views. Mapped game actions are disabled in this example.

    ![Telemetry dial mode with speed and health pages and mapped actions disabled](assets/images/adaptive-dial-telemetry.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom icon example**, using the SC-K3 hostile-target cycling image and the title `Targeting`:

![Adaptive Dial with an SC-K3 hostile-target icon, previous and next target rotation, and nearest target on push or tap](assets/images/adaptive-dial-device.png){ style="width:360px; max-width:100%; height:auto;" }

**Touch Strip Text → Show** adds a caption below the icon. It uses your custom Stream Deck title, or `Adaptive Dial` when no title is set. Disabling it leaves a larger icon:

![Adaptive Dial touch display with an SC-K3 targeting icon, with the Targeting caption enabled and disabled](assets/images/adaptive-dial-displays.png){ style="width:440px; max-width:100%; height:auto;" }

Alternatively, enable **Telemetry display** to show a live value. This keeps the dial's existing rotation, press, touch and sound assignments. The classic design uses the caption layout; other cockpit designs use the full touch segment.

Enable **Independent touch areas** to divide the dial's touch area into left, middle and right thirds. In **Functions** mode, these use the rotate-left, push and rotate-right bindings respectively. Select an optional touch override to replace one area's binding; clearing the override restores the corresponding dial binding. If that binding is empty, the area does nothing. In **Mouse axis** mode, empty touch areas remain inactive and only explicit touch assignments run. Each tap sends one keyboard or mouse press and release. When independent areas are disabled, tapping uses the dial's push function.

For the full telemetry readout, choose **Dial mode → Telemetry dial** below the settings overview. Rotation browses configured pages; pressing or tapping switches views, with optional mapped telemetry actions. This mode replaces the dial bindings; choosing **Functions** or **Mouse axis** restores them.

The **Cockpit display** selects the classic layout, a digital frame, horizontal or vertical bar, gauge arc, or compass strip. It works both with a single telemetry display and in telemetry dial mode; the former keeps the normal dial bindings. Progress is shown only when the reading has a known range. The compass uses the flight heading field; other readings retain their ordinary value or text. In dial mode the design applies to all pages; existing dials retain the classic layout.

For a numeric field without a known range, set both **Dial scale minimum** and **Dial scale maximum** in the field settings. They use raw values before any display multiplier, apply only to that selected field, and do not alter the displayed value or warning thresholds. An incomplete or inverted range is ignored.

![Six cockpit display designs with simulated speed, health, and heading readings](assets/images/cockpit-dial-styles.png){ style="width:680px; max-width:100%; height:auto;" }

!!! tip "Rotation step size"
    In binding mode, the configured function is executed once per reported tick within each rotation event. Separate events can overlap, so fast spins do not guarantee that the game registers every press.

## Toggle Key

Use `Toggle Key` for bindings that have two states (e.g., landing gear up/down).
It can track the state locally or synchronize with telemetry.

Basic flow:

1. Drag `Toggle Key` onto a Stream Deck button.
2. Click on it to open the Property Inspector.
3. Expand **Keybindings** and select the Star Citizen function you want.
4. (Optional) Select the matching telemetry state to synchronize the key with the game. Choose `None` to use the local state instead.
5. (Optional) Under **Keybindings**, set a Reset threshold (from 0.2 to 10 seconds, default is 1). Without telemetry, holding for this duration flips the displayed state without sending the binding. With telemetry selected, the hold is suppressed without changing either state.
6. (Optional) Select a Sound file (.wav/.mp3) from your system.

Telemetry must be enabled as described below to synchronize the state with the game. With `None` selected, the key uses its local state without telemetry. Unless direct telemetry is enabled, a short press executes the selected keyboard or mouse binding; it does not send a telemetry action. If a selected telemetry state is unavailable, the key retains its last displayed state until a new value arrives.

Optionally enable **Use direct telemetry action** to send the selected telemetry toggle instead of the binding. Unknown state or a failed request shows an alert, with no keyboard fallback. Label, state text and instrument appearance can be configured independently. Instrument appearance is off by default for existing Toggle Keys to preserve their images.

![Toggle Key with telemetry state synchronization](assets/images/toggle-key.png){ style="width:420px; max-width:100%; height:auto;" }

**Custom state examples**, with the SC-K3 Light On and Light Off images. Assign separate images to each state in Stream Deck to distinguish them.

![Toggle Key using SC-K3 Light On and Light Off images](assets/images/toggle-key-face.png){ style="width:328px; max-width:100%; height:auto;" }

## Telemetry

Telemetry provides live readings and supported game actions. **Prefer telemetry** affects only Adaptive Keys, not dedicated telemetry controls.

### Setup

1. Enable the game's telemetry service using the [telemetry setup guide](https://github.com/ROBdk97/star-citizen-local-telemetry/blob/main/docs/setup.md).
2. Add **Control Panel**. The plugin follows the running game's channel; your manual selection is used when the game is closed.
3. Check connection, passphrase, and action status. The passphrase is read from the channel's game profile. To override it, enter a value in the masked field and choose **Save Passphrase**.

**Binding status** shows the channel, the last extraction time and whether a user binding file was
found during that extraction. Finding the file does not confirm that its overrides were applied.

![Control Panel telemetry status and passphrase input](assets/images/telemetry-setup.png){ style="width:420px; max-width:100%; height:auto;" }

Overrides are encrypted for the current Windows user and stored outside the plugin installation, separately for each channel. **Clear override** restores the passphrase from that channel's game profile. Passphrases must contain 1-128 printable ASCII characters; surrounding whitespace is trimmed. Saved passphrases are not displayed in the input field.

Readings can work even when game actions are unavailable. An available action may still be blocked by the current game context.

Automatic reconnection pauses after authentication fails. Correct the passphrase in the game's profile and choose **Retry now**, or save a manual override. See [Troubleshooting](troubleshooting.md#telemetry-is-unavailable-or-a-toggle-does-nothing) if the connection or readings do not recover.

### Direct telemetry action

On an `Adaptive Key`, select a **Direct telemetry action**, such as **Player Emotes / Wave**. Each press sends one request without a keybinding or held input, overriding the configured function. Clear the selection to restore that function. The searchable picker marks unavailable entries and keeps saved selections.

The session must be connected, authenticated, and not frozen. The game must support the action and allow it in the current context. Failures show an alert; see **Last action** in the Control Panel. Repeated presses while a request is pending are ignored, with no automatic retries or keybinding fallback.

Hide **Label** or the Stream Deck title when using an image with its own text.

**Custom icon example**, using the SC-K3 Wave image with **Label** hidden to avoid duplicating its text:

![Adaptive Key using the SC-K3 Wave image with its direct-action label hidden](assets/images/telemetry-action-face.png){ style="width:144px; max-width:100%; height:auto;" }

### Direct telemetry toggle

Add a `Toggle Key`, select a **Telemetry state**, and enable **Use direct telemetry action**. It displays the reported state and requests the opposite state on press. Labels and state text can be hidden independently.

Unknown or transitioning states show `--`, even when state text is hidden. No request is sent until the state is known; after sending, the key waits for confirmation. Pressing while it waits shows an alert.

Both actions for the selected toggle must be available in the game. Unsupported selections stay saved but cannot execute. **Last action** in the Control Panel explains rejections such as an inactive input map, filtering, or rate limiting.

Rapid repeated presses may be ignored, especially after rate limiting. Requests are never automatically retried.

**Key faces** for reported on, reported off, and unknown states, with **Instrument style** enabled:

![Exterior Lights telemetry toggle showing green On, muted Off, and amber unknown states](assets/images/telemetry-toggle-faces.png){ style="width:488px; max-width:100%; height:auto;" }

!!! warning "Game build support"
    Depending on the game version, telemetry or telemetry actions may be unavailable.

### Telemetry readings

Enable **Telemetry display** on an `Adaptive Key` and select a reading. The value is always shown; hide the label to make more room. Missing values appear as `--`.

Choose readings from `Fields / ...` for automatic units, percentages, descriptive labels, and values such as ready weapon counts. Available readings and units depend on what the game supplies.

The plugin reads the telemetry schema from the active game channel before connecting. New fields can appear with generic formatting; known fields keep their existing display settings and action mappings. If the installed schema cannot be read, the bundled schema is used instead. Runtime schemas support additive field changes, but cannot ensure compatibility with changes to the service, authentication, or the meaning of existing fields.

Readings become unavailable if telemetry freezes during active play; menus and loading do not count as a frozen stream. Tracked contract details also remain unavailable while updated details are pending.

The `Life` group shows the latest lifecycle event and its sequence number. These are kept across reconnects, but reset when you change channel or passphrase.

**Key faces** for vehicle health, heart rate, and an unavailable reading:

![Telemetry reading examples showing 75 percent health, 90 BPM heart rate, and an amber unavailable reading](assets/images/telemetry-stat-faces.png){ style="width:488px; max-width:100%; height:auto;" }

### Key appearance

Existing telemetry keys use instrument panels by default. Adaptive and Toggle Keys can optionally use an **Instrument style** even without telemetry; it is off by default. Choose automatic, panel, digital, bar or gauge. Bars and gauges show progress only for a real gauge maximum or known ratio; without one they do not invent a value. Toggle Keys show their local visual state, which may not match the game unless synchronized with telemetry. Available readings and toggles use the selected theme accent; unavailable readings use amber.

![Five key instrument designs with a simulated health reading](assets/images/instrument-key-styles.png){ style="width:820px; max-width:100%; height:auto;" }

Custom images, including separate toggle-state images, replace the instrument backgrounds. Change label and value fonts or visibility using Stream Deck's title settings.

### Field display and warnings

Selecting a `Fields / ...` entry exposes optional decimal places, a multiplier, unit, and number format. Leave entries empty for automatic formatting. **Compact key text** uses shorter formatting on keys; touch displays keep the fuller text.

Warning, danger, and critical thresholds are optional and expressed in **displayed units after the multiplier**, before compact notation. For example, a ratio displayed as a percentage can use low thresholds of 30, 20, and 10. Low thresholds must decrease in severity order; high thresholds must increase. Invalid threshold sets are ignored.

Stat accents and touch readouts change from the theme accent to yellow, orange, or red as severity increases. Warning colors can be disabled. Amber still means unavailable, never a real zero. Custom key images take precedence over generated colors.

Display and warning settings apply only to the selected field.

For example, user-defined low thresholds of 30, 20, and 10 produce these key faces for health readings of 75%, 25%, 15%, and 5%. These are not game-recommended limits:

![Health key faces showing cyan normal, yellow warning, orange danger, and red critical accents with range-aware progress bars](assets/images/telemetry-warning-faces.png){ style="width:648px; max-width:100%; height:auto;" }

### Telemetry dial mode (Stream Deck+)

Add an `Adaptive Dial`, choose **Dial mode → Telemetry dial** below the settings overview, and open **Telemetry display**. Each touch-display segment shows a reading, label, page indicator, and, for compatible designs, progress when the reading has a known range.

1. Select a value and choose `Add selected field`. Repeat for up to 16 pages.
2. Use `Up`, `Down`, and `Remove` to arrange the pages.
3. Rotate to browse pages; navigation wraps at either end.
4. Press or tap to switch between the large readout and details. Long text and enum labels wrap to two lines, or three in details; excess text is truncated. Gauge details show current and maximum values.

Captions show field context or units, and indicate unavailable readings. Contract pages also show objective progress or contract status.

Without a page list, the selected value is shown; a new dial defaults to flight speed. The selected field's display settings also apply when that field is a page; other pages use automatic formatting.

The dial is **read-only by default**. With **Enable mapped game actions** selected, press for a mapped toggle or hold and rotate for a mapped cycle action. Unmapped presses still switch views; normal rotation browses pages, and tapping always switches views. Unknown states and unsupported actions cannot execute. Requests are never automatically retried.

**Dial example** in the default read-only mode:

![Adaptive Dial in telemetry mode with a health readout and illustrated knob showing page navigation and push or tap to switch view](assets/images/telemetry-dial-device.png){ style="width:360px; max-width:100%; height:auto;" }

**Touch-display examples:** a numeric reading, a gauge, gauge details, wrapped text, a critical reading, and missing telemetry. The critical example uses the user-defined health thresholds above.

![Telemetry dial mode screens showing speed, health gauge, current and maximum details, wrapped jurisdiction text, critical health, and unavailable telemetry](assets/images/telemetry-dial-displays.png){ style="width:656px; max-width:100%; height:auto;" }

## Control Panel Key

Use `Control Panel` for global plugin settings:

- Theme
- Preferred channel (`LIVE`, `HOTFIX`, `PTU`, `EPTU`, `TECH-PREVIEW`)
- Plugin Language (auto-detect or manual override)
- Telemetry connection, action availability, and saved passphrase controls
- Prefer telemetry for all Adaptive Keys (enabled by default)
- Custom installation paths (if auto-detection fails)
- Convert supported legacy profiles, update supported telemetry actions, and open the plugin folder
- Export a profile-reference inventory
- Force Redetection
- Factory reset

### Profile-reference export

In **Control Panel**, choose **Export profile reference** to create a Markdown inventory for automation or profile-review tools.

- Choose a destination in the save dialog. The Control Panel shows the resulting path.
- It contains the selected channel and export time, grouped game function IDs and descriptions, telemetry value IDs, telemetry toggle IDs and actions, and profile/action identifiers. Base action settings are generated from the current models; extension-data settings and mode interactions are documented separately. It is an inventory for understanding possible assignments, not instructions or a profile backup.
- Personal keyboard and mouse bindings are not exported. For a Dial mouse-axis assignment, select the binding in the inspector rather than constructing its ID from the reference.
- Labels and descriptions come from game data and should not be treated as instructions.
- Telemetry action availability is checked only when the game is connected and its action list is available. Other values come from the active runtime schema or bundled catalog. `"Unknown"` availability, unsupported actions and current game-context restrictions do not guarantee that an action can execute.
- The export does not modify Stream Deck profiles or game settings.
- Before sharing any export, profile, screenshot, log, or telemetry capture, review it for sensitive information. Do not share passphrases or credentials. See [Privacy and security](privacy.md).

### Where settings apply

| Scope | Settings |
|---|---|
| Plugin-wide | Theme, UI language, preferred channel, and **Prefer telemetry** |
| Per game channel | Installation path and encrypted passphrase overrides |
| Per control | Functions, readings, dial pages, display options, and click sound |

Set **Prefer telemetry** once, not on individual keys. It affects Adaptive Keys only.
Adaptive Dials and Toggle Keys use their configured bindings unless their optional telemetry action mode is enabled.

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

## Older telemetry controls

Telemetry Stat, Action, Toggle, and Dial were previously separate controls. Their functions are available in Adaptive Key, Toggle Key, and Adaptive Dial, as described above. Existing instances remain supported in profiles but are hidden from the action list.

To replace supported instances in your profiles, use **Update profile actions** in Control Panel. Selected fields or actions, display settings, custom images, and titles are retained for supported conversions. Unsupported entries and entries missing required settings are skipped and remain unchanged; a Stat or Dial with empty settings can still be converted. Back up your profiles first and check the updated controls afterward; see [Update profile actions](update.md#update-profile-actions) for details.
