const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

class Element {
  constructor(tagName = '') {
    this.tagName = tagName;
    this.children = [];
    this.attributes = {};
    this.listeners = {};
    this.value = '';
    this.style = {};
    this.className = '';
    this.classes = new Set();
    this.classList = {
      add: name => this.classes.add(name),
      remove: name => this.classes.delete(name),
      contains: name => this.classes.has(name)
    };
  }
  set textContent(value) { this.text = value; this.children = []; }
  get textContent() { return this.text || ''; }
  setAttribute(name, value) { this.attributes[name] = value; }
  getAttribute(name) { return this.attributes[name] ?? null; }
  hasAttribute(name) { return Object.hasOwn(this.attributes, name); }
  removeAttribute(name) { delete this.attributes[name]; }
  appendChild(child) { this.children.push(child); return child; }
  replaceChildren(...children) { this.children = children; }
  addEventListener(name, callback) { this.listeners[name] = callback; }
  dispatch(name, extra = {}) { this.listeners[name]?.({target: this, stopPropagation() {}, ...extra}); }
  contains(child) { return this === child || this.children.some(item => item.contains(child)); }
  querySelector(selector) {
    const name = selector.slice(1);
    for (const child of this.children) {
      if (child.className.split(' ').includes(name)) return child;
      const match = child.querySelector(selector);
      if (match) return match;
    }
    return null;
  }
  querySelectorAll(selector) {
    const matches = [];
    for (const child of this.children) {
      if (selector === 'select[data-rule-field]' && child.tagName === 'select' && child.hasAttribute('data-rule-field'))
        matches.push(child);
      matches.push(...child.querySelectorAll(selector));
    }
    return matches;
  }
}

function createDropdown(overrides = {}, generated = false, environment = {}) {
  const root = new Element();
  const document = {
    listeners: {},
    getElementById: () => root,
    createElement: () => new Element(),
    createElementNS: () => new Element(),
    addEventListener(name, callback) { this.listeners[name] = callback; },
    removeEventListener(name) { delete this.listeners[name]; }
  };
  const context = {document, setTimeout, clearTimeout, SCPI: {}, ...environment};
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['sc-components.js'] : ['src', 'sc-dropdown.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
  if (context.SCPI.util && !environment.debounce) context.SCPI.util.debounce = callback => callback;
  const dropdown = context.SCPI.ui.dropdown.initDropdown({
    rootId: 'telemetryDropdown',
    searchEnabled: true,
    displaySelectedInInput: true,
    searchGroups: true,
    getText: item => item.text,
    getValue: item => item.value,
    getGroup: item => item.group,
    ...overrides
  });
  return {root, document, dropdown};
}

for (const generated of [false, true]) {
test(`${generated ? 'generated' : 'source'} binding warnings reflect loading and binding type`, () => {
  const context = {SCPI: {}, document: {}, setTimeout, clearTimeout};
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['sc-components.js'] : ['src', 'sc-common.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
  const element = new Element();
  const show = context.SCPI.functionPicker.updateBindingIssue;
  show(element, 'saved', null, false);
  assert.equal(element.hidden, true);
  show(element, 'saved', null, true);
  assert.match(element.textContent, /no longer available/);
  show(element, 'saved', {bindingType: 'gamepad'}, true);
  assert.match(element.textContent, /gamepad/);
  show(element, 'saved', {bindingType: 'unbound'}, true);
  assert.match(element.textContent, /telemetry/);
  show(element, 'saved', {bindingType: 'keyboard'}, true);
  assert.equal(element.hidden, true);
  show(element, '', null, true);
  assert.equal(element.hidden, true);
});

test(`${generated ? 'generated' : 'source'} optional searchable dropdown clears only its selected value`, () => {
  let clears = 0;
  const {root, dropdown} = createDropdown({onClear: () => { clears++; }}, generated);
  dropdown.setItems([{text: 'None', value: ''}, {text: 'Health', value: 'health'}]);
  const clear = root.querySelector('.pi-dropdown__clear');
  const input = root.querySelector('.pi-dropdown__search');
  assert.equal(clear.disabled, true);
  dropdown.setSelectedValue('health');
  assert.equal(clear.disabled, false);
  assert.equal(clear.attributes['aria-label'], 'Clear selection');
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  clear.dispatch('click');
  assert.equal(clears, 1);
  assert.equal(clear.disabled, true);
  assert.equal(input.value, 'None');
  assert.equal(dropdown.isOpen(), false);
  clear.dispatch('click');
  assert.equal(clears, 1);
  dropdown.setSelectedValue('missing-from-options');
  assert.equal(clear.disabled, false);
  clear.dispatch('click');
  assert.equal(clears, 2);
  dropdown.dispose();
});

for (const legacy of [false, true]) {
for (const edit of ['restore', 'clear', 'external']) {
test(`${generated ? 'generated' : 'source'} ${legacy ? 'legacy' : 'root'} file picker handles ${edit} during async settings load`, async () => {
  const input = new Element();
  const button = new Element();
  const clear = new Element();
  const display = new Element();
  const filename = new Element();
  filename.className = 'filename-text';
  display.appendChild(filename);
  const nodes = new Map([
    ['input', input], ['button', button], ['clear', clear], ['display', display]
  ]);
  const selectors = new Map([
    ['.file-picker-container', new Element()], ['input[type="file"]', input],
    ['.file-picker-button', button], ['.file-picker-clear', clear], ['.file-picker-display', display]
  ]);
  nodes.set('root', {querySelector: selector => selectors.get(selector)});
  const changes = [];
  const writes = [];
  let callback;
  let resolveInitial;
  const initial = new Promise(resolve => {resolveInitial = resolve;});
  const context = {
    setTimeout, clearTimeout, SCPI: {},
    document: {
      getElementById: id => nodes.get(id),
      createElement: () => new Element(),
      createElementNS: () => new Element(),
      addEventListener() {}
    },
    SDPIComponents: {useSettings: (_, onChange) => {
      callback = onChange;
      return [() => initial, value => {writes.push(value); callback(value);}];
    }}
  };
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['sc-components.js'] : ['src', 'sc-file-picker.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
  const picker = context.SCPI.ui.filePicker.initFilePicker({
    ...(legacy ? {inputId: 'input', buttonId: 'button', clearId: 'clear', displayId: 'display'} : {rootId: 'root'}),
    displayMode: legacy ? 'full' : 'basename',
    settingsKey: 'clickSoundPath',
    initialValue: 'C:\\default.ogg',
    onValueChanged: value => changes.push(value)
  });
  if (edit === 'clear') clear.dispatch('click');
  if (edit === 'external') {
    input.files = [{path: 'C:\\chosen.ogg'}];
    input.dispatch('change');
    callback('C:\\external.ogg');
  }
  resolveInitial('C:\\saved.ogg');
  await new Promise(resolve => setImmediate(resolve));
  const expected = edit === 'clear' ? '' : edit === 'external' ? 'C:\\external.ogg' : 'C:\\saved.ogg';
  assert.equal(picker.getValue(), expected);
  assert.equal(filename.textContent, expected ? legacy ? expected : path.win32.basename(expected) : 'No file selected');
  assert.equal(clear.disabled, !expected);
  assert.deepEqual(writes, edit === 'clear' ? [null] : edit === 'external' ? ['C:\\chosen.ogg'] : []);
  assert.deepEqual(changes, edit === 'external' ? ['C:\\chosen.ogg', expected] : [expected]);
});
}
}

for (const functionsFirst of [false, true]) {
test(`${generated ? 'generated' : 'source'} dial restores async settings with functions arriving ${functionsFirst ? 'first' : 'last'}`, async () => {
  const toggle = new Element();
  const summaries = new Map(['rotateLeft', 'rotateRight', 'press'].map(name => [`summary-${name}`, new Element()]));
  const selections = new Map();
  const writes = [];
  const pending = new Map();
  const saved = {
    rotateLeftFunction: 'v2|left|flight',
    rotateRightFunction: 'v2|right|flight',
    pressFunction: 'v2|press|flight',
    showTouchText: false
  };
  let ready;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-dial-action.js'] : ['src', 'pi-dial-action.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    setTimeout: callback => callback(),
    document: {getElementById: id => id === 'showTouchTextToggle' ? toggle : summaries.get(id)},
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      functionPicker: {flattenFunctionsData: groups => groups.flatMap(group => group.options)},
      ui: {dropdown: {initDropdown: options => ({
        setSelectedValue: value => selections.set(options.rootId, value)
      })}}
    },
    SDPIComponents: {useSettings: key => [
      () => new Promise(resolve => pending.set(key, resolve)),
      value => writes.push([key, value])
    ]}
  });
  const loading = ready();
  const functions = {functionsLoaded: true, functions: [{options:
    Object.values(saved).filter(value => typeof value === 'string').map(value => ({value, text: `Name ${value}`}))
  }]};
  if (functionsFirst) receive(functions);
  for (const [key, resolve] of pending) resolve(saved[key]);
  await loading;
  await new Promise(resolve => setImmediate(resolve));
  if (!functionsFirst) receive(functions);
  assert.equal(toggle.checked, false);
  assert.equal(selections.get('rotateLeftDropdown'), saved.rotateLeftFunction);
  assert.equal(selections.get('rotateRightDropdown'), saved.rotateRightFunction);
  assert.equal(selections.get('pressDropdown'), saved.pressFunction);
  assert.equal(summaries.get('summary-rotateLeft').textContent, `Name ${saved.rotateLeftFunction}`);
  assert.equal(summaries.get('summary-rotateRight').textContent, `Name ${saved.rotateRightFunction}`);
  assert.equal(summaries.get('summary-press').textContent, `Name ${saved.pressFunction}`);
  assert.deepEqual(writes, []);
});
}

test(`${generated ? 'generated' : 'source'} dial ignores stale initial settings after user edits`, async () => {
  const toggle = new Element();
  const clear = new Element();
  const selections = new Map();
  const pickers = new Map();
  const callbacks = {};
  const pending = new Map();
  const writes = [];
  let ready;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-dial-action.js'] : ['src', 'pi-dial-action.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    setTimeout: callback => callback(),
    document: {getElementById: id => id === 'showTouchTextToggle' ? toggle : id === 'rotateRightClear' ? clear : null},
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      ui: {dropdown: {initDropdown: options => {
        pickers.set(options.rootId, options);
        return {setSelectedValue: value => selections.set(options.rootId, value)};
      }}}
    },
    SDPIComponents: {useSettings: (key, callback) => {
      callbacks[key] = callback;
      return [
        () => new Promise(resolve => pending.set(key, resolve)),
        value => writes.push([key, value])
      ];
    }}
  });
  const loading = ready();
  pickers.get('rotateLeftDropdown').onSelect({value: 'v2|new-left|flight'});
  callbacks.rotateRightFunction('v2|right|flight');
  clear.dispatch('click');
  toggle.checked = false;
  toggle.dispatch('change');
  for (const [key, resolve] of pending) resolve(key === 'showTouchText' ? true : 'v2|old|flight');
  await loading;
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(selections.get('rotateLeftDropdown'), 'v2|new-left|flight');
  assert.equal(selections.get('rotateRightDropdown'), '');
  assert.equal(toggle.checked, false);
  assert.deepEqual(writes, [['rotateLeftFunction', 'v2|new-left|flight'], ['rotateRightFunction', null], ['showTouchText', false]]);
});

