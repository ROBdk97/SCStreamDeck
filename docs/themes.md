# Themes

Themes affect the Property Inspector and generated key and dial instrument accents. Custom images are not recolored.

See also:

- [Theme Gallery](themegallery.md)
- [Usage](usage.md#control-panel-key)

## Pick a Theme

1. Add `Control Panel` to any key.
2. Open the Property Inspector.
3. Choose a theme from the **Theme** dropdown.

![Example theme dropdown](assets/images/theme-dropdown.png){ style="width:420px; max-width:100%; height:auto;" }

## Create a Custom Theme

You can create your own theme by copying `_theme-template.css` and changing a few color values.

Template file location:

`%APPDATA%\Elgato\StreamDeck\Plugins\com.robdk97.scstreamdeck.sdPlugin\PropertyInspector\css\themes\`

You will find RGB color values defined as:

```css
:root {
    /* Copy this file and change the RGB triplets below.
       Name the new file according to your theme, e.g., "my-theme.css".
       Plugin will automatically convert the name to "My Theme" in the UI.
       All component styles consume derived --color-* tokens from base.css. */

    /* Accent */
    --theme-accent-rgb: 212, 175, 55;
    --theme-accent-hi-rgb: 255, 215, 0;

    /* Optional instrument status colors; otherwise derived from the accent */
    --instrument-warning-rgb: 248, 222, 133;
    --instrument-danger-rgb: 255, 153, 89;
    --instrument-critical-rgb: 255, 92, 104;

    /* Surfaces */
    --theme-surface-0-rgb: 18, 18, 18;
    --theme-surface-1-rgb: 15, 15, 15;
    --theme-surface-2-rgb: 33, 33, 33;

    /* Borders */
    --theme-border-rgb: 42, 42, 42;

    /* Optional text colors */
    --color-text-primary: rgba(245, 252, 255, 1);
    --color-text-secondary: rgba(var(--theme-accent-hi-rgb), 0.95);
    --color-text-tertiary: rgba(150, 185, 200, 0.75);
}
```

### Steps

1. Copy the contents of `_theme-template.css` to a new file, for example `my-theme.css`.
2. Change the RGB values in the new file.
    - You can use [https://rgbcolorpicker.com/](https://rgbcolorpicker.com/) if you need help picking colors.
3. Save the new file in the `themes` folder.
4. Restart Stream Deck.
5. Open `Control Panel` and select the new theme.

Instrument colors use RGB triplets declared directly in the theme file. Warning, danger, and critical accents can be set independently as shown; if omitted, they are derived from the theme accent. Unavailable readings retain their unavailable appearance.

!!! note "Theme Name"
    The dropdown name is generated from the filename. Example: `my-theme.css` shows up as `My Theme`.
