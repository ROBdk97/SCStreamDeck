//// ****************************************************************
// * Function Key PI Entrypoint
//// ****************************************************************

(function () {
  const SCPI = globalThis.SCPI;
  SCPI?.i18n?.init?.();
  SCPI?.i18n?.apply?.();
  SCPI?.bus?.start?.();

  // #region Global State

  const functionDropdown = SCPI?.ui?.dropdown?.initDropdown?.({
    rootId: 'functionDropdown',
    placeholder: {key: 'PropertyInspector.FunctionAction.SearchPlaceholder', fallback: 'Search functions...'},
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
    onSelect: (opt) => selectOption(opt, {persist: true})
  });

  functionDropdown?.setLoading?.(true, {
    key: 'PropertyInspector.Common.Status.LoadingFunctions',
    fallback: 'Loading functions'
  });

  /**
   * Flattened list of all options for searching
   * @type {Array}
   */
  let allOptions = [];
  let detailOptions = [];
  let functionsLoaded = false;

  /**
   * Currently selected function value
   * @type {string}
   */
  let currentFunctionValue = '';
  let functionRevision = 0;

  // #endregion

  // #region SDK Settings Integration

  /**
   * Get and set function value using SDK Settings API
   */
  const [getFunctionSetting, setFunctionSetting] = globalThis.SDPIComponents.useSettings(
    'function',
    (value) => {
      functionRevision++;
      currentFunctionValue = String(value || '');
      selectFunctionByValue(currentFunctionValue);
    }
  );
  const functionClear = document.getElementById('functionClear');
  functionClear?.addEventListener('click', () => {
    functionRevision++;
    currentFunctionValue = '';
    selectFunctionByValue('');
    setFunctionSetting(null);
  });

  let telemetrySelection = '';
  let telemetrySelectionRevision = 0;
  let telemetryItems = [];
  const telemetryDropdown = SCPI?.ui?.dropdown?.initDropdown?.({
    rootId: 'telemetryToggleDropdown',
    placeholder: {
      key: 'PropertyInspector.ToggleAction.TelemetryPlaceholder',
      fallback: 'None (use local state)'
    },
    searchEnabled: true,
    displaySelectedInInput: true,
    searchGroups: true,
    minLoadingMs: 0,
    maxResults: 50,
    getText: item => String(item?.text ?? ''),
    getValue: item => String(item?.value ?? ''),
    getGroup: item => String(item?.group ?? ''),
    onClear: () => {
      telemetrySelectionRevision++;
      telemetrySelection = '';
      telemetryDropdown?.setSelectedValue?.('');
      setTelemetrySelection('');
      updateToggleSummary();
    },
    onSelect: item => {
      telemetrySelectionRevision++;
      telemetrySelection = String(item?.value || '');
      telemetryDropdown?.setSelectedValue?.(telemetrySelection, {rerender: true});
      setTelemetrySelection(telemetrySelection);
      updateToggleSummary();
    }
  });
  const [getTelemetrySelection, setTelemetrySelection] = globalThis.SDPIComponents.useSettings(
    'telemetrySelection',
    value => {
      telemetrySelectionRevision++;
      telemetrySelection = String(value || '');
      telemetryDropdown?.setSelectedValue?.(telemetrySelection, {rerender: true});
      updateToggleSummary();
    }
  );
  telemetryDropdown?.setLoading?.(true);

  function bindToggleCheckbox(id, key, defaultValue, changed) {
    const element = document.getElementById(id);
    if (!element) return () => Promise.resolve();
    let revision = 0;
    const apply = value => {
      element.checked = typeof value === 'boolean' ? value : defaultValue;
      changed?.(element.checked);
    };
    const [get, set] = globalThis.SDPIComponents.useSettings(key, value => {
      revision++;
      apply(value);
    });
    element.addEventListener('change', () => {
      revision++;
      changed?.(element.checked);
      set(element.checked);
    });
    return async () => {
      const current = revision;
      const value = await get();
      if (current === revision) apply(value);
    };
  }
  const loadToggleControls = [
    bindToggleCheckbox('directTelemetryToggle', 'directTelemetryToggle', false, enabled => {
      const appearance = document.getElementById('toggleTelemetryAppearance');
      if (appearance) appearance.hidden = !enabled;
      updateToggleSummary();
    }),
    bindToggleCheckbox('toggleShowLabel', 'showLabel', true),
    bindToggleCheckbox('toggleShowValue', 'showValue', true),
    bindToggleCheckbox('toggleInstrumentStyle', 'instrumentStyle', false)
  ];

  const instrumentDesign = document.getElementById('instrumentDesign');
  let instrumentDesignRevision = 0;
  const designs = new Set(['automatic', 'panel', 'digital', 'bar', 'gauge']);
  const [getInstrumentDesign, setInstrumentDesign] = instrumentDesign
    ? globalThis.SDPIComponents.useSettings('instrumentDesign', value => {
      instrumentDesignRevision++;
      instrumentDesign.value = designs.has(value) ? value : 'automatic';
    }) : [() => Promise.resolve(undefined), () => {}];
  instrumentDesign?.addEventListener('change', () => {
    instrumentDesignRevision++;
    setInstrumentDesign(designs.has(instrumentDesign.value) ? instrumentDesign.value : 'automatic');
  });

  const executionMode = document.getElementById('executionMode');
  let preferTelemetry = false;
  let telemetryActions = new Set();
  let directSelection = '';
  let directRevision = 0;
  let directActions = null;
  let directItems = [];
  let directInputEdited = false;
  const directRoot = document.getElementById('directTelemetryDropdown');
  const directDropdown = directRoot && SCPI?.ui?.dropdown?.initDropdown?.({
    rootId: 'directTelemetryDropdown',
    placeholder: {key: 'PropertyInspector.Telemetry.DirectActionNone', fallback: 'None (use configured function)'},
    searchEnabled: true,
    displaySelectedInInput: true,
    searchGroups: true,
    minLoadingMs: 0,
    maxResults: 50,
    getText: item => String(item?.text ?? ''),
    getValue: item => String(item?.value ?? ''),
    getGroup: item => String(item?.group ?? ''),
    onClear: () => {
      directInputEdited = false;
      directRevision++;
      directSelection = '';
      directDropdown?.setSelectedValue?.('');
      setDirectSelection('');
      updateExecutionMode();
    },
    onSelect: item => {
      directInputEdited = false;
      directRevision++;
      directSelection = String(item?.value || '');
      directDropdown?.setSelectedValue?.(directSelection, {rerender: true});
      setDirectSelection(directSelection);
      updateExecutionMode();
    }
  });
  const [getDirectSelection, setDirectSelection] = directRoot ? globalThis.SDPIComponents.useSettings(
    'directTelemetryAction', value => {
      directRevision++;
      directSelection = String(value || '');
      directDropdown?.setSelectedValue?.(directSelection, {rerender: true});
      updateExecutionMode();
    }
  ) : [() => Promise.resolve(undefined), () => {}];
  directDropdown?.setLoading?.(true);
  const directInput = directRoot?.querySelector?.('.pi-dropdown__search');
  directInput?.addEventListener('input', () => { directInputEdited = true; });
  directInput?.addEventListener('blur', () => { directInputEdited = false; });
  function refreshDirectActions({preserveInput = false} = {}) {
    if (!directActions) return;
    const selectedText = directItems.find(item => item.value === directSelection)?.text || '';
    const editing = preserveInput && directInput && (directInputEdited || directInput.value !== selectedText);
    const noneText = SCPI?.i18n?.t?.('PropertyInspector.Telemetry.DirectActionNone', 'None (use configured function)')
      || 'None (use configured function)';
    const unavailable = SCPI?.i18n?.t?.('PropertyInspector.ControlPanel.Telemetry.ActionsUnavailable', 'Unavailable')
      || 'Unavailable';
    directItems = [
      {value: '', text: noneText},
      ...directActions.map(item => item.available === false
        ? {...item, text: `${item.text} (${unavailable})`} : item)
    ];
    directDropdown?.setItems?.(directItems);
    if (!editing) {
      directInputEdited = false;
      directDropdown?.setSelectedValue?.(directSelection, {rerender: true});
    }
    updateExecutionMode();
  }
  const directLabel = document.getElementById('directTelemetryShowLabel');
  let directLabelRevision = 0;
  const [getDirectLabel, setDirectLabel] = directLabel ? globalThis.SDPIComponents.useSettings(
    'directTelemetryShowLabel', value => {
      directLabelRevision++;
      if (directLabel) directLabel.checked = value !== false;
    }
  ) : [() => Promise.resolve(undefined), () => {}];
  directLabel?.addEventListener('change', () => {
    directLabelRevision++;
    setDirectLabel(directLabel.checked);
  });

  function updateExecutionMode() {
    if (!executionMode) return;
    if (directSelection) {
      const mode = SCPI?.i18n?.t?.('PropertyInspector.Telemetry.DirectExecution',
        'Direct telemetry (no fallback)') || 'Direct telemetry (no fallback)';
      const name = directItems.find(item => item.value === directSelection)?.text || directSelection;
      executionMode.textContent = `${mode}: ${name}`;
      return;
    }
    const selected = getSelectedOption();
    let text = '--';
    if (selected) {
      const mode = String(selected.details?.activationMode || 'press');
      const compatible = ['press', 'tap', 'tap_quicker'].includes(mode);
      const available = compatible && telemetryActions.has(selected.details?.actionName);
      const key = preferTelemetry && !compatible ? 'ExecutionTimedBinding'
        : preferTelemetry && available ? 'ExecutionTelemetry'
        : preferTelemetry ? 'ExecutionFallback' : 'ExecutionKeybinding';
      const fallback = preferTelemetry && !compatible ? 'Keybinding (activation mode)'
        : preferTelemetry && available ? 'Telemetry'
        : preferTelemetry ? 'Keybinding (telemetry unavailable)' : 'Keybinding';
      text = SCPI?.i18n?.t?.(`PropertyInspector.Telemetry.${key}`, fallback) || fallback;
    }
    executionMode.textContent = text;
  }

  function updateToggleSummary() {
    const state = document.getElementById('summaryToggleState');
    const mode = document.getElementById('summaryToggleMode');
    const direct = document.getElementById('directTelemetryToggle')?.checked;
    if (state) state.textContent = telemetryItems.find(item => item.value === telemetrySelection)?.text ||
      (telemetrySelection || (direct
        ? SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.NotSelected', 'Not selected') || 'Not selected'
        : SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.LocalState', 'Local state') || 'Local state'));
    if (mode) {
      mode.textContent = direct
        ? (SCPI?.i18n?.t?.('PropertyInspector.Telemetry.DirectExecution', 'Direct telemetry (no fallback)') || 'Direct telemetry (no fallback)')
        : (SCPI?.i18n?.t?.('PropertyInspector.Telemetry.ExecutionKeybinding', 'Keybinding') || 'Keybinding');
    }
  }
  updateExecutionMode();

  SCPI?.ui?.filePicker?.createFilePicker?.({
    rootId: 'audioFilePicker',
    placeholderText: {key: 'PropertyInspector.Common.FilePicker.NoFileSelected', fallback: 'No file selected'},
    buttonText: {key: 'PropertyInspector.Common.FilePicker.Button', fallback: 'FILE'},
    selectTitle: {key: 'PropertyInspector.Common.Audio.SelectTitle', fallback: 'Select audio file'},
    clearTitle: {key: 'PropertyInspector.Common.Audio.ClearTitle', fallback: 'Clear audio file'},
    settingsKey: 'clickSoundPath'
  });

  const resetHoldSecondsInput = document.getElementById('resetHoldSeconds');
  if (resetHoldSecondsInput) {
    const defaultSeconds = 1.0;
    const minSeconds = 0.2;
    const maxSeconds = 10.0;
    let resetHoldSecondsRevision = 0;

    const resetHoldSecondsClearBtn = document.getElementById('resetHoldSecondsClear');

    function clampResetHoldSeconds(raw) {
      const value = (typeof raw === 'number') ? raw : parseFloat(String(raw));
      if (!Number.isFinite(value)) {
        return defaultSeconds;
      }

      return Math.min(maxSeconds, Math.max(minSeconds, value));
    }

    function updateResetHoldClearButton() {
      if (!resetHoldSecondsClearBtn) {
        return;
      }

      const normalized = clampResetHoldSeconds(resetHoldSecondsInput.value);
      resetHoldSecondsClearBtn.disabled = Math.abs(normalized - defaultSeconds) < 0.0001;
    }

    resetHoldSecondsInput.value = defaultSeconds.toFixed(1);
    updateResetHoldClearButton();

    const [getResetHoldSecondsSetting, setResetHoldSecondsSetting] = globalThis.SDPIComponents.useSettings(
      'resetHoldSeconds',
      (value) => {
        resetHoldSecondsRevision++;
        const normalized = clampResetHoldSeconds(value);
        resetHoldSecondsInput.value = normalized.toFixed(1);
        updateResetHoldClearButton();
      }
    );

    if (resetHoldSecondsClearBtn) {
      resetHoldSecondsClearBtn.addEventListener('click', () => {
        resetHoldSecondsRevision++;
        resetHoldSecondsInput.value = defaultSeconds.toFixed(1);
        setResetHoldSecondsSetting(defaultSeconds);
        updateResetHoldClearButton();
      });
    }

    resetHoldSecondsInput.addEventListener('input', () => {
      resetHoldSecondsRevision++;
      updateResetHoldClearButton();
    });

    resetHoldSecondsInput.addEventListener('change', () => {
      resetHoldSecondsRevision++;
      const normalized = clampResetHoldSeconds(resetHoldSecondsInput.value);
      resetHoldSecondsInput.value = normalized.toFixed(1);
      setResetHoldSecondsSetting(normalized);
      updateResetHoldClearButton();
    });

    const initialRevision = resetHoldSecondsRevision;
    getResetHoldSecondsSetting().then(value => {
      if (resetHoldSecondsRevision !== initialRevision) return;
      resetHoldSecondsInput.value = clampResetHoldSeconds(value).toFixed(1);
      updateResetHoldClearButton();
    });
  }

  // #endregion

  // #region Dropdown Rendering

  /**
   * Flatten grouped functions data into a searchable array
   * @param {Array} groups - Array of grouped function data
   * @returns {Array} - Flattened array of options
   */
  function flattenFunctionsData(groups) {
    const requireToggleCandidates = globalThis.SCPI_REQUIRE_TOGGLE_CANDIDATES === true;

    const flatten = SCPI?.functionPicker?.flattenFunctionsData;
    if (typeof flatten === 'function') {
      return flatten(groups, {
        requireToggleCandidates,
        excludeBindingTypes: ['mouseaxis', 'joystick', 'gamepad']
      });
    }

    return [];
  }

  /**
   * Populate the dropdown with functions data
   * @param {Array} functionsData - Array of grouped function data
   */
  function populateFunctionsDropdown(functionsData) {
    // Flatten data for easier searching
    allOptions = flattenFunctionsData(functionsData);
    detailOptions = SCPI?.functionPicker?.flattenFunctionsData?.(functionsData, {
      requireToggleCandidates: globalThis.SCPI_REQUIRE_TOGGLE_CANDIDATES === true
    }) || [];
    functionDropdown?.setItems?.(allOptions);
    functionDropdown?.setSelectedValue?.(currentFunctionValue, {rerender: false});

    if (currentFunctionValue) {
      selectFunctionByValue(currentFunctionValue);
    }
    updateExecutionMode();
  }

  // #endregion

  // #region Option Selection

  /**
   * Select an option and update the display
   * @param {Object} opt - The option object to select
   */
  function selectOption(opt, opts = {}) {
    const persist = opts.persist !== false;

    functionRevision++;
    currentFunctionValue = opt.value;
    if (functionClear) functionClear.disabled = !currentFunctionValue;
    updateBindingIssue();
    updateExecutionMode();
    functionDropdown?.setSelectedValue?.(opt.value, {rerender: true});
    updateFunctionDetails(opt);

    if (persist) {
      setFunctionSetting(opt.value);
    }
  }

  /**
   * Select a function by its value
   * @param {string} value - The function value to select
   */
  function selectFunctionByValue(value) {
    if (functionClear) functionClear.disabled = !value;
    updateBindingIssue();
    const opt = allOptions.find(o => o.value === value || o.legacyValue === value);
    if (!opt) {
      functionDropdown?.setSelectedValue?.(value, {rerender: false});
      updateFunctionDetails(detailOptions.find(o => o.value === value || o.legacyValue === value) || null);
      updateExecutionMode();
      return;
    }

    const isLegacyMatch = opt.legacyValue === value && opt.value !== value;

    // Only persist when we are migrating a legacy id to a v2 id.
    // Otherwise we just update the UI without re-writing the same value.
    selectOption(opt, {persist: isLegacyMatch});
  }

  function getSelectedOption() {
    return allOptions.find((entry) => entry.value === currentFunctionValue || entry.legacyValue === currentFunctionValue) || null;
  }

  function updateBindingIssue() {
    const option = detailOptions.find(o => o.value === currentFunctionValue || o.legacyValue === currentFunctionValue);
    SCPI?.functionPicker?.updateBindingIssue?.(
      document.getElementById('functionBindingIssue'), currentFunctionValue, option, functionsLoaded);
  }
  // #endregion

  // #region Details Rendering

  /**
   * Render function details panel with binding information
   * @param {Object|null} opt - The option object (contains details), null for empty state
   */
  function updateFunctionDetails(opt) {
    const summary = document.getElementById('summaryFunction');
    if (summary) summary.textContent = opt?.details?.label || opt?.text || currentFunctionValue ||
      SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.NotSelected', 'Not selected') || 'Not selected';
    const detailsEl = document.querySelector('.pi-details');
    if (!detailsEl) {
      return;
    }

    const updateDetails = SCPI?.functionPicker?.updateFunctionDetails;
    if (typeof updateDetails !== 'function') {
      return;
    }

    updateDetails({
      containerEl: detailsEl,
      titleEl: detailsEl.querySelector('.pi-details__title'),
      descriptionEl: document.getElementById('functionDescription') || document.querySelector('.pi-description__content'),
      bindingElements: {
        keyboard: document.getElementById('pi-details__binding-keyboard'),
        mouse: document.getElementById('pi-details__binding-mouse'),
        gamepad: document.getElementById('pi-details__binding-gamepad'),
        joystick: document.getElementById('pi-details__binding-joystick')
      },
      hideContainerWhenEmpty: false,
      showContainerWhenFilled: false,
      selectedOption: opt
    });
  }

  // #endregion

  // #region WebSocket Communication

  SCPI?.bus?.on?.((payload) => {
    if (typeof payload?.preferTelemetry === 'boolean') {
      preferTelemetry = payload.preferTelemetry;
      updateExecutionMode();
    }
    if (Array.isArray(payload?.telemetryActions)) {
      telemetryActions = new Set(payload.telemetryActions);
      updateExecutionMode();
    }
    if (Array.isArray(payload?.directTelemetryActions)) {
      directActions = payload.directTelemetryActions;
      refreshDirectActions();
      directDropdown?.setLoading?.(false);
    }
    if (Array.isArray(payload?.telemetryToggles)) {
      telemetryItems = payload.telemetryToggles;
      const noneText = SCPI?.i18n?.t?.(
        'PropertyInspector.ToggleAction.TelemetryNone',
        'None (use local state)'
      ) || 'None (use local state)';
      telemetryDropdown?.setItems?.([
        {value: '', text: noneText},
        ...payload.telemetryToggles
      ]);
      telemetryDropdown?.setLoading?.(false);
      telemetryDropdown?.setSelectedValue?.(telemetrySelection, {rerender: true});
      updateToggleSummary();
    }

    const loaded = payload?.functionsLoaded;

    if (loaded === true) {
      functionsLoaded = true;
      functionDropdown?.setLoading?.(false);
      document.getElementById('functionDropdown')?.classList.remove('pi-dropdown--error');
      populateFunctionsDropdown(payload.functions || []);
    }

    if (loaded === false) {
      functionsLoaded = false;
      allOptions = [];
      detailOptions = [];
      updateBindingIssue();
      updateExecutionMode();
      document.getElementById('functionDropdown')?.classList.add('pi-dropdown--error');
      functionDropdown?.setLoading?.(true, {
        key: 'PropertyInspector.Common.Status.NoInstallationDetected',
        fallback: 'No installation detected. Set custom path.'
      });
      functionDropdown?.setItems?.([]);
      updateFunctionDetails(null);
    }
  });

  SCPI?.i18n?.onChange?.(() => {
    updateBindingIssue();
    refreshDirectActions({preserveInput: true});
    updateFunctionDetails(getSelectedOption() ||
      detailOptions.find(o => o.value === currentFunctionValue || o.legacyValue === currentFunctionValue));
    updateExecutionMode();
    updateToggleSummary();
  });

  // #endregion

  // #region Event Listeners

  SCPI?.util?.onDocumentReady?.(async () => {
    const initialFunctionRevision = functionRevision;
    const initialTelemetryRevision = telemetrySelectionRevision;
    const initialDirectRevision = directRevision;
    const initialDirectLabelRevision = directLabelRevision;
    const initialInstrumentDesignRevision = instrumentDesignRevision;
    await Promise.all([
      getFunctionSetting().then(value => {
        if (functionRevision !== initialFunctionRevision) return;
        currentFunctionValue = String(value || '');
        selectFunctionByValue(currentFunctionValue);
      }),
      getTelemetrySelection().then(value => {
        if (telemetrySelectionRevision !== initialTelemetryRevision) return;
        telemetrySelection = String(value || '');
        telemetryDropdown?.setSelectedValue?.(telemetrySelection, {rerender: false});
        updateToggleSummary();
      }),
      getDirectSelection().then(value => {
        if (directRevision !== initialDirectRevision) return;
        directSelection = String(value || '');
        directDropdown?.setSelectedValue?.(directSelection, {rerender: false});
        updateExecutionMode();
      }),
      getDirectLabel().then(value => {
        if (directLabelRevision !== initialDirectLabelRevision) return;
        if (directLabel) directLabel.checked = value !== false;
      }),
      getInstrumentDesign().then(value => {
        if (instrumentDesign && instrumentDesignRevision === initialInstrumentDesignRevision)
          instrumentDesign.value = designs.has(value) ? value : 'automatic';
      }),
      ...loadToggleControls.map(load => load())
    ]);
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });

  // #endregion
})();