for (const edited of [false, true]) {
test(`${generated ? 'generated' : 'source'} toggle reset duration ${edited ? 'keeps user edits during' : 'restores from'} async settings`, async () => {
  const input = new Element();
  const clear = new Element();
  const writes = [];
  let resolveSeconds;
  const seconds = new Promise(resolve => {resolveSeconds = resolve;});
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {
      getElementById: id => id === 'resetHoldSeconds' ? input : id === 'resetHoldSecondsClear' ? clear : null,
      querySelector: () => null
    },
    SDPIComponents: {useSettings: key => [
      () => key === 'resetHoldSeconds' ? seconds : Promise.resolve(''),
      value => writes.push([key, value])
    ]}
  });
  if (edited) {
    input.value = '7.5';
    input.dispatch('input');
  }
  resolveSeconds(5);
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(input.value, edited ? '7.5' : '5.0');
  assert.equal(clear.disabled, false);
  assert.deepEqual(writes, []);
  clear.dispatch('click');
  assert.equal(input.value, '1.0');
  assert.equal(clear.disabled, true);
  assert.deepEqual(writes, [['resetHoldSeconds', 1]]);
});
}

test(`${generated ? 'generated' : 'source'} cleared function and telemetry settings survive late initial reads`, async () => {
  const status = new Element();
  const clear = new Element();
  const selections = new Map();
  const pickers = new Map();
  const callbacks = {};
  const pending = new Map();
  const writes = [];
  let ready;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    setTimeout: callback => callback(),
    document: {
      getElementById: id => id === 'executionMode' ? status : id === 'functionClear' ? clear : null,
      querySelector: () => null
    },
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      functionPicker: {flattenFunctionsData: groups => groups.flatMap(group => group.options)},
      ui: {dropdown: {initDropdown: options => {
        pickers.set(options.rootId, options);
        return {setSelectedValue: value => selections.set(options.rootId, value)};
      }}}
    },
    SDPIComponents: {useSettings: (key, callback) => {
      callbacks[key] = callback;
      return [
        () => new Promise(resolve => pending.set(key, resolve)),
        value => writes.push([key, value])
      ];
    }}
  });
  const loading = ready();
  receive({functionsLoaded: true, functions: [{options: [
    {value: 'v2|emote_wave|player_emotes', details: {actionName: 'emote_wave'}}
  ]}], telemetryActions: ['emote_wave'], preferTelemetry: true});
  callbacks.function('v2|emote_wave|player_emotes');
  clear.dispatch('click');
  pickers.get('telemetryToggleDropdown').onClear();
  pending.get('function')('v2|emote_wave|player_emotes');
  await new Promise(resolve => setImmediate(resolve));
  pending.get('telemetrySelection')('field:old');
  await loading;
  assert.equal(status.textContent, '--');
  assert.equal(selections.get('telemetryToggleDropdown'), '');
  assert.deepEqual(writes, [['function', null], ['telemetrySelection', '']]);
});

for (const availabilityFirst of [false, true]) {
test(`${generated ? 'generated' : 'source'} execution status restores an async saved function with ${availabilityFirst ? 'availability' : 'functions'} arriving first`, async () => {
  const status = new Element();
  const writes = [];
  let ready;
  let receive;
  let resolveFunction;
  const savedFunction = new Promise(resolve => {resolveFunction = resolve;});
  const wave = 'v2|emote_wave|player_emotes';
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    setTimeout: callback => callback(),
    document: {
      getElementById: id => id === 'executionMode' ? status : null,
      querySelector: () => null
    },
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      functionPicker: {flattenFunctionsData: groups => groups.flatMap(group => group.options)}
    },
    SDPIComponents: {useSettings: key => [
      () => key === 'function' ? savedFunction : Promise.resolve(''),
      value => writes.push([key, value])
    ]}
  });
  const loading = ready();
  const functions = {functionsLoaded: true, functions: [{options: [
    {value: wave, details: {actionName: 'emote_wave'}}
  ]}]};
  const availability = {telemetryActions: ['emote_wave'], preferTelemetry: true};
  receive(availabilityFirst ? availability : functions);
  receive(availabilityFirst ? functions : availability);
  assert.equal(status.textContent, '--');
  resolveFunction(wave);
  await loading;
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(status.textContent, 'Telemetry');
  assert.deepEqual(writes, []);
});
}

test(`${generated ? 'generated' : 'source'} each key reports its automatic transport without per-key settings`, async () => {
  const status = new Element();
  const writes = [];
  const callbacks = {};
  let receive;
  const wave = 'v2|emote_wave|player_emotes';
  const reload = 'v2|reload|fps';
  const held = 'v2|v_invoke_ping|spaceship_radar';
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    setTimeout: callback => callback(),
    document: {
      getElementById: id => id === 'executionMode' ? status : null,
      querySelector: () => null
    },
    SCPI: {
      bus: {on: callback => {receive = callback;}},
      functionPicker: {flattenFunctionsData: groups => groups.flatMap(group => group.options)}
    },
    SDPIComponents: {useSettings: (key, callback) => {
      callbacks[key] = callback;
      return [() => Promise.resolve(''), value => writes.push([key, value])];
    }}
  });
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(status.textContent, '--');
  receive({functionsLoaded: true, functions: [{options: [
    {value: wave, details: {actionName: 'emote_wave'}},
    {value: reload, details: {actionName: 'reload'}},
    {value: held, details: {actionName: 'v_invoke_ping', activationMode: 'hold'}}
  ]}]});
  callbacks.function(wave);
  assert.equal(status.textContent, 'Keybinding');
  receive({telemetryActions: ['emote_wave'], preferTelemetry: true});
  assert.equal(status.textContent, 'Telemetry');
  receive({telemetryActions: ['emote_wave', 'v_invoke_ping']});
  callbacks.function(held);
  assert.equal(status.textContent, 'Keybinding (activation mode)');
  callbacks.function(wave);
  receive({selectedTheme: 'default.css'});
  assert.equal(status.textContent, 'Telemetry');
  callbacks.function(reload);
  assert.equal(status.textContent, 'Keybinding (telemetry unavailable)');
  callbacks.function(wave);
  assert.equal(status.textContent, 'Telemetry');
  receive({telemetryActions: []});
  assert.equal(status.textContent, 'Keybinding (telemetry unavailable)');
  receive({telemetryActions: ['emote_wave']});
  assert.equal(status.textContent, 'Telemetry');
  receive({preferTelemetry: false});
  assert.equal(status.textContent, 'Keybinding');
  receive({functionsLoaded: false});
  assert.equal(status.textContent, '--');
  assert.deepEqual(writes, []);
});

