const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');

test('legacy telemetry actions remain registered but are hidden from the action list', () => {
  const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'manifest.json'), 'utf8'));
  const actions = new Map(manifest.Actions.map(action => [action.UUID, action]));
  const prefix = 'com.robdk97.scstreamdeck.';
  for (const id of ['telemetryaction', 'telemetrydial', 'telemetrytoggle', 'telemetrystat']) {
    assert.equal(actions.get(prefix + id)?.VisibleInActionsList, false, id);
  }
  for (const id of ['adaptivekey', 'adaptivedial', 'togglekey', 'controlpanel']) {
    assert.notEqual(actions.get(prefix + id), undefined, id);
    assert.notEqual(actions.get(prefix + id).VisibleInActionsList, false, id);
  }
});
