const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

function createControlPanel(generated, confirm = () => true, translations = {}) {
    const elements = new Map();
    const dropdowns = new Map();
    const sent = [];
    const translationCalls = [];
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
      i18n: {t: (key, fallback, values = {}) => {
        translationCalls.push(key);
        return translations[key] ?? fallback.replace(/\{(\w+)\}/g, (_, name) => values[name] ?? '');
      }}
    };
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? ['pi-control-panel.js'] : ['src', 'pi-control-panel.js']));
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
      SCPI, document, confirm, setInterval() {}, setTimeout, clearTimeout
    });
    return {elements, dropdowns, sent, translationCalls, receive: payload => receive(payload)};
}

for (const generated of [false, true]) {
  test(`${generated ? 'generated' : 'source'} binding status reports file presence without profile information`, () => {
    const {elements, receive} = createControlPanel(generated);
    receive({controlPanelLoaded: true, controlPanel: {
      currentChannel: 'Ptu',
      bindingStatus: {refreshedAt: '2026-01-23T12:00:00Z', actionMapsFound: true}
    }});
    assert.equal(elements.get('bindingStatusChannel').textContent, 'PTU');
    assert.equal(elements.get('bindingStatusFile').textContent, 'Found at extraction');
    assert.notEqual(elements.get('bindingStatusRefreshed').textContent, '--');
    receive({controlPanelLoaded: true, controlPanel: {
      currentChannel: 'Live', bindingStatus: {refreshedAt: '', actionMapsFound: false}
    }});
    assert.equal(elements.get('bindingStatusFile').textContent, 'Not found at extraction');
    assert.equal(elements.get('bindingStatusRefreshed').textContent, '--');
  });

  test(`${generated ? 'generated' : 'source'} exports a reference and shows success or failure`, () => {
    const {elements, receive, sent} = createControlPanel(generated);
    const button = elements.get('exportAgentReferenceBtn');
    button.click();
    assert.equal(button.disabled, true);
    assert.equal(sent.at(-1).event, 'exportAgentReference');
    receive({agentReferenceExport: {cancelled: true}});
    assert.equal(button.disabled, false);
    assert.equal(elements.get('agentReferenceMessage').textContent, '');
    button.click();
    receive({agentReferenceExport: {success: true, path: 'C:\\Documents\\reference.md'}});
    assert.equal(button.disabled, false);
    assert.match(elements.get('agentReferenceMessage').textContent, /reference\.md/);
    button.click();
    receive({agentReferenceExport: {success: false}});
    assert.equal(button.disabled, false);
    assert.match(elements.get('agentReferenceMessage').textContent, /failed/i);
  });

  test(`${generated ? 'generated' : 'source'} scans profiles and asks before launching conversion`, () => {
    let confirmedMessage = '';
    const {elements, receive, sent} = createControlPanel(generated, message => {
      confirmedMessage = message;
      return true;
    });
    const button = elements.get('migrateProfilesBtn');
    button.click();
    assert.equal(button.disabled, true);
    assert.equal(sent.at(-1).event, 'scanLegacyProfiles');
    receive({migrationStatus: {phase: 'scanned', count: 2, skipped: 3}});
    assert.match(confirmedMessage, /profiles/);
    assert.match(confirmedMessage, /right-click each profile > Export/);
    assert.match(confirmedMessage, /Double-click an exported file/);
    assert.match(confirmedMessage, /one press per rotation tick instead of holding the key/);
    assert.match(confirmedMessage, /Long touches also trigger the short-touch assignment/);
    assert.match(confirmedMessage, /custom delays or no touch assignment remain unchanged/);
    assert.match(confirmedMessage, /3 unsupported/);
    assert.equal(sent.at(-1).event, 'migrateLegacyProfiles');
    assert.equal(sent.at(-1).payload.locale, 'en');
    assert.equal(button.disabled, true);
    receive({migrationStatus: {phase: 'started'}});
    assert.equal(button.disabled, false);
    elements.get('openPluginFolderBtn').click();
    assert.equal(sent.at(-1).event, 'openPluginFolder');
  });

  test(`${generated ? 'generated' : 'source'} explicitly confirms profile action updates`, () => {
    let message = '';
    const {elements, receive, sent} = createControlPanel(generated, value => {
      message = value;
      return true;
    });
    elements.get('updateProfileActionsBtn').click();
    assert.equal(sent.at(-1).event, 'scanProfileActions');
    assert.equal(elements.get('migrateProfilesBtn').disabled, true);
    receive({migrationStatus: {phase: 'scanned', kind: 'profileActions', count: 2, converted: 3, skipped: 1}});
    assert.match(message, /3 supported profile actions in 2 profiles/);
    assert.match(message, /Other or unsupported actions are left unchanged/);
    assert.match(message, /existing images are retained/i);
    assert.match(message, /automatic backup is created before changes/);
    assert.match(message, /1 unsupported/);
    assert.doesNotMatch(message, /Telemetry Stat|Telemetry Action/i);
    assert.equal(sent.at(-1).event, 'updateProfileActions');
    receive({migrationStatus: {phase: 'started', kind: 'profileActions'}});
    assert.equal(elements.get('updateProfileActionsBtn').disabled, false);
    assert.match(elements.get('profileActionsMessage').textContent, /conversion window/);
  });

  test(`${generated ? 'generated' : 'source'} accepts legacy status aliases when declined`, () => {
    const {elements, receive, sent} = createControlPanel(generated, () => false);
    elements.get('updateProfileActionsBtn').click();
    receive({migrationStatus: {phase: 'scanned', kind: 'telemetryStats', count: 1, converted: 1}});
    assert.equal(sent.some(message => message.event === 'updateProfileActions'), false);
    assert.equal(elements.get('updateProfileActionsBtn').disabled, false);
  });

  test(`${generated ? 'generated' : 'source'} reports an empty scan in generic profile-action terms`, () => {
    const {elements, receive} = createControlPanel(generated);
    receive({migrationStatus: {phase: 'scanned', kind: 'profileActions', count: 0}});
    const message = elements.get('profileActionsMessage').textContent;
    assert.match(message, /No supported profile actions to update were found/);
    assert.doesNotMatch(message, /Telemetry Stat|Telemetry Action/i);
  });

  test(`${generated ? 'generated' : 'source'} does not convert when no profiles are found or confirmation is declined`, () => {
    const {elements, receive, sent} = createControlPanel(generated, () => false);
    elements.get('migrateProfilesBtn').click();
    receive({migrationStatus: {phase: 'scanned', count: 0, skipped: 3}});
    assert.match(elements.get('migrationMessage').textContent, /3 unsupported/);
    elements.get('migrateProfilesBtn').click();
    receive({migrationStatus: {phase: 'scanned', count: 2}});
    assert.equal(sent.some(message => message.event === 'migrateLegacyProfiles'), false);
    assert.equal(elements.get('migrateProfilesBtn').disabled, false);
  });

  test(`${generated ? 'generated' : 'source'} a folder error does not unlock a pending scan`, () => {
    const {elements, receive} = createControlPanel(generated);
    const button = elements.get('migrateProfilesBtn');
    button.click();
    receive({migrationStatus: {phase: 'folderFailed'}});
    assert.equal(button.disabled, true);
    receive({migrationStatus: {phase: 'scanned', count: 0}});
    assert.equal(button.disabled, false);
  });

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

  test(`${generated ? 'generated' : 'source'} localizes an unknown telemetry connection`, () => {
    const unknownLabel = 'Localized unknown status';
    const {elements, receive, translationCalls} = createControlPanel(generated, undefined, {
      'PropertyInspector.ControlPanel.Telemetry.Unknown': unknownLabel
    });
    receive({telemetryStatus: {channel: 'Live', connection: 'Unknown'}});
    assert.equal(elements.get('telemetryConnection').textContent, unknownLabel);
    assert.ok(translationCalls.includes('PropertyInspector.ControlPanel.Telemetry.Unknown'));
    assert.ok(!translationCalls.includes('PropertyInspector.ControlPanel.Telemetry.ConnectionUnknown'));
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

test('Control Panel describes updates with general profile-action wording', () => {
  const markup = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'Keys', 'ControlPanel.html'), 'utf8');
  assert.match(markup, /data-i18n-text="PropertyInspector\.ControlPanel\.Migration\.ProfileActions\.Button" id="updateProfileActionsBtn"[^>]*>Update profile actions</);
  assert.match(markup, /Updates supported profile actions only/);
  assert.match(markup, /Other actions are left unchanged/);
  assert.match(markup, /Existing images are retained/);
  assert.match(markup, /automatic backup is created before changes/);
  assert.doesNotMatch(markup, /Telemetry Stat|Telemetry Action/i);
});

test('profile-action locale keys retain aliases used by the migration helper', () => {
  for (const locale of ['en', 'de', 'fr', 'es']) {
    const messages = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', `${locale}.json`), 'utf8'))
      .Localization.PropertyInspector.ControlPanel.Migration;
    assert.ok(messages.ProfileActions.Help);
    assert.ok(messages.ProfileActions.Button);
    assert.ok(messages.ProfileActions.Confirm);
    assert.equal(messages.StatNothingFound, messages.ProfileActions.NothingFound);
    assert.equal(messages.StatHelperTitle, messages.ProfileActions.HelperTitle);
  }
});