test(`${generated ? 'generated' : 'source'} dial pages persist in order and field overrides stay scoped`, async () => {
  const ids = ['fieldSettings', 'fieldDefaults', 'fieldValidation', 'telemetryPages', 'addTelemetryPage', 'allowActions',
    'fieldPrecision', 'fieldMultiplier', 'fieldUnit', 'fieldNumberFormat', 'fieldDirection',
    'fieldWarning', 'fieldDanger', 'fieldCritical', 'fieldWarningColors'];
  const elements = new Map(ids.map(id => [id, new Element()]));
  const settings = {selection: 'field:health', pages: [], fieldDisplay: {}};
  const writes = [];
  let picker;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI: {
      util: {onDocumentReady: callback => callback()},
      bus: {on: callback => { receive = callback; }},
      ui: {dropdown: {initDropdown(options) {
        picker = options;
        return {setSelectedValue() {}, setItems() {}, setLoading() {}};
      }}}
    },
    document: {getElementById: id => elements.get(id), createElement: () => new Element()},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(settings[key]),
      value => { settings[key] = value; writes.push([key, value]); }
    ]}
  });
  await new Promise(resolve => setImmediate(resolve));
  receive({options: [
    {value: 'field:health', text: 'Health', group: 'Vehicle', field: {kind: 'Ratio', unit: '%', multiplier: 100, precision: 0}},
    {value: 'field:speed', text: 'Speed', group: 'Vehicle', field: {kind: 'Number', unit: 'm/s', multiplier: 1, precision: 1}}
  ]});
  assert.equal(elements.get('allowActions').checked, false);
  assert.equal(elements.get('fieldSettings').style.display, '');
  elements.get('addTelemetryPage').dispatch('click');
  elements.get('addTelemetryPage').dispatch('click');
  picker.onSelect({value: 'field:speed'});
  elements.get('addTelemetryPage').dispatch('click');
  assert.deepEqual(Array.from(settings.pages), ['field:health', 'field:speed']);
  elements.get('telemetryPages').children[1].children[1].dispatch('click');
  assert.deepEqual(Array.from(settings.pages), ['field:speed', 'field:health']);
  elements.get('fieldWarning').value = '20';
  elements.get('fieldCritical').value = '50';
  elements.get('fieldWarning').dispatch('change');
  assert.equal(settings.fieldDisplay.field, 'field:speed');
  assert.equal(settings.fieldDisplay.warning, 20);
  assert.equal(elements.get('fieldValidation').style.display, '');
  picker.onSelect({value: 'field:health'});
  assert.equal(elements.get('fieldWarning').value, '');
  assert.equal(elements.get('fieldValidation').style.display, 'none');
  elements.get('telemetryPages').children[0].children[3].dispatch('click');
  assert.deepEqual(Array.from(settings.pages), ['field:health']);
  assert.equal(writes.some(([key]) => key === 'allowActions'), false);
});

test(`${generated ? 'generated' : 'source'} field edits preserve hidden overrides and remove cleared visible values`, async () => {
  const ids = ['fieldSettings', 'fieldDefaults', 'fieldPrecision', 'fieldMultiplier', 'fieldUnit', 'fieldNumberFormat'];
  const elements = new Map(ids.map(id => [id, new Element()]));
  const settings = {
    selection: 'field:speed',
    fieldDisplay: {
      field: 'field:speed', precision: 2, multiplier: 10, unit: 'm/s', numberFormat: 'Fixed',
      warning: 20, danger: 10, critical: 5, warningColors: false
    }
  };
  const writes = [];
  let ready;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      ui: {dropdown: {initDropdown: () => ({
        setSelectedValue() {}, setItems() {}, setLoading() {}
      })}}
    },
    document: {
      getElementById: id => elements.get(id),
      createElement: tag => new Element(tag)
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(settings[key]),
      value => {settings[key] = value; writes.push([key, JSON.parse(JSON.stringify(value))]);}
    ]}
  });
  await ready();
  receive({options: [{
    value: 'field:speed', text: 'Speed', group: 'Vehicle',
    field: {kind: 'Number', unit: 'm/s', multiplier: 1, precision: 1}
  }]});
  elements.get('fieldPrecision').value = '2';
  elements.get('fieldMultiplier').value = '10';
  elements.get('fieldPrecision').value = '';
  elements.get('fieldUnit').value = '';
  elements.get('fieldPrecision').dispatch('change');
  const saved = writes.filter(([key]) => key === 'fieldDisplay').at(-1)[1];
  assert.equal(Object.hasOwn(saved, 'precision'), false);
  assert.equal(Object.hasOwn(saved, 'unit'), false);
  assert.equal(saved.multiplier, 10);
  assert.equal(saved.numberFormat, 'Fixed');
  assert.equal(saved.warning, 20);
  assert.equal(saved.danger, 10);
  assert.equal(saved.critical, 5);
  assert.equal(saved.warningColors, false);
});

test(`${generated ? 'generated' : 'source'} metadata refreshes preserve unfinished field edits without delaying settings updates`, async () => {
  const elements = new Map(
    ['fieldSettings', 'fieldDefaults', 'fieldWarning'].map(id => [id, new Element()])
  );
  const warning = elements.get('fieldWarning');
  const settings = {selection: 'field:health', fieldDisplay: {field: 'field:health', warning: 30}};
  const callbacks = new Map();
  const writes = [];
  let ready;
  let receive;
  let picker;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      ui: {dropdown: {initDropdown: options => {
        picker = options;
        return {setSelectedValue() {}, setItems() {}, setLoading() {}};
      }}}
    },
    document: {activeElement: warning, getElementById: id => elements.get(id)},
    SDPIComponents: {useSettings: (key, callback) => {
      callbacks.set(key, callback);
      return [
        () => Promise.resolve(settings[key]),
        value => {settings[key] = value; writes.push([key, value]);}
      ];
    }}
  });
  await ready();
  const options = [
    {value: 'field:health', field: {kind: 'Ratio', unit: '%', multiplier: 100, precision: 0}},
    {value: 'field:speed', field: {kind: 'Number', unit: 'm/s', multiplier: 1, precision: 1}}
  ];
  receive({options});
  assert.equal(warning.value, 30);
  for (const draft of ['', '20']) {
    warning.value = draft;
    receive({options});
    assert.equal(warning.value, draft);
  }
  receive({options: [{...options[0], field: {...options[0].field, precision: 2}}, options[1]]});
  assert.equal(warning.value, '20');
  assert.equal(elements.get('fieldDefaults').textContent, 'Ratio | % | x100 | 2');
  assert.deepEqual(writes, []);
  warning.dispatch('change');
  assert.equal(settings.fieldDisplay.warning, 20);
  callbacks.get('fieldDisplay')({field: 'field:health', warning: 15});
  assert.equal(warning.value, 15);
  picker.onSelect({value: 'field:speed'});
  assert.equal(warning.value, '');
  assert.equal(elements.get('fieldDefaults').textContent, 'Number | m/s | x1 | 1');
});

test(`${generated ? 'generated' : 'source'} telemetry edits survive late initial settings`, async () => {
  const elements = new Map(
    ['fieldSettings', 'fieldWarning', 'telemetryPages', 'addTelemetryPage', 'instrumentStyle']
      .map(id => [id, new Element()])
  );
  const pending = new Map();
  const writes = [];
  let picker;
  let selected;
  let ready;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      ui: {dropdown: {initDropdown: options => {
        picker = options;
        return {setSelectedValue: value => {selected = value;}};
      }}}
    },
    document: {getElementById: id => elements.get(id), createElement: () => new Element()},
    SDPIComponents: {useSettings: key => [
      () => new Promise(resolve => pending.set(key, resolve)),
      value => writes.push([key, value])
    ]}
  });
  const loading = ready();
  receive({options: ['old', 'new'].map(value => ({
    value: `field:${value}`, text: value, group: 'Vehicle', field: {kind: 'Number', multiplier: 1, precision: 0}
  }))});
  picker.onSelect({value: 'field:new'});
  elements.get('fieldWarning').value = '20';
  elements.get('fieldWarning').dispatch('change');
  elements.get('addTelemetryPage').dispatch('click');
  elements.get('instrumentStyle').checked = false;
  elements.get('instrumentStyle').dispatch('change');
  pending.get('selection')('field:old');
  pending.get('fieldDisplay')({field: 'field:old', warning: 99});
  pending.get('pages')(['field:old']);
  pending.get('instrumentStyle')(true);
  await loading;
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(selected, 'field:new');
  assert.equal(elements.get('fieldWarning').value, 20);
  assert.equal(elements.get('telemetryPages').children[0].children[0].textContent, '1. Vehicle / new');
  assert.equal(elements.get('instrumentStyle').checked, false);
  assert.deepEqual(writes.map(([key]) => key), ['selection', 'fieldDisplay', 'pages', 'instrumentStyle']);
  picker.onClear();
  assert.equal(selected, '');
  assert.deepEqual(writes.at(-1), ['selection', '']);
  assert.equal(elements.get('telemetryPages').children.length, 1);
});

