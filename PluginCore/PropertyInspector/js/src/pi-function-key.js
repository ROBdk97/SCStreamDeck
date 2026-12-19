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

  let telemetrySelection = '';
  let telemetrySelectionRevision = 0;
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
    onSelect: item => {
      telemetrySelectionRevision++;
      telemetrySelection = String(item?.value || '');
      telemetryDropdown?.setSelectedValue?.(telemetrySelection, {rerender: true});
      setTelemetrySelection(telemetrySelection);
    }
  });
  const [getTelemetrySelection, setTelemetrySelection] = globalThis.SDPIComponents.useSettings(
    'telemetrySelection',
    value => {
      telemetrySelectionRevision++;
      telemetrySelection = String(value || '');
      telemetryDropdown?.setSelectedValue?.(telemetrySelection, {rerender: true});
    }
  );
  telemetryDropdown?.setLoading?.(true);

  const executionMode = document.getElementById('executionMode');
  let preferTelemetry = false;
  let telemetryActions = new Set();
  function updateExecutionMode() {
    if (!executionMode) return;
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
    const opt = allOptions.find(o => o.value === value || o.legacyValue === value);
    if (!opt) {
      functionDropdown?.setSelectedValue?.(value, {rerender: false});
      updateFunctionDetails(null);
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

  // #endregion

  // #region Details Rendering

  /**
   * Render function details panel with binding information
   * @param {Object|null} opt - The option object (contains details), null for empty state
   */
  function updateFunctionDetails(opt) {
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
    if (Array.isArray(payload?.telemetryToggles)) {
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
    }

    const loaded = payload?.functionsLoaded;

    if (loaded === true) {
      functionDropdown?.setLoading?.(false);
      document.getElementById('functionDropdown')?.classList.remove('pi-dropdown--error');
      populateFunctionsDropdown(payload.functions || []);
    }

    if (loaded === false) {
      allOptions = [];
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
    updateFunctionDetails(getSelectedOption());
    updateExecutionMode();
  });

  // #endregion

  // #region Event Listeners

  SCPI?.util?.onDocumentReady?.(async () => {
    const initialFunctionRevision = functionRevision;
    const initialTelemetryRevision = telemetrySelectionRevision;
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
      })
    ]);
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });

  // #endregion
})();
