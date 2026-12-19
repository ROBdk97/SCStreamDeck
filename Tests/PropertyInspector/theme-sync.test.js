const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');
const vm = require('node:vm');

for (const generated of [false, true]) {
  test(`${generated ? 'generated' : 'source'} theme sync applies the plugin-selected theme`, () => {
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
      receiveFromPlugin({event: 'sendToPropertyInspector', payload: {selectedTheme: 'concierge-gold.css'}});
    } else {
      receiveTheme({selectedTheme: 'concierge-gold.css'});
    }

    assert.equal(themeLink.href, '../css/themes/concierge-gold.css');
    assert.equal(storage.get('scsd.selectedTheme'), 'concierge-gold.css');
  });
}