test(`${generated ? 'generated' : 'source'} instrument style restores and saves independently of the selection`, async () => {
  const checkbox = new Element();
  const writes = [];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI: {util: {onDocumentReady: callback => callback()}},
    document: {getElementById: id => id === 'instrumentStyle' ? checkbox : null},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'instrumentStyle' ? false : 'lights'),
      value => writes.push([key, value])
    ]}
  });
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(checkbox.checked, false);
  checkbox.checked = true;
  checkbox.dispatch('change');
  assert.deepEqual(writes, [['instrumentStyle', true]]);
});

test(`${generated ? 'generated' : 'source'} dial touch areas are opt-in and independently clearable`, async () => {
  const elements = new Map([
    'touchFunctionsEnabled', 'touchLeftDropdown', 'touchMiddleDropdown', 'touchRightDropdown',
    'touchLeftClear', 'touchMiddleClear', 'touchRightClear'
  ].map(id => [id, new Element()]));
  const pickers = new Map();
  const selected = new Map();
  const writes = [];
  let ready;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-dial-action.js'] : ['src', 'pi-dial-action.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => elements.get(id)},
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      ui: {dropdown: {initDropdown: options => {
        pickers.set(options.rootId, options);
        return {setSelectedValue: value => selected.set(options.rootId, value), setLoading() {}};
      }}}
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'touchLeftFunction' ? 'left' : undefined),
      value => writes.push([key, value])
    ]}
  });
  await ready();
  assert.equal(elements.get('touchFunctionsEnabled').checked, false);
  assert.equal(pickers.get('touchLeftDropdown').displaySelectedInInput, true);
  assert.equal(selected.get('touchLeftDropdown'), 'left');
  elements.get('touchFunctionsEnabled').checked = true;
  elements.get('touchFunctionsEnabled').dispatch('change');
  pickers.get('touchRightDropdown').onSelect({value: 'right'});
  elements.get('touchLeftClear').dispatch('click');
  assert.deepEqual(writes, [
    ['touchFunctionsEnabled', true], ['touchRightFunction', 'right'], ['touchLeftFunction', null]
  ]);
  assert.equal(selected.get('touchLeftDropdown'), '');
  assert.equal(selected.get('touchRightDropdown'), 'right');
});

test(`${generated ? 'generated' : 'source'} adaptive key selects direct telemetry separately from its binding`, async () => {
  const root = new Element();
  const label = new Element();
  const status = new Element();
  const pickers = new Map();
  const values = new Map();
  const writes = [];
  let ready;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {
      getElementById: id => id === 'directTelemetryDropdown' ? root
        : id === 'directTelemetryShowLabel' ? label : id === 'executionMode' ? status : null,
      querySelector: () => null
    },
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}},
      ui: {dropdown: {initDropdown: options => {
        pickers.set(options.rootId, options);
        return {setSelectedValue: value => values.set(options.rootId, value), setItems() {}, setLoading() {}};
      }}}
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'directTelemetryAction' ? 'wave' : undefined),
      value => writes.push([key, value])
    ]}
  });
  await ready();
  receive({directTelemetryActions: [{value: 'wave', text: 'Wave'}]});
  assert.equal(values.get('directTelemetryDropdown'), 'wave');
  assert.equal(status.textContent, 'Direct telemetry (no fallback): Wave');
  assert.equal(label.checked, true);
  pickers.get('directTelemetryDropdown').onSelect({value: 'salute'});
  pickers.get('directTelemetryDropdown').onClear();
  label.checked = false;
  label.dispatch('change');
  assert.deepEqual(writes, [['directTelemetryAction', 'salute'], ['directTelemetryAction', ''], ['directTelemetryShowLabel', false]]);
});

test(`${generated ? 'generated' : 'source'} clearing direct telemetry survives a late settings read`, async () => {
  const root = new Element();
  const pickers = new Map();
  const callbacks = new Map();
  const writes = [];
  let resolveInitial;
  let ready;
  let selected;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'directTelemetryDropdown' ? root : null, querySelector: () => null},
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      ui: {dropdown: {initDropdown: options => {
        pickers.set(options.rootId, options);
        return {setSelectedValue(value) { if (options.rootId === 'directTelemetryDropdown') selected = value; }, setLoading() {}};
      }}}
    },
    SDPIComponents: {useSettings: (key, callback) => {
      callbacks.set(key, callback);
      return [
        () => key === 'directTelemetryAction' ? new Promise(resolve => {resolveInitial = resolve;}) : Promise.resolve(''),
        value => writes.push([key, value])
      ];
    }}
  });
  const loading = ready();
  callbacks.get('directTelemetryAction')('wave');
  pickers.get('directTelemetryDropdown').onClear();
  resolveInitial('wave');
  await loading;
  assert.equal(selected, '');
  assert.deepEqual(writes, [['directTelemetryAction', '']]);
});

for (const [selection, edit] of [
  ['', null], ['wave', null], ['wave', 'Wave'], ['wave', ''],
  ['wave', 'Wave (Unavailable)'], ['missing', 'Wave']
]) {
test(`${generated ? 'generated' : 'source'} direct telemetry locale refresh preserves ${selection || 'none'} with ${edit === null ? 'selected caption' : `input ${JSON.stringify(edit)}`}`, async () => {
  const root = new Element();
  const status = new Element();
  const localeListeners = [];
  const writes = [];
  let ready;
  let receive;
  let locale = 'en';
  const captions = {
    en: {'PropertyInspector.Telemetry.DirectActionNone': 'None (use configured function)',
      'PropertyInspector.ControlPanel.Telemetry.ActionsUnavailable': 'Unavailable'},
    de: {'PropertyInspector.Telemetry.DirectActionNone': 'Keine (konfigurierte Funktion verwenden)',
      'PropertyInspector.ControlPanel.Telemetry.ActionsUnavailable': 'Nicht verfügbar'}
  };
  const translate = (key, fallback) => captions[locale][key] || fallback;
  function createElement(tag) {
    const element = new Element(tag);
    element.addEventListener = (name, callback) => {
      const previous = element.listeners[name];
      element.listeners[name] = event => { previous?.(event); callback(event); };
    };
    return element;
  }
  const context = {
    setTimeout, clearTimeout,
    document: {
      getElementById: id => id === 'directTelemetryDropdown' ? root : id === 'executionMode' ? status : null,
      querySelector: () => null,
      createElement,
      createElementNS: (_, tag) => createElement(tag),
      addEventListener() {}
    },
    SCPI: {
      i18n: {t: translate, resolveSpec: (spec, fallback) => translate(spec.key, spec.fallback ?? fallback),
        onChange: callback => localeListeners.push(callback)},
      util: {onDocumentReady: callback => {ready = callback;}, debounce: callback => callback},
      bus: {on: callback => {receive = callback;}}
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'directTelemetryAction' ? selection : undefined),
      value => writes.push([key, value])
    ]}
  };
  const jsRoot = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js');
  vm.runInNewContext(fs.readFileSync(path.join(jsRoot, 'src', 'sc-dropdown.js'), 'utf8'), context);
  vm.runInNewContext(fs.readFileSync(path.join(jsRoot, ...(generated ? [] : ['src']), 'pi-function-key.js'), 'utf8'), context);
  await ready();
  const actions = [{value: 'wave', text: 'Wave', group: 'Emotes', available: false}];
  receive({directTelemetryActions: actions});
  await new Promise(resolve => setTimeout(resolve, 250));
  const input = root.querySelector('.pi-dropdown__search');
  if (edit !== null) {
    input.value = edit;
    input.dispatch('input');
  }
  input.selectionStart = 1;
  input.selectionEnd = 2;
  input.selectionDirection = 'backward';
  root.classList.add('pi-dropdown--open');
  locale = 'de';
  localeListeners.forEach(callback => callback());
  const selectedCaption = selection === 'wave' ? 'Wave (Nicht verfügbar)'
    : selection === '' ? captions.de['PropertyInspector.Telemetry.DirectActionNone'] : '';
  assert.equal(input.value, edit === null ? selectedCaption : edit);
  assert.equal(root.classList.contains('pi-dropdown--open'), true);
  if (edit !== null) {
    assert.equal(input.selectionStart, 1);
    assert.equal(input.selectionEnd, 2);
    assert.equal(input.selectionDirection, 'backward');
  }
  const menu = root.querySelector('.pi-dropdown__menu');
  if (edit === 'Wave (Unavailable)') {
    assert.equal(menu.children[0].className, 'pi-dropdown__empty-state');
  } else {
    assert.ok(menu.children.some(child => child.querySelector('.pi-dropdown__option-label')?.textContent === 'Wave (Nicht verfügbar)'));
  }
  if (edit === null || edit === '')
    assert.ok(menu.children.some(child => child.querySelector('.pi-dropdown__option-label')?.textContent === captions.de['PropertyInspector.Telemetry.DirectActionNone']));
  input.dispatch('blur');
  assert.equal(input.value, selectedCaption);
  assert.deepEqual(writes, []);
  assert.equal(actions[0].text, 'Wave');
});
}

