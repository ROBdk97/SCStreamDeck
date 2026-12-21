const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

for (const generated of [false, true]) {
  test(`${generated ? 'generated' : 'source'} waits for the selected theme before revealing the inspector`, () => {
    let timeout;
    let receiveTheme;
    let receiveFromPlugin;
    const listeners = {};
    const link = {
      href: '', sheet: null,
      getAttribute(name) { return name === 'href' ? this.href : null; },
      addEventListener(name, callback) { (listeners[name] ??= []).push(callback); }
    };
    const document = {documentElement: {style: {}}, addEventListener() {},
      getElementById: () => link};
    const context = {
      document,
      localStorage: {getItem: () => null, setItem() {}},
      setTimeout: callback => {timeout = callback;},
      clearTimeout,
      SDPIComponents: {streamDeckClient: {sendToPropertyInspector: {
        subscribe(callback) { receiveFromPlugin = callback; }
      }}},
      SCPI: {bus: {on: callback => {receiveTheme = callback;}}}
    };
    const base = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js');
    vm.runInNewContext(fs.readFileSync(path.join(base, ...(generated ? ['sc-preload.js'] : ['src', 'sc-preload.js'])), 'utf8'), context);
    assert.equal(document.documentElement.style.visibility, 'hidden');
    assert.equal(link.href, '../css/themes/default.css');
    vm.runInNewContext(fs.readFileSync(path.join(base, ...(generated ? ['sc-components.js'] : ['src', 'sc-theme.js'])), 'utf8'), context);
    if (generated) {
      context.SCPI.bus.start();
      receiveFromPlugin({event: 'sendToPropertyInspector', payload: {selectedTheme: 'origin-starlight.css'}});
    } else {
      receiveTheme({selectedTheme: 'origin-starlight.css'});
    }
    assert.equal(document.documentElement.style.visibility, 'hidden');
    assert.equal(link.href, '../css/themes/origin-starlight.css');
    listeners.load.forEach(callback => callback());
    assert.equal(document.documentElement.style.visibility, '');
    timeout();
    assert.equal(document.documentElement.style.visibility, '');
  });

  test(`${generated ? 'generated' : 'source'} reveals the inspector if the plugin never responds`, () => {
    let timeout;
    const root = {style: {}};
    const context = {
      document: {documentElement: root, getElementById: () => ({})},
      localStorage: {getItem() { throw new Error('unavailable'); }},
      setTimeout: callback => {timeout = callback;}
    };
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? ['sc-preload.js'] : ['src', 'sc-preload.js']));
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);
    assert.equal(root.style.visibility, 'hidden');
    timeout();
    assert.equal(root.style.visibility, '');
  });
}

for (const [generated, selectedTheme] of
  ['concierge-gold.css', 'origin-starlight.css', 'terra-verdant.css', 'banu-amethyst.css', 'pyro-ember.css']
    .flatMap(theme => [[false, theme], [true, theme]])) {
  test(`${generated ? 'generated' : 'source'} theme sync applies ${selectedTheme}`, () => {
    const themeLink = {href: ''};
    const storage = new Map();
    let receiveFromPlugin;
    const streamDeckClient = {
      send() {},
      sendToPropertyInspector: {
        subscribe(callback) {
          receiveFromPlugin = callback;
        }
      }
    };
    const context = {
      document: {
        addEventListener() {},
        getElementById: id => id === 'pi-theme-styles' ? themeLink : null
      },
      localStorage: {
        setItem(key, value) {
          storage.set(key, value);
        }
      },
      SDPIComponents: {streamDeckClient},
      setTimeout,
      clearTimeout
    };
    let receiveTheme;
    if (!generated) {
      context.SCPI = {bus: {on: callback => { receiveTheme = callback; }}};
    }
    const script = path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector', 'js',
      ...(generated ? ['sc-components.js'] : ['src', 'sc-theme.js']));
    vm.runInNewContext(fs.readFileSync(script, 'utf8'), context);

    if (generated) {
      context.SCPI.bus.start();
      receiveFromPlugin({event: 'sendToPropertyInspector', payload: {selectedTheme}});
    } else {
      receiveTheme({selectedTheme});
    }

    assert.equal(themeLink.href, `../css/themes/${selectedTheme}`);
    assert.equal(storage.get('scsd.selectedTheme'), selectedTheme);
  });
}

for (const [theme, expectedAccent] of [
  ['origin-starlight', [255, 255, 255]], ['terra-verdant', [0, 255, 0]],
  ['banu-amethyst', [127, 0, 255]], ['pyro-ember', [255, 127, 0]],
  ['crimson-corsair', [255, 0, 0]], ['concierge-gold', [255, 255, 0]],
  ['default', [0, 255, 255]]
]) {
  test(`${theme} uses its requested instrument accent`, () => {
    const css = fs.readFileSync(path.join(__dirname, '..', '..', 'PluginCore', 'PropertyInspector',
      'css', 'themes', `${theme}.css`), 'utf8');
    const color = name => {
      const match = css.match(new RegExp(`--${name}:\\s*(?:rgb\\()?\\s*(\\d+),\\s*(\\d+),\\s*(\\d+)`));
      assert.ok(match, `Missing ${name}`);
      return match.slice(1).map(Number);
    };
    assert.deepEqual(color('theme-accent-rgb'), expectedAccent);
    if (!['origin-starlight', 'terra-verdant', 'banu-amethyst', 'pyro-ember'].includes(theme)) return;
    const luminance = rgb => rgb.map(value => {
      const channel = value / 255;
      return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
    }).reduce((sum, channel, index) => sum + channel * [0.2126, 0.7152, 0.0722][index], 0);
    const contrast = (a, b) => {
      const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
      return (light + 0.05) / (dark + 0.05);
    };
    for (const background of ['theme-surface-0-rgb', 'theme-surface-1-rgb', 'theme-surface-2-rgb']) {
      const textColors = theme === 'origin-starlight'
        ? ['color-text-primary', 'color-text-secondary', 'color-text-tertiary', 'color-primary'].map(color)
        : [[255, 255, 255], [204, 204, 204], [153, 153, 153],
          color(theme === 'banu-amethyst' ? 'color-primary' : 'theme-accent-rgb')];
      for (const text of textColors) {
        assert.ok(contrast(text, color(background)) >= 4.5, `text on ${background}`);
      }
    }
    for (const accent of ['instrument-warning-rgb', 'instrument-danger-rgb', 'instrument-critical-rgb']) {
      assert.ok(contrast(color(accent), [9, 19, 30]) >= 4.5, `${accent} on the instrument background`);
    }
  });
}
