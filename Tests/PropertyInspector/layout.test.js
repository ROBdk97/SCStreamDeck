const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');

test('Control Panel provides localized privacy and private security guidance', () => {
  const plugin = path.join(__dirname, '..', '..', 'PluginCore');
  const html = fs.readFileSync(path.join(plugin, 'PropertyInspector', 'Keys', 'ControlPanel.html'), 'utf8');
  assert.match(html, /<details class="pi-section">\s*<summary data-i18n-text="PropertyInspector\.ControlPanel\.Privacy\.Title">/);
  assert.match(html, /PropertyInspector\.ControlPanel\.Privacy\.Help/);
  assert.match(html, /PropertyInspector\.ControlPanel\.Privacy\.Contact/);
  assert.match(html, /github\.com\/ROBdk97\/SCStreamDeck/);
  for (const locale of ['en', 'de', 'fr', 'es']) {
    const strings = JSON.parse(fs.readFileSync(path.join(plugin, locale + '.json'), 'utf8'));
    const privacy = strings.Localization.PropertyInspector.ControlPanel.Privacy;
    for (const key of ['Title', 'Help', 'Contact']) assert.ok(privacy[key], `${locale}: ${key}`);
    assert.match(privacy.Contact, /Report a vulnerability/);
  }
});

for (const page of ['Keys\\AdaptiveKey.html', 'Keys\\ToggleKey.html', 'Dials\\AdaptiveDial.html']) {
  test(`${page} places the sound picker last in the inspector`, () => {
    const html = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', ...page.split('\\')), 'utf8');
    assert.equal((html.match(/id="audioFilePicker"/g) || []).length, 1);
    assert.match(html, /id="audioFilePicker"><\/div>\s*<\/div>\s*<\/div>\s*<\/div>\s*<\/div>\s*<\/body>/);
  });
}

test('Adaptive Dial puts touch areas and touch strip text directly before sound', () => {
  const html = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'Dials', 'AdaptiveDial.html'), 'utf8');
  assert.match(html, /PropertyInspector\.Telemetry\.AdaptiveDisplay[\s\S]*PropertyInspector\.DialAction\.TouchZones[\s\S]*id="showTouchTextToggle"[\s\S]*id="audioFilePicker"/);
  assert.match(html, /id="touchRightClear"[\s\S]*?<\/details>\s*<div class="pi-section" id="touchTextSection">[\s\S]*?id="showTouchTextToggle"[\s\S]*?<\/div>\s*<\/div>\s*<div class="pi-section audio-file-section" id="dialSoundSection">/);
});

test('Adaptive Dial puts its three-mode selector between the overview and keybindings', () => {
  const html = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'Dials', 'AdaptiveDial.html'), 'utf8');
  assert.match(html, /class="pi-section pi-content-box pi-overview"[\s\S]*?<\/div>\s*<div class="pi-section">[\s\S]*?id="axisMode"[\s\S]*?value="buttons"[\s\S]*?value="axis"[\s\S]*?value="telemetry"[\s\S]*?<\/div>\s*<\/div>\s*<details class="pi-section" id="dialBindings">/);
  assert.equal((html.match(/id="axisMode"/g) || []).length, 1);
  assert.doesNotMatch(html, /id="telemetryDialMode"/);
});

test('Toggle Key places the reset duration inside Keybindings', () => {
  const html = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'Keys', 'ToggleKey.html'), 'utf8');
  const sections = html.match(/<details\b[\s\S]*?<\/details>/g) || [];
  const keybindings = sections.find(section => section.includes('PropertyInspector.Common.Overview.Bindings'));
  assert.ok(keybindings);
  assert.match(keybindings, /id="resetHoldSeconds"/);
  assert.equal((html.match(/id="resetHoldSeconds"/g) || []).length, 1);
});

test('Adaptive Key puts Telemetry display between Keybindings and Instrument style', () => {
  const html = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'Keys', 'AdaptiveKey.html'), 'utf8');
  assert.match(html, /<summary data-i18n-text="PropertyInspector\.Common\.Overview\.Bindings">[\s\S]*?<\/details>\s*<details class="pi-section">\s*<summary data-i18n-text="PropertyInspector\.Telemetry\.AdaptiveDisplay">[\s\S]*?id="telemetryDropdown"[\s\S]*?<\/details>\s*<details class="pi-section">\s*<summary data-i18n-text="PropertyInspector\.Telemetry\.InstrumentStyle">/);
  assert.equal((html.match(/id="telemetryDropdown"/g) || []).length, 1);
});

test('Toggle Key has a collapsible Telemetry section before Instrument style', () => {
  const html = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'Keys', 'ToggleKey.html'), 'utf8');
  const telemetry = html.match(/<details class="pi-section pi-toggle-options">[\s\S]*?<\/details>/)?.[0];
  assert.ok(telemetry);
  assert.match(telemetry, /<summary data-i18n-text="PropertyInspector\.ControlPanel\.Telemetry\.Title">/);
  for (const id of ['telemetryToggleDropdown', 'directTelemetryToggle', 'toggleTelemetryAppearance']) {
    assert.match(telemetry, new RegExp(`id="${id}"`));
    assert.equal((html.match(new RegExp(`id="${id}"`, 'g')) || []).length, 1);
  }
  assert.match(html, /<summary data-i18n-text="PropertyInspector\.Common\.Overview\.Bindings">[\s\S]*?<\/details>\s*<details class="pi-section pi-toggle-options">[\s\S]*?<\/details>\s*<details class="pi-section">\s*<summary data-i18n-text="PropertyInspector\.Telemetry\.InstrumentStyle">/);
});

for (const generated of [false, true]) {
  test(`${generated ? 'generated' : 'source'} binding rows can wrap long values`, () => {
    const css = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector',
      'css', ...(generated ? [] : ['src']), 'base.css'), 'utf8');
    assert.match(css, /\.pi-details__binding\s*\{[^}]*grid-template-columns:\s*minmax\(0,\s*min\(120px,\s*50%\)\)\s+minmax\(0,\s*1fr\)/);
    assert.match(css, /\.pi-details__binding\s*\{[^}]*max-height:\s*none/);
    assert.match(css, /\.pi-details__binding-value\s*\{[^}]*min-width:\s*0;[^}]*overflow-wrap:\s*anywhere/);
  });

  test(`${generated ? 'generated' : 'source'} inspector spacing hides empty status and page containers`, () => {
    const css = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector',
      'css', ...(generated ? [] : ['src']), 'base.css'), 'utf8');
    assert.match(css, /#agentReferenceMessage:empty,\s*#migrationMessage:empty,\s*#profileActionsMessage:empty,\s*#telemetryPages:empty\s*\{\s*display:\s*none\s*;?\s*\}/);
    assert.match(css, /details\.pi-section\[open\]\s*>\s*summary\s*\{\s*margin-bottom:\s*var\(--space-md\)/);
  });

  test(`${generated ? 'generated' : 'source'} theme menu expands without limiting other dropdowns`, () => {
    const css = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector',
      'css', ...(generated ? [] : ['src']), 'base.css'), 'utf8');
    assert.match(css, /\.pi-dropdown__menu\s*\{[^}]*max-height:\s*300px\s*;/);
    assert.match(css, /#themeDropdown\s+\.pi-dropdown__menu\s*\{[^}]*max-height:\s*none\s*(?:;|})/);
  });
}