test(`${generated ? 'generated' : 'source'} adaptive telemetry and its image are opt-in`, async () => {
  const enabled = new Element();
  const instrument = new Element();
  const summary = new Element();
  const writes = [];
  const elements = new Map([['telemetryDisplayEnabled', enabled], ['instrumentStyle', instrument], ['summaryTelemetry', summary]]);
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI_ADAPTIVE_TELEMETRY: true,
    SCPI: {util: {onDocumentReady: callback => callback()}, bus: {on: callback => {receive = callback;}}},
    document: {getElementById: id => elements.get(id)},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'selection' ? 'field:health' : undefined),
      value => writes.push([key, value])
    ]}
  });
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(enabled.checked, false);
  assert.equal(instrument.checked, false);
  assert.equal(summary.textContent, 'Off');
  enabled.checked = true;
  enabled.dispatch('change');
  assert.equal(summary.textContent, 'field:health');
  receive({options: [{value: 'field:health', text: 'Health'}]});
  assert.equal(summary.textContent, 'Health');
  assert.deepEqual(writes, [['telemetryDisplayEnabled', true]]);
});

test(`${generated ? 'generated' : 'source'} conditional rules can add conditions and insert a field value`, async () => {
  const root = new Element('div');
  const add = new Element('button');
  const enabled = new Element('input');
  const summary = new Element();
  const elements = new Map([['telemetryRules', root], ['addTelemetryRule', add], ['telemetryRulesEnabled', enabled], ['summaryRules', summary]]);
  const writes = [];
  let ready;
  let receive;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => elements.get(id), createElement: tag => new Element(tag)},
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}}
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  receive({options: [{value: 'field:health', group: 'Vehicle', text: 'Health'}]});
  assert.equal(enabled.checked, false);
  assert.equal(summary.textContent, 'Off');
  enabled.checked = true;
  enabled.dispatch('change');
  assert.equal(summary.textContent, 'On: 0');
  add.dispatch('click');
  assert.equal(summary.textContent, 'On: 1');
  let field = root.querySelectorAll('select[data-rule-field]')[0];
  field.value = 'field:health';
  field.dispatch('change');
  let section = root.children[0];
  let row = section.children.find(child => child.tagName === 'div' && child.className === 'pi-section');
  let insert = row.children.find(child => child.textContent === 'Insert value in title');
  insert.dispatch('click');
  section = root.children[0];
  const titleInput = section.children.find(child => child.placeholder === 'Title when matched');
  titleInput.value = 'Live {field:health}';
  titleInput.dispatch('input');
  receive({options: [{value: 'field:health', group: 'Vehicle', text: 'Updated health'}]});
  assert.equal(titleInput.value, 'Live {field:health}');
  assert.equal(section.children.includes(titleInput), true);
  titleInput.dispatch('change');
  section = root.children[0];
  const match = section.children.find(child => child.tagName === 'select');
  match.value = 'any';
  match.dispatch('change');
  section = root.children[0];
  section.children.find(child => child.textContent === 'Add condition').dispatch('click');
  assert.equal(root.querySelectorAll('select[data-rule-field]').length, 2);
  let saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[0].text, 'Live {field:health}');
  assert.equal(saved[0].match, 'any');
  assert.equal(saved[0].conditions[0].field, 'field:health');
  assert.equal(saved[0].conditions.length, 2);
  add.dispatch('click');
  root.children[1].children.find(child => child.textContent === 'Up').dispatch('click');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[0].text, '');
  assert.equal(saved[1].text, 'Live {field:health}');
  row = root.children[1].children.find(child => child.tagName === 'div' && child.className === 'pi-section');
  row.children.find(child => child.textContent === 'Remove').dispatch('click');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[1].conditions.length, 1);
});

test(`${generated ? 'generated' : 'source'} dial mode switches its controls without changing the saved caption mode`, async () => {
  const ids = ['telemetryDialMode', 'telemetryDialOptions', 'telemetryCaptionOptions', 'telemetryCaptionLabel', 'summaryTelemetry'];
  const elements = new Map(ids.map(id => [id, new Element()]));
  const writes = [];
  let ready;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => elements.get(id), createElement: tag => new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(undefined),
      value => writes.push([key, value])
    ]}
  });
  await ready();
  assert.equal(elements.get('summaryTelemetry').textContent, 'Off');
  assert.equal(elements.get('telemetryDialOptions').hidden, true);
  assert.equal(elements.get('telemetryCaptionOptions').hidden, false);
  const mode = elements.get('telemetryDialMode');
  mode.checked = true;
  mode.dispatch('change');
  assert.equal(elements.get('telemetryDialOptions').hidden, false);
  assert.equal(elements.get('telemetryCaptionOptions').hidden, true);
  assert.equal(elements.get('telemetryCaptionLabel').hidden, true);
  assert.equal(elements.get('summaryTelemetry').textContent, 'Telemetry dial mode (bindings inactive)');
  assert.deepEqual(writes, [['telemetryDialMode', true]]);
});

test(`${generated ? 'generated' : 'source'} cockpit design restores and saves independently of dial mode`, async () => {
  const design = new Element('select');
  const enabled = new Element('input');
  const mode = new Element('input');
  const options = new Element('div');
  const elements = new Map([['dialInstrumentDesign', design], ['telemetryDisplayEnabled', enabled],
    ['telemetryDialMode', mode], ['dialInstrumentOptions', options]]);
  const writes = [];
  let ready;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => elements.get(id)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'dialInstrumentDesign' ? 'compass' : undefined),
      value => writes.push([key, value])
    ]}
  });
  await ready();
  assert.equal(design.value, 'compass');
  assert.equal(options.hidden, true);
  enabled.checked = true;
  enabled.dispatch('change');
  assert.equal(options.hidden, false);
  enabled.checked = false;
  enabled.dispatch('change');
  mode.checked = true;
  mode.dispatch('change');
  assert.equal(options.hidden, false);
  design.value = 'vertical';
  design.dispatch('change');
  assert.deepEqual(writes, [['telemetryDisplayEnabled', true], ['telemetryDisplayEnabled', false],
    ['telemetryDialMode', true], ['dialInstrumentDesign', 'vertical']]);
});

test(`${generated ? 'generated' : 'source'} direct toggle controls retain their settings and default to no instrument`, async () => {
  const ids = ['directTelemetryToggle', 'toggleTelemetryAppearance', 'toggleShowLabel',
    'toggleShowValue', 'toggleInstrumentStyle', 'summaryToggleMode', 'summaryToggleState', 'summaryFunction'];
  const elements = new Map(ids.map(id => [id, new Element()]));
  const writes = [];
  let ready;
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => elements.get(id), querySelector: () => null},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'showValue' ? false : undefined),
      value => writes.push([key, value])
    ]}
  });
  await ready();
  assert.equal(elements.get('directTelemetryToggle').checked, false);
  assert.equal(elements.get('summaryToggleMode').textContent, 'Keybinding');
  assert.equal(elements.get('summaryToggleState').textContent, 'Local state');
  assert.equal(elements.get('toggleTelemetryAppearance').hidden, true);
  assert.equal(elements.get('toggleShowLabel').checked, true);
  assert.equal(elements.get('toggleShowValue').checked, false);
  assert.equal(elements.get('toggleInstrumentStyle').checked, false);
  const direct = elements.get('directTelemetryToggle');
  direct.checked = true;
  direct.dispatch('change');
  assert.equal(elements.get('toggleTelemetryAppearance').hidden, false);
  elements.get('toggleInstrumentStyle').checked = true;
  elements.get('toggleInstrumentStyle').dispatch('change');
  assert.deepEqual(writes, [['directTelemetryToggle', true], ['instrumentStyle', true]]);
});

