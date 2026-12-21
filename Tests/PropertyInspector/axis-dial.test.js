const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

class Element {
  constructor() {
    this.listeners = {};
    this.hidden = false;
    this.value = '';
    this.checked = false;
    this.textContent = '';
    this.classList = { add() {}, remove() {} };
  }
  addEventListener(name, callback) { (this.listeners[name] ||= []).push(callback); }
  dispatch(name) { for (const callback of this.listeners[name] || []) callback({ target: this }); }
}

for (const generated of [false, true]) {
  for (const [axis, telemetry, expected] of [
    [false, false, 'buttons'], [true, false, 'axis'],
    [false, true, 'telemetry'], [true, true, 'telemetry']
  ]) {
    test(`${generated ? 'generated' : 'source'} unified dial restores ${expected} from axis=${axis}, telemetry=${telemetry}`, async () => {
      const ids = ['axisMode', 'axisInputs', 'rotateLeftInputs', 'rotateRightInputs',
        'summaryAxisRow', 'summaryLeftRow', 'summaryRightRow', 'summaryPushRow', 'dialBindings',
        'touchZonesSection', 'touchTextSection', 'dialSoundSection', 'telemetryDisplayEnabled',
        'telemetryDialOptions', 'telemetryCaptionOptions', 'telemetryCaptionLabel', 'dialInstrumentOptions'];
      const elements = new Map(ids.map(id => [id, new Element()]));
      const state = {axisMode: axis, telemetryDialMode: telemetry, telemetryDisplayEnabled: true,
        rotateLeftFunction: 'left', axisFunction: 'axis-binding'};
      const writes = [];
      const ready = [];
      const context = {
        document: {getElementById: id => elements.get(id)},
        SDPIComponents: {useSettings: (key, callback) => [
          async () => state[key], value => {state[key] = value; writes.push([key, value]); callback?.(value);}
        ]},
        SCPI: {
          util: {onDocumentReady: callback => ready.push(callback)},
          bus: {on() {}, sendOnce() {}},
          ui: {dropdown: {initDropdown: () => ({setLoading() {}, setSelectedValue() {}})}}
        }
      };
      for (const file of ['pi-dial-action.js', 'pi-telemetry.js']) {
        const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
          ...(generated ? [] : ['src']), file);
        vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
      }
      await Promise.all(ready.map(callback => callback()));
      const mode = elements.get('axisMode');
      assert.equal(mode.value, expected);
      assert.equal(elements.get('telemetryDisplayEnabled').checked, true);
      assert.deepEqual(writes, []);
      for (const [choice, expectedAxis, expectedTelemetry] of [
        ['telemetry', axis, true], ['axis', true, false],
        ['buttons', false, false], ['telemetry', false, true]
      ]) {
        mode.value = choice;
        mode.dispatch('change');
        assert.equal(mode.value, choice);
        assert.equal(state.axisMode, expectedAxis);
        assert.equal(state.telemetryDialMode, expectedTelemetry);
        assert.equal(elements.get('dialBindings').hidden, expectedTelemetry);
        assert.equal(elements.get('axisInputs').hidden, expectedTelemetry || !expectedAxis);
        assert.equal(elements.get('telemetryDisplayEnabled').checked, true);
      }
      assert.equal(state.rotateLeftFunction, 'left');
      assert.equal(state.axisFunction, 'axis-binding');
      assert.equal(state.telemetryDisplayEnabled, true);
    });
  }

  for (const choice of ['buttons', 'axis', 'telemetry']) {
    test(`${generated ? 'generated' : 'source'} unified dial keeps ${choice} through late settings loads`, async () => {
      const mode = new Element();
      const pending = new Map();
      const writes = [];
      const ready = [];
      const context = {
        document: {getElementById: id => id === 'axisMode' ? mode : null},
        SDPIComponents: {useSettings: key => [
          () => ['axisMode', 'telemetryDialMode'].includes(key)
            ? new Promise(resolve => pending.set(key, resolve)) : Promise.resolve(undefined),
          value => writes.push([key, value])
        ]},
        SCPI: {
          util: {onDocumentReady: callback => ready.push(callback)},
          bus: {on() {}, sendOnce() {}},
          ui: {dropdown: {initDropdown: () => ({setLoading() {}, setSelectedValue() {}})}}
        }
      };
      for (const file of ['pi-dial-action.js', 'pi-telemetry.js']) {
        const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
          ...(generated ? [] : ['src']), file);
        vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
      }
      const loading = Promise.all(ready.map(callback => callback()));
      mode.value = choice;
      mode.dispatch('change');
      pending.get('axisMode')(true);
      pending.get('telemetryDialMode')(true);
      await loading;
      assert.equal(mode.value, choice);
      assert.deepEqual(writes, choice === 'telemetry'
        ? [['telemetryDialMode', true]]
        : [['axisMode', choice === 'axis'], ['telemetryDialMode', false]]);
    });
  }

  test(`${generated ? 'generated' : 'source'} touch assignments are optional overrides that can be cleared`, async () => {
    const ids = ['touchLeftDropdown', 'touchMiddleDropdown', 'touchRightDropdown',
      'touchLeftClear', 'touchMiddleClear', 'touchRightClear'];
    const elements = new Map(ids.map(id => [id, new Element()]));
    const state = {rotateLeftFunction: 'left', pressFunction: 'push', rotateRightFunction: 'right',
      touchMiddleFunction: 'override'};
    const dropdowns = {};
    let ready;
    const context = {
      document: {getElementById: id => elements.get(id)},
      SDPIComponents: {useSettings: key => [
        async () => state[key], value => {state[key] = value;}
      ]},
      SCPI: {
        util: {onDocumentReady: callback => {ready = callback;}},
        bus: {on() {}, sendOnce() {}},
        ui: {dropdown: {initDropdown: options => {
          dropdowns[options.rootId] = options;
          return {setLoading() {}, setSelectedValue() {}};
        }}}
      }
    };
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? [] : ['src']), 'pi-dial-action.js');
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
    await ready();
    assert.equal(dropdowns.touchLeftDropdown.placeholder.key, 'PropertyInspector.DialAction.TouchOverridePlaceholder');
    assert.equal(elements.get('touchLeftClear').disabled, true);
    assert.equal(elements.get('touchMiddleClear').disabled, false);
    elements.get('touchMiddleClear').dispatch('click');
    assert.equal(state.touchMiddleFunction, null);
    assert.equal(elements.get('touchMiddleClear').disabled, true);
    assert.equal(state.pressFunction, 'push');
    assert.equal(state.rotateLeftFunction, 'left');
    assert.equal(state.rotateRightFunction, 'right');
  });

  test(`${generated ? 'generated' : 'source'} dial switches axis controls without losing assignments`, async () => {
    const ids = ['axisMode', 'axisInputs', 'axisSensitivity', 'axisSensitivityValue', 'reverseAxis',
      'rotateLeftInputs', 'rotateRightInputs', 'summaryLeftRow', 'summaryRightRow', 'summaryAxisRow',
      'summary-axis', 'summary-rotateLeft', 'axisUnavailable', 'axisDropdown', 'rotateLeftDropdown',
      'dialBindings', 'touchZonesSection', 'touchTextSection', 'dialSoundSection', 'summaryPushRow',
      'axisClear', 'rotateLeftClear'];
    const elements = new Map(ids.map(id => [id, new Element()]));
    const state = { rotateLeftFunction: 'left', axisFunction: 'v2|move|flight|maxis_x' };
    const callbacks = {};
    const dropdowns = {};
    const writes = [];
    let receive;
    let ready;
    const context = {
      document: { getElementById: id => elements.get(id) },
      SDPIComponents: { useSettings: (key, callback) => {
        callbacks[key] = callback;
        return [async () => state[key], value => { state[key] = value; writes.push([key, value]); }];
      }},
      SCPI: {
        util: { onDocumentReady: callback => { ready = callback; } },
        bus: { on: callback => { receive = callback; }, sendOnce() {} },
        functionPicker: { flattenFunctionsData: groups => groups.flatMap(group => group.options) },
        ui: { dropdown: { initDropdown: options => {
          const dropdown = { options, items: [], setLoading() {}, setSelectedValue() {},
            setItems(items) { this.items = items; } };
          dropdowns[options.rootId] = dropdown;
          return dropdown;
        }}}
      }
    };
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? [] : ['src']), 'pi-dial-action.js');
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
    await ready();
    assert.equal(elements.get('axisInputs').hidden, true);
    assert.equal(elements.get('rotateLeftInputs').hidden, false);

    receive({ functionsLoaded: true,
      functions: [{ options: [{ value: 'left', text: 'Turn', details: { label: 'Turn' } }] }],
      axisFunctions: [{ options: [{ value: state.axisFunction, text: 'Move (maxis_x)', disabled: false }] }]
    });
    assert.equal(dropdowns.axisDropdown.items.length, 1);
    assert.equal(elements.get('summary-axis').textContent, 'Move (maxis_x)');
    assert.equal(elements.get('axisUnavailable').hidden, true);
    assert.deepEqual(writes, []);

    elements.get('axisMode').value = 'axis';
    elements.get('axisMode').dispatch('change');
    assert.equal(elements.get('axisInputs').hidden, false);
    assert.equal(elements.get('rotateLeftInputs').hidden, true);
    assert.equal(state.axisMode, true);
    assert.equal(state.rotateLeftFunction, 'left');

    context.SCPI.dialAction.setTelemetryMode(true);
    for (const id of ['dialBindings', 'touchZonesSection', 'touchTextSection', 'dialSoundSection',
      'summaryAxisRow', 'summaryPushRow']) assert.equal(elements.get(id).hidden, true);
    context.SCPI.dialAction.setTelemetryMode(false);
    assert.equal(elements.get('dialBindings').hidden, false);
    assert.equal(elements.get('axisInputs').hidden, false);
    assert.equal(elements.get('summaryAxisRow').hidden, false);

    elements.get('axisSensitivity').value = '4';
    elements.get('axisSensitivity').dispatch('change');
    assert.equal(elements.get('axisSensitivityValue').textContent, '4×');
    assert.equal(state.axisSensitivity, 4);
    elements.get('reverseAxis').checked = true;
    elements.get('reverseAxis').dispatch('change');
    assert.equal(state.reverseAxis, true);

    receive({ functionsLoaded: true, functions: [], axisFunctions: [] });
    assert.equal(elements.get('axisUnavailable').hidden, false);
    receive({ functionsLoaded: true, functions: [], axisFunctions: [{ options: [
      { value: 'v2|move|flight|maxis_y', text: 'Move (maxis_y)', disabled: false }
    ] }] });
    dropdowns.axisDropdown.options.onSelect(dropdowns.axisDropdown.items[0]);
    assert.equal(elements.get('axisUnavailable').hidden, true);
    assert.equal(state.axisFunction, 'v2|move|flight|maxis_y');
    elements.get('axisClear').dispatch('click');
    assert.equal(state.axisFunction, null);
    assert.equal(elements.get('axisClear').disabled, true);
    assert.equal(state.rotateLeftFunction, 'left');

    elements.get('axisMode').value = 'buttons';
    elements.get('axisMode').dispatch('change');
    assert.equal(elements.get('axisInputs').hidden, true);
    assert.equal(elements.get('rotateLeftInputs').hidden, false);
    assert.equal(state.rotateLeftFunction, 'left');
    assert.equal(state.axisFunction, null);
  });

}
