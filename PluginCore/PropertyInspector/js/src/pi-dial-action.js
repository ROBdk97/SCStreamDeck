(function () {
  const SCPI = globalThis.SCPI;
  SCPI?.i18n?.init?.();
  SCPI?.i18n?.apply?.();
  SCPI?.bus?.start?.();
  SCPI?.theme?.initThemeDropdown?.();

  const slotConfigs = [
    {
      rootId: 'rotateLeftDropdown',
      settingsKey: 'rotateLeftFunction',
      slotLabelKey: 'PropertyInspector.DialAction.RotateLeftLabel',
      slotLabelFallback: 'Rotate Left',
      placeholderKey: 'PropertyInspector.DialAction.RotateLeftPlaceholder',
      placeholderFallback: 'Select rotate-left function...',
      idPrefix: 'rotateLeft'
    },
    {
      rootId: 'rotateRightDropdown',
      settingsKey: 'rotateRightFunction',
      slotLabelKey: 'PropertyInspector.DialAction.RotateRightLabel',
      slotLabelFallback: 'Rotate Right',
      placeholderKey: 'PropertyInspector.DialAction.RotateRightPlaceholder',
      placeholderFallback: 'Select rotate-right function...',
      idPrefix: 'rotateRight'
    },
    {
      rootId: 'pressDropdown',
      settingsKey: 'pressFunction',
      slotLabelKey: 'PropertyInspector.DialAction.PushLabel',
      slotLabelFallback: 'Push',
      placeholderKey: 'PropertyInspector.DialAction.PushPlaceholder',
      placeholderFallback: 'Select push function...',
      idPrefix: 'press'
    },
    {
      rootId: 'axisDropdown',
      settingsKey: 'axisFunction',
      slotLabelKey: 'PropertyInspector.DialAction.AxisLabel',
      slotLabelFallback: 'Mouse axis',
      placeholderKey: 'PropertyInspector.DialAction.AxisPlaceholder',
      placeholderFallback: 'Select an axis...',
      idPrefix: 'axis'
    }
  ];

  for (const [name, label] of [['touchLeft', 'Touch left'], ['touchMiddle', 'Touch middle'], ['touchRight', 'Touch right']]) {
    if (!document.getElementById(`${name}Dropdown`)) continue;
    slotConfigs.push({
      rootId: `${name}Dropdown`, settingsKey: `${name}Function`,
      slotLabelKey: `PropertyInspector.DialAction.${name[0].toUpperCase()}${name.slice(1)}`,
      slotLabelFallback: label, placeholderKey: 'PropertyInspector.DialAction.TouchOverridePlaceholder',
      placeholderFallback: 'Optional touch override...', idPrefix: name
    });
  }

  let allOptions = [];
  let detailOptions = [];
  let axisOptions = [];
  let functionsLoaded = false;
  const optionsForSlot = slot => slot.settingsKey === 'axisFunction' ? axisOptions : allOptions;

  const slotStates = slotConfigs.map((config) => {
    const dropdown = SCPI?.ui?.dropdown?.initDropdown?.({
      rootId: config.rootId,
      placeholder: { key: config.placeholderKey, fallback: config.placeholderFallback },
      searchEnabled: true,
      displaySelectedInInput: true,
      searchGroups: true,
      minLoadingMs: 0,
      successFlashMs: 100,
      emptyText: {
        key: 'PropertyInspector.Common.Dropdown.NoMatchingFunctionsFound',
        fallback: 'No matching functions found'
      },
      maxResults: 50,
      getText: (opt) => String(opt?.text ?? ''),
      getValue: (opt) => String(opt?.value ?? ''),
      getGroup: (opt) => String(opt?.group ?? ''),
      isDisabled: (opt) => !!opt?.disabled,
      onSelect: (opt) => selectOption(config.settingsKey, opt, { persist: true })
    });

    dropdown?.setLoading?.(true, {
      key: 'PropertyInspector.Common.Status.LoadingFunctions',
      fallback: 'Loading functions'
    });

    const [getValue, setValue] = globalThis.SDPIComponents.useSettings(
      config.settingsKey,
      (value) => {
        syncSelection(config.settingsKey, value);
      }
    );

    return {
      ...config,
      dropdown,
      getValue,
      setValue,
      currentValue: '',
      revision: 0
    };
  });

  SCPI?.ui?.filePicker?.createFilePicker?.({
    rootId: 'audioFilePicker',
    placeholderText: { key: 'PropertyInspector.Common.FilePicker.NoFileSelected', fallback: 'No file selected' },
    buttonText: { key: 'PropertyInspector.Common.FilePicker.Button', fallback: 'FILE' },
    selectTitle: { key: 'PropertyInspector.Common.Audio.SelectTitle', fallback: 'Select audio file' },
    clearTitle: { key: 'PropertyInspector.Common.Audio.ClearTitle', fallback: 'Clear audio file' },
    settingsKey: 'clickSoundPath'
  });

  const showTouchTextToggle = document.getElementById('showTouchTextToggle');
  const axisModeInput = document.getElementById('axisMode');
  const sensitivityInput = document.getElementById('axisSensitivity');
  const sensitivityValue = document.getElementById('axisSensitivityValue');
  const reverseInput = document.getElementById('reverseAxis');
  let axisModeEnabled = false;
  let telemetryModeEnabled = false;
  let onModeSelected = null;
  function renderDialMode() {
    if (axisModeInput) axisModeInput.value = telemetryModeEnabled ? 'telemetry' : axisModeEnabled ? 'axis' : 'buttons';
    for (const id of ['axisInputs', 'summaryAxisRow']) {
      const element = document.getElementById(id);
      if (element) element.hidden = telemetryModeEnabled || !axisModeEnabled;
    }
    for (const id of ['rotateLeftInputs', 'rotateRightInputs', 'summaryLeftRow', 'summaryRightRow']) {
      const element = document.getElementById(id);
      if (element) element.hidden = telemetryModeEnabled || axisModeEnabled;
    }
    for (const id of ['dialBindings', 'touchZonesSection', 'touchTextSection', 'dialSoundSection', 'summaryPushRow']) {
      const element = document.getElementById(id);
      if (element) element.hidden = telemetryModeEnabled;
    }
  }
  if (SCPI) {
    SCPI.dialAction = {
      setTelemetryMode(enabled) {
        telemetryModeEnabled = enabled === true;
        renderDialMode();
      },
      setModeSelectionHandler(handler) {
        onModeSelected = handler;
      }
    };
  }
  function bindAxisSetting(key, apply, read) {
    let revision = 0;
    const [get, set] = globalThis.SDPIComponents.useSettings(key, value => {
      revision++;
      apply(value);
    });
    const input = document.getElementById(key);
    input?.addEventListener('change', () => {
      revision++;
      const value = read(input);
      apply(value);
      set(value);
    });
    return async () => {
      const before = revision;
      const value = await get();
      if (revision === before) apply(value);
    };
  }
  let axisModeRevision = 0;
  const [getAxisMode, setAxisMode] = globalThis.SDPIComponents.useSettings('axisMode', value => {
    axisModeRevision++;
    axisModeEnabled = value === true;
    renderDialMode();
  });
  axisModeInput?.addEventListener('change', () => {
    const mode = axisModeInput.value;
    if (mode !== 'telemetry') {
      axisModeRevision++;
      axisModeEnabled = mode === 'axis';
      if (!telemetryModeEnabled) renderDialMode();
      setAxisMode(axisModeEnabled);
    }
    onModeSelected?.(mode);
  });
  async function loadAxisMode() {
    const revision = axisModeRevision;
    const value = await getAxisMode();
    if (axisModeRevision !== revision) return;
    axisModeEnabled = value === true;
    renderDialMode();
  }
  function renderSensitivity(value) {
    const number = Number(value);
    const sensitivity = Number.isFinite(number) ? Math.min(5, Math.max(1, Math.round(number))) : 1;
    if (sensitivityInput) sensitivityInput.value = String(sensitivity);
    if (sensitivityValue) sensitivityValue.textContent = `${sensitivity}×`;
  }
  const loadSensitivity = bindAxisSetting('axisSensitivity', renderSensitivity, input => Number(input.value));
  sensitivityInput?.addEventListener('input', () => renderSensitivity(sensitivityInput.value));
  const loadReverse = bindAxisSetting('reverseAxis', value => {
    if (reverseInput) reverseInput.checked = value === true;
  }, input => input.checked);
  const touchFunctionsToggle = document.getElementById('touchFunctionsEnabled');
  let touchFunctionsRevision = 0;
  const [getTouchFunctions, setTouchFunctions] = touchFunctionsToggle
    ? globalThis.SDPIComponents.useSettings('touchFunctionsEnabled', value => {
      touchFunctionsRevision++;
      touchFunctionsToggle.checked = value === true;
    }) : [() => Promise.resolve(false), () => {}];
  touchFunctionsToggle?.addEventListener('change', () => {
    touchFunctionsRevision++;
    setTouchFunctions(touchFunctionsToggle.checked);
  });
  for (const name of ['rotateLeft', 'rotateRight', 'press', 'axis', 'touchLeft', 'touchMiddle', 'touchRight']) {
    document.getElementById(`${name}Clear`)?.addEventListener('click', () => {
      const slot = slotStates.find(item => item.settingsKey === `${name}Function`);
      if (!slot) return;
      syncSelection(slot.settingsKey, '');
      slot.setValue(null);
    });
  }
  let showTouchTextRevision = 0;
  function toBoolean(value, defaultValue = true) {
    if (typeof value === 'boolean') {
      return value;
    }

    if (typeof value === 'string') {
      const normalized = value.trim().toLowerCase();
      if (normalized === 'false' || normalized === '0' || normalized === 'off' || normalized === 'no') {
        return false;
      }

      if (normalized === 'true' || normalized === '1' || normalized === 'on' || normalized === 'yes') {
        return true;
      }
    }

    return defaultValue;
  }

  const [getShowTouchText, setShowTouchText] = globalThis.SDPIComponents.useSettings(
    'showTouchText',
    (value) => {
      showTouchTextRevision++;
      if (showTouchTextToggle) {
        showTouchTextToggle.checked = toBoolean(value, true);
      }
    }
  );

  showTouchTextToggle?.addEventListener('change', () => {
    showTouchTextRevision++;
    setShowTouchText(showTouchTextToggle.checked);
  });

  function flattenFunctionsData(groups) {
    const flatten = SCPI?.functionPicker?.flattenFunctionsData;
    if (typeof flatten !== 'function') {
      return [];
    }

    return flatten(groups, {
      requireToggleCandidates: false,
      excludeBindingTypes: ['joystick', 'gamepad']
    });
  }

  function populateFunctionsDropdowns(functionsData, axes) {
    allOptions = flattenFunctionsData(functionsData);
    detailOptions = SCPI?.functionPicker?.flattenFunctionsData?.(functionsData) || [];
    axisOptions = flattenFunctionsData(axes);

    slotStates.forEach((slot) => {
      slot.dropdown?.setItems?.(optionsForSlot(slot));
      slot.dropdown?.setSelectedValue?.(slot.currentValue, { rerender: false });

      if (slot.currentValue) {
        syncSelection(slot.settingsKey, slot.currentValue);
      }
    });
  }

  function syncSelection(settingsKey, value) {
    const slot = slotStates.find((entry) => entry.settingsKey === settingsKey);
    if (!slot) {
      return;
    }

    slot.revision++;
    slot.currentValue = String(value || '');
    const clear = document.getElementById(`${slot.idPrefix}Clear`);
    if (clear) clear.disabled = !slot.currentValue;
    updateBindingIssue(slot);
    slot.dropdown?.setSelectedValue?.(slot.currentValue, { rerender: false });

    const opt = optionsForSlot(slot).find((entry) => entry.value === slot.currentValue || entry.legacyValue === slot.currentValue);
    if (settingsKey === 'axisFunction') {
      const warning = document.getElementById('axisUnavailable');
      if (warning) warning.hidden = !functionsLoaded || !slot.currentValue || (!!opt && !opt.disabled);
    }
    const detail = opt || (settingsKey !== 'axisFunction'
      ? detailOptions.find(entry => entry.value === slot.currentValue || entry.legacyValue === slot.currentValue)
      : null);
    updateSummary(slot, detail);
    if (!opt) {
      updateFunctionDetails(slot, detail);
      return;
    }

    const isLegacyMatch = opt.legacyValue === value && opt.value !== value;
    selectOption(settingsKey, opt, { persist: isLegacyMatch });
  }

  function selectOption(settingsKey, opt, opts = {}) {
    const slot = slotStates.find((entry) => entry.settingsKey === settingsKey);
    if (!slot) {
      return;
    }

    const persist = opts.persist !== false;

    slot.revision++;
    slot.currentValue = opt.value;
    const clear = document.getElementById(`${slot.idPrefix}Clear`);
    if (clear) clear.disabled = !slot.currentValue;
    updateBindingIssue(slot);
    slot.dropdown?.setSelectedValue?.(opt.value, { rerender: true });
    if (settingsKey === 'axisFunction') {
      const warning = document.getElementById('axisUnavailable');
      if (warning) warning.hidden = !opt.disabled;
    }
    updateFunctionDetails(slot, opt);
    updateSummary(slot, opt);

    if (persist) {
      slot.setValue(opt.value);
    }
  }

  function updateSummary(slot, opt) {
    const target = document.getElementById(`summary-${slot.idPrefix}`);
    if (target) target.textContent = (slot.idPrefix === 'axis' ? opt?.text : opt?.details?.label) || opt?.text || slot.currentValue ||
      SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.NotSelected', 'Not selected') || 'Not selected';
  }

  function updateBindingIssue(slot) {
    if (slot.idPrefix === 'axis') return;
    const option = detailOptions.find(o => o.value === slot.currentValue || o.legacyValue === slot.currentValue);
    SCPI?.functionPicker?.updateBindingIssue?.(
      document.getElementById(`${slot.idPrefix}BindingIssue`), slot.currentValue, option, functionsLoaded);
  }

  function updateFunctionDetails(slot, opt) {
    if (!slot || !slot.idPrefix) {
      return;
    }

    const updateDetails = SCPI?.functionPicker?.updateFunctionDetails;
    if (typeof updateDetails !== 'function') {
      return;
    }

    const prefix = slot.idPrefix;
    const slotLabel = SCPI?.i18n?.t(slot.slotLabelKey, slot.slotLabelFallback) || slot.slotLabelFallback;
    updateDetails({
      containerEl: document.getElementById(`${prefix}-details-container`),
      titleEl: document.getElementById(`${prefix}-details-title`),
      descriptionEl: document.getElementById(`${prefix}-description`),
      bindingElements: {
        keyboard: document.getElementById(`${prefix}-binding-keyboard`),
        mouse: document.getElementById(`${prefix}-binding-mouse`),
        gamepad: document.getElementById(`${prefix}-binding-gamepad`),
        joystick: document.getElementById(`${prefix}-binding-joystick`)
      },
      hideContainerWhenEmpty: true,
      showContainerWhenFilled: true,
      slotLabel,
      selectedOption: opt
    });
  }

  SCPI?.bus?.on?.((payload) => {
    const loaded = payload?.functionsLoaded;

    if (loaded === true) {
      functionsLoaded = true;
      slotStates.forEach((slot) => {
        slot.dropdown?.setLoading?.(false);
        document.getElementById(slot.rootId)?.classList.remove('pi-dropdown--error');
      });

      populateFunctionsDropdowns(payload.functions || [], payload.axisFunctions || []);
    }

    if (loaded === false) {
      functionsLoaded = false;
      allOptions = [];
      detailOptions = [];
      axisOptions = [];
      const axisWarning = document.getElementById('axisUnavailable');
      if (axisWarning) axisWarning.hidden = true;
      slotStates.forEach((slot) => {
        document.getElementById(slot.rootId)?.classList.add('pi-dropdown--error');
        slot.dropdown?.setLoading?.(true, {
          key: 'PropertyInspector.Common.Status.NoInstallationDetected',
          fallback: 'No installation detected. Set custom path.'
        });
        slot.dropdown?.setItems?.([]);
        updateFunctionDetails(slot, null);
        updateBindingIssue(slot);
        updateSummary(slot, null);
      });
    }
  });

  SCPI?.i18n?.onChange?.(() => {
    slotStates.forEach((slot) => {
      updateBindingIssue(slot);
      const opt = optionsForSlot(slot).find((entry) => entry.value === slot.currentValue || entry.legacyValue === slot.currentValue) ||
        (slot.idPrefix !== 'axis' ? detailOptions.find(entry => entry.value === slot.currentValue || entry.legacyValue === slot.currentValue) : null) || null;
      updateFunctionDetails(slot, opt);
      updateSummary(slot, opt);
    });
  });

  SCPI?.util?.onDocumentReady?.(async () => {
    const initialTouchTextRevision = showTouchTextRevision;
    const initialTouchFunctionsRevision = touchFunctionsRevision;
    await Promise.all([
      loadAxisMode(),
      loadSensitivity(),
      loadReverse(),
      getTouchFunctions().then(value => {
        if (touchFunctionsToggle && touchFunctionsRevision === initialTouchFunctionsRevision)
          touchFunctionsToggle.checked = value === true;
      }),
      getShowTouchText().then(value => {
        if (showTouchTextToggle && showTouchTextRevision === initialTouchTextRevision) {
          showTouchTextToggle.checked = toBoolean(value, true);
        }
      }),
      ...slotStates.map(async slot => {
        const initialRevision = slot.revision;
        const savedValue = await slot.getValue();
        if (slot.revision === initialRevision) {
          syncSelection(slot.settingsKey, savedValue);
        }
      })
    ]);

    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });
})();