test(`${generated ? 'generated' : 'source'} instrument design restores and saves without telemetry`, async () => {
  const design = new Element('select');
  let ready;
  const writes = [];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-function-key.js'] : ['src', 'pi-function-key.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'instrumentDesign' ? design : null, querySelector: () => null},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'instrumentDesign' ? 'digital' : undefined),
      value => writes.push([key, value])
    ]}
  });
  await ready();
  assert.equal(design.value, 'digital');
  design.value = 'gauge';
  design.dispatch('change');
  assert.deepEqual(writes, [['instrumentDesign', 'gauge']]);
});

test(`${generated ? 'generated' : 'source'} rule press actions remain optional and persist both action kinds`, async () => {
  const root = new Element('div');
  const elements = new Map([['telemetryRules', root]]);
  const writes = [];
  let ready;
  let receive;
  const stored = [{match: 'all', text: 'Ready', conditions: [
    {field: 'field:health', operator: 'gt', value: '0'}
  ]}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {
      getElementById: id => elements.get(id),
      createElement: tag => new Element(tag)
    },
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      bus: {on: callback => {receive = callback;}}
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  receive({ruleFunctions: [{value: 'action-flight', text: 'Flight ready', group: 'Flight'}]});
  receive({directTelemetryActions: [{value: 'wave', text: 'Wave', group: 'Emotes'}]});
  const actionType = () => root.children[0].children.find(child =>
    child.className === 'pi-picker-row' && child.children[0]?.textContent === 'Press action').children[1];
  const actionValue = () => root.children[0].children.filter(child => child.tagName === 'select')[1];
  assert.equal(actionType().value, '');
  assert.equal(actionValue().disabled, true);
  assert.equal(actionValue().hidden, true);

  actionType().value = 'function';
  actionType().dispatch('change');
  assert.equal(actionValue().hidden, false);
  actionValue().value = 'action-flight';
  actionValue().dispatch('change');
  let saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0];
  assert.equal(saved.pressActionType, 'function');
  assert.equal(saved.pressActionValue, 'action-flight');

  actionType().value = 'telemetry';
  actionType().dispatch('change');
  actionValue().value = 'wave';
  actionValue().dispatch('change');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0];
  assert.equal(saved.pressActionType, 'telemetry');
  assert.equal(saved.pressActionValue, 'wave');

  actionType().value = '';
  actionType().dispatch('change');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0];
  assert.equal(saved.pressActionType, '');
  assert.equal(saved.pressActionValue, '');
  assert.equal(actionValue().hidden, true);
});

test(`${generated ? 'generated' : 'source'} rule pickers retain legacy labels and save distinct function IDs`, async () => {
  const root = new Element('div');
  let ready;
  let receive;
  const writes = [];
  const stored = [{pressActionType: 'function', pressActionValue: 'old',
    pressActions: [{type: 'function', value: 'old', delayMs: 0}], conditions: []}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'telemetryRules' ? root : null, createElement: tag => new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}, bus: {on: callback => {receive = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  receive({ruleFunctions: [
    {value: 'v2|old|flight', legacyValue: 'old', text: 'Old action', group: 'Flight'},
    {value: 'v2|shared|flight', text: 'Shared', group: 'Flight'},
    {value: 'v2|shared|vehicle', text: 'Shared', group: 'Vehicle'}
  ]});
  const selects = [];
  const collect = node => {
    if (node.tagName === 'select') selects.push(node);
    for (const child of node.children) collect(child);
  };
  collect(root);
  const saved = selects.filter(select => select.children.some(child => child.value === 'old'));
  assert.equal(saved.length, 2);
  for (const select of saved) {
    assert.equal(select.children.find(child => child.value === 'old').textContent, 'Flight / Old action');
    assert.equal(select.value, 'old');
  }
  saved[0].value = 'v2|shared|vehicle';
  saved[0].dispatch('change');
  assert.equal(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActionValue, 'v2|shared|vehicle');
  selects.length = 0;
  collect(root);
  const sequenceSelect = selects.find(select => select.children.some(child => child.value === 'old'));
  sequenceSelect.value = 'v2|shared|flight';
  sequenceSelect.dispatch('change');
  assert.equal(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActions[0].value, 'v2|shared|flight');
});

test(`${generated ? 'generated' : 'source'} locale changes rerender rule labels without losing unfinished edits`, async () => {
  const root = new Element('div');
  const elements = new Map([['telemetryRules', root]]);
  let locale = 'en';
  let onLocaleChange;
  let ready;
  const stored = [{match: 'all', text: 'Ready', conditions: [
    {field: 'field:health', operator: 'gt', value: '0'}
  ]}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {
      getElementById: id => elements.get(id),
      createElement: tag => new Element(tag)
    },
    SCPI: {
      util: {onDocumentReady: callback => {ready = callback;}},
      i18n: {
        t: key => `${locale}:${key.split('.').at(-1)}`,
        onChange: callback => {onLocaleChange = callback;}
      }
    },
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      () => {}
    ]}
  });
  await ready();
  const findTitle = () => root.children[0].children.find(child => child.tagName === 'input');
  const findConditionValue = () => root.children[0].children
    .find(child => child.tagName === 'div' && child.className === 'pi-section').children.find(child => child.tagName === 'input');
  findTitle().value = 'Unsaved title';
  findTitle().dispatch('input');
  findConditionValue().value = '42';
  findConditionValue().dispatch('input');
  locale = 'fr';
  onLocaleChange();
  assert.equal(findTitle().value, 'Unsaved title');
  assert.equal(findConditionValue().value, '42');
  assert.equal(root.children[0].children.find(child => child.className === 'pi-picker-row' &&
    child.children[0]?.textContent === 'fr:RulePressAction').children[0].textContent, 'fr:RulePressAction');
});

test(`${generated ? 'generated' : 'source'} rule accent restores and can return to automatic`, async () => {
  const root = new Element('div');
  const writes = [];
  let ready;
  const stored = [{match: 'all', text: 'Status', accent: 'danger',
    conditions: [{field: 'field:health', operator: 'lt', value: '20'}]}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'telemetryRules' ? root : null, createElement: tag => new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  const accent = root.children[0].children.find(child =>
    child.className === 'pi-picker-row' && child.children[0]?.textContent === 'Instrument accent').children[1];
  assert.equal(accent.value, 'danger');
  accent.value = '';
  accent.dispatch('change');
  const saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[0].accent, '');
  assert.equal(saved[0].conditions[0].field, 'field:health');
});

test(`${generated ? 'generated' : 'source'} rule sequences stay open and persist ordered actions`, async () => {
  const root = new Element('div');
  const writes = [];
  let ready;
  const stored = [{text: 'Warning', conditions: [{field: 'field:health', operator: 'lt', value: '20'}]}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'telemetryRules' ? root : null, createElement: tag => new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  const sequence = () => root.children[0].children.find(child => child.tagName === 'details');
  sequence().open = true;
  sequence().children.find(child => child.textContent === 'Add step').dispatch('click');
  assert.equal(sequence().open, true);
  let row = sequence().children.find(child => child.className === 'pi-section');
  let selects = row.children.filter(child => child.tagName === 'select');
  selects[1].value = 'flight';
  selects[1].dispatch('change');
  row = sequence().children.find(child => child.className === 'pi-section');
  const delay = row.children.find(child => child.tagName === 'label').children[1];
  delay.value = '150';
  delay.dispatch('change');
  sequence().children.find(child => child.textContent === 'Add step').dispatch('click');
  const rows = sequence().children.filter(child => child.className === 'pi-section');
  selects = rows[1].children.filter(child => child.tagName === 'select');
  selects[0].value = 'telemetry';
  selects[0].dispatch('change');
  let saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActions;
  assert.deepEqual(saved, [
    {type: 'function', value: 'flight', delayMs: 150},
    {type: 'telemetry', value: '', delayMs: 0}
  ]);
  sequence().children.filter(child => child.className === 'pi-section')[1]
    .children.find(child => child.textContent === 'Up').dispatch('click');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActions;
  assert.equal(saved[0].type, 'telemetry');
  assert.equal(saved[1].value, 'flight');
  sequence().children.filter(child => child.className === 'pi-section')[0]
    .children.find(child => child.textContent === 'Remove').dispatch('click');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActions;
  assert.equal(saved.length, 1);
  for (let i = 0; i < 7; i++)
    sequence().children.find(child => child.textContent === 'Add step').dispatch('click');
  assert.equal(sequence().children.find(child => child.textContent === 'Add step').disabled, true);
});

test(`${generated ? 'generated' : 'source'} malformed rule sequences survive unrelated edits until cleared`, async () => {
  for (const invalid of [null, 'invalid', [42]]) {
    const root = new Element('div');
    const writes = [];
    let ready;
    const stored = [{text: 'Warning', pressActions: invalid,
      conditions: [{field: 'field:health', operator: 'lt', value: '20'}]}];
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
      document: {getElementById: id => id === 'telemetryRules' ? root : null, createElement: tag => new Element(tag)},
      SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
      SDPIComponents: {useSettings: key => [
        () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
        value => writes.push([key, JSON.parse(JSON.stringify(value))])
      ]}
    });
    await ready();
    const title = root.children[0].children.find(child => child.placeholder === 'Title when matched');
    title.value = 'Updated';
    title.dispatch('input');
    title.dispatch('change');
    assert.deepEqual(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActions, invalid);
    const sequence = root.children[0].children.find(child => child.tagName === 'details');
    if (Array.isArray(invalid))
      sequence.children.find(child => child.className === 'pi-section')
        .children.find(child => child.textContent === 'Remove').dispatch('click');
    else
      sequence.children.find(child => child.textContent === 'Clear sequence').dispatch('click');
    assert.deepEqual(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].pressActions, []);
  }
});

