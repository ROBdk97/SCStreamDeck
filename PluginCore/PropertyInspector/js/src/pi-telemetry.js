(function () {
  const SCPI = globalThis.SCPI;
  SCPI?.i18n?.init?.();
  SCPI?.i18n?.apply?.();
  SCPI?.bus?.start?.();
  let selected = '';
  let dropdown;
  let items = [];
  let fieldDisplay = {};
  let pages = [];
  const text = (key, fallback) => SCPI?.i18n?.t?.(`PropertyInspector.Telemetry.${key}`, fallback) || fallback;
  const controls = {
    precision: 'fieldPrecision', multiplier: 'fieldMultiplier', unit: 'fieldUnit',
    numberFormat: 'fieldNumberFormat', direction: 'fieldDirection',
    warning: 'fieldWarning', danger: 'fieldDanger', critical: 'fieldCritical', warningColors: 'fieldWarningColors'
  };
  function bindSetting(key, apply) {
    let revision = 0;
    const [getValue, setValue] = globalThis.SDPIComponents.useSettings(key, value => {
      revision++;
      apply(value);
    });
    return {
      load: async () => {
        const initialRevision = revision;
        const value = await getValue();
        if (revision === initialRevision) apply(value);
      },
      save: value => {
        revision++;
        apply(value);
        setValue(value);
      }
    };
  }
  const fieldDisplaySetting = bindSetting('fieldDisplay', value => {
    fieldDisplay = value && typeof value === 'object' && !Array.isArray(value) ? value : {};
    renderField();
  });
  const pagesSetting = bindSetting('pages', value => {
    pages = Array.isArray(value) ? [...new Set(value.filter(item => typeof item === 'string'))].slice(0, 16) : [];
    renderPages();
  });
  const selectionSetting = bindSetting('selection', value => {
    selected = typeof value === 'string' ? value : '';
    dropdown?.setSelectedValue?.(selected, {rerender: true});
    renderField();
  });
  function initVisibilitySetting(key, defaultValue = true) {
    const checkbox = document.getElementById(key);
    if (!checkbox) return () => {};
    const setting = bindSetting(key, value => {
      checkbox.checked = typeof value === 'boolean' ? value : defaultValue;
    });
    checkbox.addEventListener('change', () => setting.save(checkbox.checked));
    return setting.load;
  }
  const initLabel = initVisibilitySetting('showLabel');
  const initValue = initVisibilitySetting('showValue');
  const initInstrumentStyle = initVisibilitySetting('instrumentStyle');
  const initCompact = initVisibilitySetting('compactDisplay', false);
  const initActions = initVisibilitySetting('allowActions', false);
  function renderField({updateInputs = true} = {}) {
    const root = document.getElementById('fieldSettings');
    if (!root) return;
    const item = items.find(item => item.value === selected);
    root.style.display = item?.field ? '' : 'none';
    const data = fieldDisplay.field === selected ? fieldDisplay : {};
    if (updateInputs) {
      for (const [key, id] of Object.entries(controls)) {
        const input = document.getElementById(id);
        if (!input) continue;
        if (key === 'warningColors') input.checked = data[key] !== false;
        else input.value = data[key] ?? (key === 'direction' ? 'low' : '');
      }
    }
    const defaults = document.getElementById('fieldDefaults');
    if (defaults) defaults.textContent = item?.field
      ? `${item.field.kind} | ${item.field.unit || '-'} | x${item.field.multiplier} | ${item.field.precision}` : '';
    const thresholds = ['warning', 'danger', 'critical'].map(key => data[key]).filter(Number.isFinite);
    const valid = thresholds.every((value, index) => !index ||
      (data.direction === 'high' ? thresholds[index - 1] <= value : thresholds[index - 1] >= value));
    const error = document.getElementById('fieldValidation');
    if (error) {
      error.textContent = valid ? '' : text('InvalidLimits', 'Threshold order: warning, danger, critical must become progressively more severe. Invalid overrides are ignored.');
      error.style.display = valid ? 'none' : '';
    }
  }
  function saveField() {
    if (!selected.startsWith('field:')) return;
    const data = {field: selected};
    for (const [key, id] of Object.entries(controls)) {
      const input = document.getElementById(id);
      if (!input) continue;
      if (key === 'warningColors') data[key] = input.checked;
      else if (['unit', 'numberFormat', 'direction'].includes(key)) {
        if (input.value.trim()) data[key] = input.value.trim();
      } else if (input.value.trim() && Number.isFinite(Number(input.value))) data[key] = Number(input.value);
    }
    fieldDisplaySetting.save(data);
  }
  function renderPages() {
    const root = document.getElementById('telemetryPages');
    if (!root) return;
    root.replaceChildren();
    pages.forEach((value, index) => {
      const row = document.createElement('div');
      row.className = 'pi-button-row';
      const label = document.createElement('span');
      const item = items.find(item => item.value === value);
      label.textContent = `${index + 1}. ${item ? `${item.group} / ${item.text}` : value}`;
      row.appendChild(label);
      for (const [caption, move] of [['Up', -1], ['Down', 1], ['Remove', 0]]) {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'pi-button';
        button.textContent = text(caption, caption);
        button.disabled = move && (index + move < 0 || index + move >= pages.length);
        button.addEventListener('click', () => {
          if (move) [pages[index], pages[index + move]] = [pages[index + move], pages[index]];
          else pages.splice(index, 1);
          pagesSetting.save([...pages]);
        });
        row.appendChild(button);
      }
      root.appendChild(row);
    });
  }
  dropdown = SCPI?.ui?.dropdown?.initDropdown?.({
    rootId: 'telemetryDropdown',
    placeholder: {key: 'PropertyInspector.FunctionAction.SearchPlaceholder', fallback: 'Search functions...'},
    searchEnabled: true,
    displaySelectedInInput: true,
    searchGroups: true,
    minLoadingMs: 0,
    maxResults: 50,
    getText: item => {
      const text = String(item?.text ?? '');
      const unavailable = SCPI?.i18n?.t?.('PropertyInspector.ControlPanel.Telemetry.ActionsUnavailable', 'Unavailable') || 'Unavailable';
      return item?.available === false ? `${text} (${unavailable})` : text;
    },
    getValue: item => String(item?.value ?? ''),
    getGroup: item => String(item?.group ?? ''),
    onSelect: item => {
      selectionSetting.save(item.value);
    }
  });
  dropdown?.setLoading?.(true);
  SCPI?.bus?.on?.(payload => {
    if (!Array.isArray(payload?.options)) return;
    dropdown?.setItems?.(payload.options);
    dropdown?.setLoading?.(false);
    dropdown?.setSelectedValue?.(selected, {rerender: true});
    items = payload.options;
    renderField({updateInputs: false});
    renderPages();
  });
  SCPI?.util?.onDocumentReady?.(async () => {
    for (const id of Object.values(controls)) document.getElementById(id)?.addEventListener('change', saveField);
    document.getElementById('addTelemetryPage')?.addEventListener('click', () => {
      if (!selected || pages.includes(selected) || pages.length >= 16) return;
      pages.push(selected);
      pagesSetting.save([...pages]);
    });
    await Promise.all([
      initLabel(), initValue(), initInstrumentStyle(), initCompact(), initActions(),
      fieldDisplaySetting.load(), pagesSetting.load(), selectionSetting.load()
    ]);
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });
})();
