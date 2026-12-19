const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function createControlPanel(generated) {
    const elements = new Map();
    const dropdowns = new Map();
    const sent = [];
    const document = {
      getElementById(id) {
        if (!elements.has(id)) elements.set(id, {
          textContent: '', value: '', disabled: false, style: {},
          addEventListener(event, callback) { this[event] = callback; }
        });
        return elements.get(id);
      }
    };
    let receive;
    const SCPI = {
      util: {onDocumentReady: callback => callback()},
      bus: {on: callback => { receive = callback; }, send: (event, payload) => sent.push({event, payload}), sendOnce() {}},
      ui: {dropdown: {initDropdown(options) {
        dropdowns.set(options.rootId, options);
        return {setItems() {}, setSelectedValue() {}, setLoading() {}};
      }}},
      i18n: {t: (_, fallback) => fallback}
    };
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? ['pi-control-panel.js'] : ['src', 'pi-control-panel.js']));
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
      SCPI, document, setInterval() {}, setTimeout, clearTimeout
    });
    return {elements, dropdowns, sent, receive: payload => receive(payload)};
}

for (const generated of [false, true]) {
  test(`${generated ? 'generated' : 'source'} telemetry preference is global and editable without a connected game`, () => {
    const {elements, receive, sent} = createControlPanel(generated);
    const preference = elements.get('preferTelemetry');
    assert.equal(preference.disabled, true);
    assert.equal(preference.checked, true);
    receive({telemetryStatus: {channel: 'Live', connection: 'Disconnected', preferTelemetry: false}});
    assert.equal(preference.disabled, false);
    assert.equal(preference.checked, false);
    assert.equal(sent.some(message => message.event === 'setPreferTelemetry'), false);
    preference.checked = true;
    preference.change();
    assert.equal(sent.at(-1).event, 'setPreferTelemetry');
    assert.equal(sent.at(-1).payload.enabled, true);
    receive({telemetryStatus: {channel: 'Ptu', connection: 'Connected', preferTelemetry: true}});
    assert.equal(preference.checked, true);
    preference.checked = false;
    preference.change();
    assert.equal(sent.at(-1).payload.enabled, false);
  });

  test(`${generated ? 'generated' : 'source'} hides empty messages and gates retry by connection state`, () => {
    const {elements, receive, sent} = createControlPanel(generated);
    assert.equal(elements.get('telemetryMessageSection').style.display, 'none');
    const retry = elements.get('telemetryRetryBtn');
    receive({telemetryStatus: {channel: 'Live', connection: 'Disconnected'}});
    assert.equal(retry.disabled, false);
    retry.click();
    assert.equal(sent.at(-1).event, 'retryTelemetry');
    assert.equal(sent.at(-1).payload.channel, 'Live');
    receive({telemetryStatus: {channel: 'Live', connection: 'AuthenticationFailed'}});
    assert.equal(retry.disabled, false);
    assert.equal(elements.get('telemetryMessageSection').style.display, '');
    receive({telemetryStatus: {channel: 'Live', connection: 'Connected'}});
    assert.equal(elements.get('telemetryMessageSection').style.display, 'none');
    assert.equal(retry.disabled, true);
  });

  test(`${generated ? 'generated' : 'source'} control panel displays telemetry and action status`, () => {
    const {elements, receive} = createControlPanel(generated);
    receive({telemetryStatus: {channel: 'Live', connection: 'Connected', actionsAvailable: true, passphraseConfigured: true}});
    assert.equal(elements.get('telemetryConnection').textContent, 'Connected');
    assert.equal(elements.get('telemetryActions').textContent, 'Available');
    assert.equal(elements.get('telemetryPassphrase').textContent, 'Configured');
    receive({telemetryStatus: {channel: 'Live', connection: 'Connected', passphraseConfigured: true, passphraseSource: 'GameProfile'}});
    assert.equal(elements.get('telemetryPassphrase').textContent, 'Game profile');
    receive({telemetryStatus: {channel: 'Live', connection: 'Connected', passphraseConfigured: true, passphraseSource: 'Manual'}});
    assert.equal(elements.get('telemetryPassphrase').textContent, 'Manual override');
    receive({telemetryStatus: {connection: 'Connected', actionsAvailable: false}});
    assert.equal(elements.get('telemetryActions').textContent, 'Unavailable');
    receive({telemetryStatus: {connection: 'Disconnected', actionsAvailable: null}});
    assert.equal(elements.get('telemetryConnection').textContent, 'Disconnected');
    assert.equal(elements.get('telemetryActions').textContent, 'Unknown');
  });

  test(`${generated ? 'generated' : 'source'} saves and clears only the displayed channel`, () => {
    const {elements, dropdowns, sent, receive} = createControlPanel(generated);
    const input = elements.get('telemetryPassphraseInput');
    const save = elements.get('telemetrySavePassphraseBtn');
    const clear = elements.get('telemetryClearPassphraseBtn');
    assert.equal(save.disabled, true);
    save.click();
    assert.equal(sent.some(message => message.event === 'setTelemetryPassphrase'), false);

    receive({telemetryStatus: {channel: 'Live', passphraseConfigured: true}});
    input.value = 'live-passphrase';
    save.click();
    assert.equal(sent.at(-1).payload.channel, 'Live');
    assert.equal(sent.at(-1).payload.passphrase, 'live-passphrase');

    dropdowns.get('channelDropdown').onSelect({value: 'Ptu'});
    assert.equal(input.value, '');
    assert.equal(save.disabled, true);
    receive({telemetryStatus: {channel: 'Live', passphraseConfigured: true}});
    assert.equal(save.disabled, true);

    receive({controlPanelLoaded: true, controlPanel: {currentChannel: 'Ptu'}});
    assert.equal(save.disabled, true);
    receive({telemetryStatus: {channel: 'Ptu', passphraseConfigured: false}});
    assert.equal(save.disabled, false);
    input.value = 'ptu-passphrase';
    save.click();
    assert.equal(sent.at(-1).payload.channel, 'Ptu');
    assert.equal(sent.at(-1).payload.passphrase, 'ptu-passphrase');

    clear.click();
    assert.equal(sent.at(-1).payload.channel, 'Ptu');
    assert.equal(sent.at(-1).payload.passphrase, '');
    assert.equal(input.value, '');
    receive({
      telemetryStatus: {channel: 'Ptu', passphraseConfigured: false},
      telemetryOperation: {channel: 'Live', success: true, passphraseConfigured: true}
    });
    assert.equal(elements.get('telemetryMessage').textContent, '');
  });

  test(`${generated ? 'generated' : 'source'} explains authentication, frozen streams and rejected actions`, () => {
    const {elements, receive} = createControlPanel(generated);
    receive({telemetryStatus: {channel: 'Live', connection: 'AuthenticationFailed', passphraseConfigured: true}});
    assert.match(elements.get('telemetryConnection').textContent, /Authentication failed/);
    assert.match(elements.get('telemetryMessage').textContent, /manual override/);

    receive({telemetryStatus: {channel: 'Live', connection: 'Stale'}});
    assert.equal(elements.get('telemetryConnection').textContent, 'Telemetry frozen');

    receive({telemetryStatus: {channel: 'Live', connection: 'Connected', lastActionStatus: 'MapInactive'}});
    assert.equal(elements.get('telemetryLastAction').textContent, 'Unavailable in the current game context');
    receive({telemetryStatus: {channel: 'Live', connection: 'Connected', lastActionStatus: 'RateLimited'}});
    assert.match(elements.get('telemetryLastAction').textContent, /wait before pressing again/);
    receive({
      telemetryStatus: {channel: 'Live', connection: 'AuthenticationFailed'},
      telemetryOperation: {channel: 'Live', success: false, error: 'InvalidPassphrase'}
    });
    assert.match(elements.get('telemetryMessage').textContent, /128 printable ASCII/);
  });
}