test(`${generated ? 'generated' : 'source'} rule image and blink are optional and persist`, async () => {
  const root = new Element('div');
  const writes = [];
  let ready;
  const stored = [{text: 'Warning', conditions: [{field: 'field:health', operator: 'lt', value: '20'}]}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'telemetryRules' ? root : null, createElement: tag => new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  const blink = () => root.children[0].children.find(child =>
    child.children.some(item => item.textContent === 'Blink generated title')).children[0];
  const image = () => root.children[0].children.find(child =>
    child.children.some(item => item.accept === '.png,.jpg,.jpeg'));
  assert.equal(blink().checked, false);
  assert.equal(image().children.find(child => child.type === 'text').value, '');
  blink().checked = true;
  blink().dispatch('change');
  const pathInput = image().children.find(child => child.type === 'text');
  pathInput.value = 'C:\\icons\\warning.png';
  pathInput.dispatch('input');
  pathInput.dispatch('change');
  let rule = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0];
  assert.equal(rule.blink, true);
  assert.equal(rule.imagePath, 'C:\\icons\\warning.png');
  image().children.find(child => child.textContent === 'Clear image').dispatch('click');
  rule = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0];
  assert.equal(rule.imagePath, '');
  assert.equal(rule.blink, true);
});

test(`${generated ? 'generated' : 'source'} selected rule images are embedded and survive settings serialization`, async () => {
  const root = new Element('div');
  const writes = [];
  let ready;
  const data = 'data:image/png;base64,iVBORw0KGgo=';
  const canvas = () => Object.assign(new Element('canvas'), {
    getContext: () => ({drawImage() {}}),
    toDataURL: () => data
  });
  class FileReaderStub {
    readAsDataURL() { this.result = data; this.onload(); }
  }
  class ImageStub {
    constructor() { this.naturalWidth = 400; this.naturalHeight = 200; }
    set src(value) { this.onload(); }
  }
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => id === 'telemetryRules' ? root : null,
      createElement: tag => tag === 'canvas' ? canvas() : new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? [{imagePath: 'C:\\old.png', conditions: []}] : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]},
    FileReader: FileReaderStub, Image: ImageStub
  });
  await ready();
  const image = () => root.children[0].children.find(child =>
    child.children.some(item => item.accept === '.png,.jpg,.jpeg'));
  let input = image().children.find(child => child.type === 'file');
  input.files = [{size: 100}];
  input.dispatch('change');
  await Promise.resolve();
  const rule = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0];
  assert.equal(rule.imagePath, data);
  assert.equal(image().children.find(child => child.type === 'text').value, 'Image embedded in profile');
  assert.equal(image().children.find(child => child.type === 'text').readOnly, true);
  input = image().children.find(child => child.type === 'file');
  input.files = [{size: 8 * 1024 * 1024 + 1}];
  input.dispatch('change');
  await Promise.resolve();
  assert.match(image().children.find(child => child.attributes.role === 'status').textContent, /too large/);
  assert.equal(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].imagePath, data);
  image().children.find(child => child.textContent === 'Clear image').dispatch('click');
  assert.equal(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].imagePath, '');
});

test(`${generated ? 'generated' : 'source'} rule sounds are optional, persist, move and clear`, async () => {
  const root = new Element('div');
  const add = new Element('button');
  const writes = [];
  let ready;
  const stored = [{match: 'all', text: 'Status',
    conditions: [{field: 'field:health', operator: 'lt', value: '20'}]}];
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    document: {getElementById: id => ({telemetryRules: root, addTelemetryRule: add})[id],
      createElement: tag => new Element(tag)},
    SCPI: {util: {onDocumentReady: callback => {ready = callback;}}},
    SDPIComponents: {useSettings: key => [
      () => Promise.resolve(key === 'telemetryRules' ? stored : undefined),
      value => writes.push([key, JSON.parse(JSON.stringify(value))])
    ]}
  });
  await ready();
  const soundRow = section => section.children.find(child =>
    child.children.some(item => item.type === 'file' && item.accept === '.wav,.mp3'));
  let row = soundRow(root.children[0]);
  assert.equal(row.children.find(child => child.type === 'text').placeholder, 'No sound');
  assert.equal(row.children.find(child => child.textContent === 'Clear sound').disabled, true);
  let input = row.children.find(child => child.type === 'file');
  input.value = 'C:\\fakepath\\alert.wav';
  input.files = [{name: 'alert.wav'}];
  input.dispatch('change');
  assert.equal(writes.length, 0);
  assert.equal(root.children[0].children.find(child => child.getAttribute('role') === 'status').textContent,
    'Could not read the file path. Enter it manually.');
  const manual = row.children.find(child => child.type === 'text');
  manual.value = 'C:\\sounds\\manual.wav';
  manual.dispatch('input');
  manual.dispatch('change');
  assert.equal(writes.filter(([key]) => key === 'telemetryRules').at(-1)[1][0].soundPath,
    'C:\\sounds\\manual.wav');
  row = soundRow(root.children[0]);
  input = row.children.find(child => child.type === 'file');
  input.files = [{path: 'C:\\sounds\\alert.wav'}];
  input.dispatch('change');
  let saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[0].soundPath, 'C:\\sounds\\alert.wav');
  assert.equal(soundRow(root.children[0]).children.find(child => child.type === 'text').value,
    'C:\\sounds\\alert.wav');
  add.dispatch('click');
  root.children[1].children.find(child => child.textContent === 'Up').dispatch('click');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[1].soundPath, 'C:\\sounds\\alert.wav');
  row = soundRow(root.children[1]);
  row.children.find(child => child.textContent === 'Clear sound').dispatch('click');
  saved = writes.filter(([key]) => key === 'telemetryRules').at(-1)[1];
  assert.equal(saved[1].soundPath, '');
  assert.equal(saved[1].conditions[0].field, 'field:health');
});

test(`${generated ? 'generated' : 'source'} telemetry dropdown keeps the selection and searches groups`, async () => {
  const {root, document, dropdown} = createDropdown({}, generated);
  dropdown.setItems([
    {text: 'State / Uec Balance', value: 'balance', group: 'Actor'},
    {text: 'Flight / Speed', value: 'speed', group: 'Vehicle'}
  ]);
  dropdown.setSelectedValue('speed');

  const input = root.querySelector('.pi-dropdown__search');
  const toggle = root.querySelector('.pi-dropdown__toggle');
  const menu = root.querySelector('.pi-dropdown__menu');
  assert.equal(input.value, 'Flight / Speed');

  toggle.dispatch('click');
  assert.equal(menu.children.filter(item => item.className === 'pi-dropdown__option').length, 2);
  input.value = 'actor';
  input.dispatch('input');
  assert.deepEqual(menu.children.map(item => item.textContent || item.children[0]?.textContent), ['Actor', 'State / Uec Balance']);

  const option = menu.children[1];
  option.dispatch('mousedown');
  input.dispatch('blur');
  assert.equal(dropdown.isOpen(), true);
  option.dispatch('click');
  await new Promise(resolve => setTimeout(resolve, 210));
  input.dispatch('blur');
  assert.equal(input.value, 'State / Uec Balance');
  document.listeners.click({target: new Element()});
  assert.equal(input.value, 'State / Uec Balance');
});

