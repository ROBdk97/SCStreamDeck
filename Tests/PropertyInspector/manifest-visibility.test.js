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

test('dial encoder icons use a transparent image', () => {
  const plugin = path.join(__dirname, '..', '..', 'PluginCore');
  const manifest = JSON.parse(fs.readFileSync(path.join(plugin, 'manifest.json'), 'utf8'));
  const actions = new Map(manifest.Actions.map(action => [action.UUID, action]));
  const prefix = 'com.robdk97.scstreamdeck.';
  const image = actions.get(prefix + 'adaptivedial').Encoder.Icon;
  assert.equal(image, 'PropertyInspector/svg/dial-transparent');
  for (const id of ['adaptivedial', 'telemetrydial']) {
    assert.equal(actions.get(prefix + id).Encoder.Icon, image, id);
  }
  const svg = fs.readFileSync(path.join(plugin, image + '.svg'), 'utf8');
  assert.match(svg, /<svg\b[^>]*xmlns="http:\/\/www\.w3\.org\/2000\/svg"/);
  assert.match(svg, /<rect\b[^>]*fill-opacity="0"\s*\/>/);
  assert.doesNotMatch(svg, /<(?:path|circle|ellipse|line|polyline|polygon|image|text)\b/);
});
