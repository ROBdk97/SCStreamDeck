const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

class Element {
  constructor() {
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
}

function createDropdown(overrides = {}, generated = false) {
  const root = new Element();
  const document = {
    listeners: {},
    getElementById: () => root,
    createElement: () => new Element(),
    createElementNS: () => new Element(),
    addEventListener(name, callback) { this.listeners[name] = callback; }
  };
  const context = {document, setTimeout, clearTimeout, SCPI: {}};
  const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
    ...(generated ? ['sc-components.js'] : ['src', 'sc-dropdown.js']));
  vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
  if (context.SCPI.util) context.SCPI.util.debounce = callback => callback;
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
    document: {getElementById: id => id === 'showTouchTextToggle' ? toggle : null},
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
    Object.values(saved).filter(value => typeof value === 'string').map(value => ({value}))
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
  assert.deepEqual(writes, []);
});
}

test(`${generated ? 'generated' : 'source'} dial ignores stale initial settings after user edits`, async () => {
  const toggle = new Element();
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
    document: {getElementById: id => id === 'showTouchTextToggle' ? toggle : null},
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
  callbacks.rotateRightFunction('');
  toggle.checked = false;
  toggle.dispatch('change');
  for (const [key, resolve] of pending) resolve(key === 'showTouchText' ? true : 'v2|old|flight');
  await loading;
  await new Promise(resolve => setImmediate(resolve));
  assert.equal(selections.get('rotateLeftDropdown'), 'v2|new-left|flight');
  assert.equal(selections.get('rotateRightDropdown'), '');
  assert.equal(toggle.checked, false);
  assert.deepEqual(writes, [['rotateLeftFunction', 'v2|new-left|flight'], ['showTouchText', false]]);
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
      getElementById: id => id === 'executionMode' ? status : null,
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
  callbacks.function('');
  pickers.get('telemetryToggleDropdown').onSelect({value: ''});
  pending.get('function')('v2|emote_wave|player_emotes');
  await new Promise(resolve => setImmediate(resolve));
  pending.get('telemetrySelection')('field:old');
  await loading;
  assert.equal(status.textContent, '--');
  assert.equal(selections.get('telemetryToggleDropdown'), '');
  assert.deepEqual(writes, [['telemetrySelection', '']]);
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
  option.dispatch('click');
  await new Promise(resolve => setTimeout(resolve, 210));
  input.dispatch('blur');
  assert.equal(input.value, 'State / Uec Balance');
  document.listeners.click({target: new Element()});
  assert.equal(input.value, 'State / Uec Balance');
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