test(`${generated ? 'generated' : 'source'} nested search uses the inspector width and shows a long selected label`, () => {
  let resize;
  let disconnected = false;
  class ResizeObserverStub {
    constructor(callback) { resize = callback; }
    observe() {}
    disconnect() { disconnected = true; }
  }
  const {root, document, dropdown} = createDropdown({}, generated, {ResizeObserver: ResizeObserverStub});
  document.documentElement = {clientWidth: 320, clientHeight: 500};
  root.closest = () => ({getBoundingClientRect: () => ({left: 0, right: 320})});
  root.getBoundingClientRect = () => ({left: 80, right: 200, top: 100, bottom: 136, width: 120});
  const input = root.querySelector('.pi-dropdown__search');
  input.clientWidth = 0;
  input.scrollWidth = 300;
  const label = 'A long function description with details needed to identify the action';
  dropdown.setItems([{text: label, value: 'long'}]);
  dropdown.setSelectedValue('long');
  const preview = root.querySelector('.pi-dropdown__selection-preview');
  assert.equal(preview.hidden, true);
  input.clientWidth = 100;
  resize();
  assert.equal(preview.hidden, false);
  assert.equal(preview.textContent, label);
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  const menu = root.querySelector('.pi-dropdown__menu');
  assert.equal(menu.style.width, '304px');
  assert.equal(menu.style.left, '8px');
  assert.equal(menu.style.top, '140px');
  assert.equal(menu.children[0].children[0].textContent, label);
  menu.children[0].dispatch('click');
  assert.equal(input.value, label);
  assert.equal(preview.hidden, false);
  input.scrollWidth = 100;
  dropdown.setSelectedValue('long');
  assert.equal(preview.hidden, true);
  dropdown.dispose();
  assert.equal(disconnected, true);
});

test(`${generated ? 'generated' : 'source'} dropdown changes direction and cleans up scroll listener`, () => {
  const listeners = new Map();
  const {root, document, dropdown} = createDropdown({}, generated, {
    addEventListener: (name, callback) => listeners.set(name, callback),
    removeEventListener: name => listeners.delete(name)
  });
  document.documentElement = {clientWidth: 320, clientHeight: 500};
  let bounds = {left: 20, right: 300, top: 440, bottom: 470};
  root.getBoundingClientRect = () => bounds;
  dropdown.setItems([{text: 'One', value: 'one'}]);
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  const menu = root.querySelector('.pi-dropdown__menu');
  assert.equal(menu.style.bottom, '64px');
  assert.equal(menu.style.top, 'auto');
  bounds = {left: 20, right: 300, top: 20, bottom: 50};
  listeners.get('scroll')({target: document});
  assert.equal(menu.style.top, '54px');
  assert.equal(menu.style.bottom, 'auto');
  bounds = {left: 20, right: 300, top: -50, bottom: -20};
  listeners.get('scroll')({target: document});
  assert.equal(dropdown.isOpen(), false);
  assert.equal(listeners.has('scroll'), false);
  dropdown.dispose();
});

test(`${generated ? 'generated' : 'source'} normal dropdown height is capped even with abundant space`, () => {
  const {root, document, dropdown} = createDropdown({}, generated);
  document.documentElement = {clientWidth: 320, clientHeight: 900};
  root.getBoundingClientRect = () => ({left: 20, right: 300, top: 20, bottom: 50});
  const menu = root.querySelector('.pi-dropdown__menu');
  menu.scrollHeight = 1000;
  dropdown.setItems([{text: 'One', value: 'one'}]);
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  assert.equal(menu.style.maxHeight, '300px');
  dropdown.dispose();
});

test(`${generated ? 'generated' : 'source'} theme dropdown can use extra available space`, () => {
  const {root, document, dropdown} = createDropdown({rootId: 'themeDropdown'}, generated);
  root.id = 'themeDropdown';
  document.documentElement = {clientWidth: 320, clientHeight: 900};
  root.getBoundingClientRect = () => ({left: 20, right: 300, top: 20, bottom: 50});
  const menu = root.querySelector('.pi-dropdown__menu');
  menu.scrollHeight = 600;
  dropdown.setItems([{text: 'One', value: 'one'}]);
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  assert.equal(menu.style.maxHeight, '846px');
  dropdown.dispose();
});

test(`${generated ? 'generated' : 'source'} offscreen dropdown does not retain a scroll listener`, () => {
  const listeners = new Map();
  const {root, document, dropdown} = createDropdown({}, generated, {
    addEventListener: (name, callback) => listeners.set(name, callback),
    removeEventListener: name => listeners.delete(name)
  });
  document.documentElement = {clientWidth: 320, clientHeight: 500};
  root.getBoundingClientRect = () => ({left: 20, right: 300, top: -50, bottom: -20});
  dropdown.setItems([{text: 'One', value: 'one'}]);
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  assert.equal(dropdown.isOpen(), false);
  assert.equal(listeners.has('scroll'), false);
  dropdown.dispose();
});

test(`${generated ? 'generated' : 'source'} delayed search does not reopen a blurred dropdown`, async () => {
  const {root, dropdown} = createDropdown({}, generated, {
    debounce: (callback, delay) => {
      let timer;
      return event => { clearTimeout(timer); timer = setTimeout(() => callback(event), delay); };
    }
  });
  dropdown.setItems([{text: 'Health', value: 'health'}, {text: 'Speed', value: 'speed'}]);
  dropdown.setSelectedValue('health');
  const input = root.querySelector('.pi-dropdown__search');
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  input.value = 'Spe';
  input.dispatch('input');
  input.dispatch('blur');
  assert.equal(dropdown.isOpen(), false);
  await new Promise(resolve => setTimeout(resolve, 200));
  assert.equal(dropdown.isOpen(), false);
  assert.equal(input.value, 'Health');
  dropdown.dispose();
});

test(`${generated ? 'generated' : 'source'} recent selection does not prevent subsequent blur`, async () => {
  const {root, dropdown} = createDropdown({}, generated, {
    debounce: (callback, delay) => {
      let timer;
      return event => { clearTimeout(timer); timer = setTimeout(() => callback(event), delay); };
    }
  });
  dropdown.setItems([{text: 'Health', value: 'health'}, {text: 'Speed', value: 'speed'}]);
  const input = root.querySelector('.pi-dropdown__search');
  root.querySelector('.pi-dropdown__toggle').dispatch('click');
  const option = root.querySelector('.pi-dropdown__menu').children[0];
  option.dispatch('mousedown');
  option.dispatch('click');
  input.value = 'Spe';
  input.dispatch('input');
  input.dispatch('blur');
  await new Promise(resolve => setTimeout(resolve, 200));
  assert.equal(dropdown.isOpen(), false);
  assert.equal(input.value, 'Health');
  dropdown.dispose();
});

test(`${generated ? 'generated' : 'source'} telemetry picker marks unsupported actions without hiding selections`, () => {
  let options;
  let receive;
  let items;
  const SCPI = {
    i18n: {t: (_, fallback) => fallback},
    bus: {on: callback => { receive = callback; }},
    ui: {dropdown: {initDropdown(value) {
      options = value;
      return {setItems: value => { items = value; }, setLoading() {}, setSelectedValue() {}};
    }}}
  };
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['pi-telemetry.js'] : ['src', 'pi-telemetry.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), {
    SCPI,
    document: {getElementById: () => null},
    SDPIComponents: {useSettings: () => [() => Promise.resolve('lights'), () => {}]}
  });
  receive({options: [{value: 'lights', text: 'Lights', available: false}]});
  assert.equal(items[0].value, 'lights');
  assert.equal(options.getText(items[0]), 'Lights (Unavailable)');
  assert.equal(options.getText({text: 'Lights', available: true}), 'Lights');
  assert.equal(options.getText({text: 'Lights', available: null}), 'Lights');
});
}

test('ordinary searchable dropdown still clears its search on blur', () => {
  const {root, dropdown} = createDropdown({displaySelectedInInput: false, searchGroups: false});
  dropdown.setItems([{text: 'Speed', value: 'speed', group: 'Vehicle'}]);
  dropdown.setSelectedValue('speed');
  const input = root.querySelector('.pi-dropdown__search');
  input.value = 'unselected text';
  input.dispatch('blur');
  assert.equal(input.value, '');
});

test('all supported locales define adaptive press-action and touch-strip labels', () => {
  for (const locale of ['en', 'de', 'fr', 'es']) {
    const data = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', `${locale}.json`), 'utf8'));
    const inspector = data.Localization.PropertyInspector;
    for (const value of [
      inspector.Telemetry.RulePressActionHelp,
      inspector.Telemetry.RulePressAction,
      inspector.Telemetry.RuleActionFunction,
      inspector.Telemetry.RuleActionTelemetry,
      inspector.Telemetry.RuleChooseFunction,
      inspector.Telemetry.RuleChooseTelemetry,
      inspector.DialAction.TouchStripText,
      inspector.ControlPanel.AgentExport.DialogTitle
    ]) assert.equal(typeof value, 'string', `${locale} translation must exist`);
  }
});
