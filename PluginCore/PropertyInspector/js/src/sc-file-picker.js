//// ****************************************************************
// * SC File Picker
// * Reusable file picker wiring for Property Inspector pages
//// ****************************************************************

(function () {
  const root = globalThis;

  function resolveText(spec, fallback = '') {
    const resolver = root.SCPI?.i18n?.resolveSpec;
    if (typeof resolver === 'function') {
      return resolver(spec, fallback);
    }

    return typeof spec === 'string' ? spec : String(fallback ?? '');
  }

  function safeDecodeURIComponent(value) {
    try {
      return decodeURIComponent(value);
    } catch (_) {
      return value;
    }
  }

  function sanitizeFilePath(path) {
    if (typeof path !== 'string') {
      return '';
    }
    return safeDecodeURIComponent(String(path).replace(/^C:\\fakepath\\/i, ''));
  }

  function getFileName(path) {
    if (typeof path !== 'string' || path.length === 0) {
      return '';
    }
    return path.split('\\').pop().split('/').pop();
  }

  function ensureFilePickerMarkup(rootEl, opts = {}) {
    const existing = rootEl.querySelector('.file-picker-container');
    if (existing) {
      return;
    }

    const accept = typeof opts.accept === 'string' ? opts.accept : (rootEl.getAttribute('data-accept') || '');
    const placeholderText = resolveText(
      opts.placeholderText !== undefined ? opts.placeholderText : (rootEl.getAttribute('data-placeholder') || ''),
      'No file selected'
    );
    const buttonText = resolveText(
      opts.buttonText !== undefined ? opts.buttonText : (rootEl.getAttribute('data-button-text') || ''),
      'FILE'
    );
    const selectTitle = resolveText(
      opts.selectTitle !== undefined ? opts.selectTitle : (rootEl.getAttribute('data-select-title') || ''),
      'Select file'
    );
    const clearTitle = resolveText(
      opts.clearTitle !== undefined ? opts.clearTitle : (rootEl.getAttribute('data-clear-title') || ''),
      'Clear'
    );

    const container = document.createElement('div');
    container.className = 'file-picker-container';

    const input = document.createElement('input');
    input.type = 'file';
    input.style.display = 'none';
    if (accept) {
      input.setAttribute('accept', accept);
    }

    const display = document.createElement('div');
    display.className = 'file-picker-display';

    const filename = document.createElement('span');
    filename.className = 'filename-text';
    filename.textContent = placeholderText;
    display.appendChild(filename);

    const selectButton = document.createElement('button');
    selectButton.className = 'file-picker-button';
    selectButton.type = 'button';
    selectButton.title = selectTitle;

    const buttonIcon = document.createElement('span');
    buttonIcon.className = 'button-icon';
    buttonIcon.textContent = buttonText;
    selectButton.appendChild(buttonIcon);

    const clearButton = document.createElement('button');
    clearButton.className = 'file-picker-clear';
    clearButton.type = 'button';
    clearButton.title = clearTitle;
    clearButton.disabled = true;
    clearButton.textContent = 'X';

    container.appendChild(input);
    container.appendChild(display);
    container.appendChild(selectButton);
    container.appendChild(clearButton);

    rootEl.replaceChildren(container);
  }

  function createFilePicker(options = {}, elements = null) {
    const rootId = options.rootId;
    const rootEl = rootId ? document.getElementById(rootId) : null;
    if (!rootEl && !elements) {
      return null;
    }

    if (rootEl) ensureFilePickerMarkup(rootEl, options);

    const filenameSelector = options.filenameSelector || '.filename-text';
    const placeholderSpec = options.placeholderText !== undefined
      ? options.placeholderText
      : {key: 'PropertyInspector.Common.FilePicker.NoFileSelected', fallback: 'No file selected'};
    const buttonTextSpec = options.buttonText !== undefined
      ? options.buttonText
      : {key: 'PropertyInspector.Common.FilePicker.Button', fallback: 'FILE'};
    const selectTitleSpec = options.selectTitle !== undefined
      ? options.selectTitle
      : {key: 'PropertyInspector.Common.FilePicker.SelectFile', fallback: 'Select file'};
    const clearTitleSpec = options.clearTitle !== undefined
      ? options.clearTitle
      : {key: 'PropertyInspector.Common.FilePicker.Clear', fallback: 'Clear'};
    const settingsKey = options.settingsKey;
    const displayMode = options.displayMode || 'basename'; // 'basename' | 'full'
    const onValueChanged = typeof options.onValueChanged === 'function' ? options.onValueChanged : null;
    const initialValue = typeof options.initialValue === 'string' ? options.initialValue : '';

    const inputEl = elements?.inputEl ?? rootEl?.querySelector('input[type="file"]');
    const buttonEl = elements?.buttonEl ?? rootEl?.querySelector('.file-picker-button');
    const clearEl = elements?.clearEl ?? rootEl?.querySelector('.file-picker-clear');
    const displayEl = elements?.displayEl ?? rootEl?.querySelector('.file-picker-display');
    const filenameEl = displayEl?.querySelector(filenameSelector);

    if (!inputEl || !buttonEl || !clearEl || !displayEl || !filenameEl) {
      return null;
    }

    function getPlaceholderText() {
      return resolveText(placeholderSpec, 'No file selected');
    }

    function refreshTexts() {
      const buttonText = resolveText(buttonTextSpec, 'FILE');
      const selectTitle = resolveText(selectTitleSpec, 'Select file');
      const clearTitle = resolveText(clearTitleSpec, 'Clear');

      buttonEl.title = selectTitle;
      buttonEl.setAttribute('aria-label', selectTitle);
      clearEl.title = clearTitle;
      clearEl.setAttribute('aria-label', clearTitle);

      const buttonIcon = buttonEl.querySelector('.button-icon');
      if (buttonIcon) {
        buttonIcon.textContent = buttonText;
      }

      if (!currentValue) {
        render('');
      }
    }

    let currentValue = '';
    let revision = 0;
    let setSetting = null;

    function render(value) {
      const hasValue = typeof value === 'string' && value.length > 0;
      const text = hasValue
        ? (displayMode === 'full' ? value : getFileName(value))
        : getPlaceholderText();

      filenameEl.textContent = text;
      filenameEl.title = hasValue ? value : '';
      clearEl.disabled = !hasValue;
    }

    function setValue(value, opts = {}) {
      const persist = opts.persist !== false;
      const silent = !!opts.silent;

      const next = typeof value === 'string' ? value : '';
      revision++;
      currentValue = next;
      render(currentValue);

      if (!silent && onValueChanged) {
        try {
          onValueChanged(currentValue);
        } catch (_) {
          // Ignore.
        }
      }

      if (!persist || !setSetting) {
        return;
      }

      setSetting(next.length > 0 ? next : null);
    }

    function clear() {
      inputEl.value = '';
      setValue('', {persist: true});
    }

    buttonEl.addEventListener('click', () => {
      inputEl.click();
    });

    inputEl.addEventListener('change', (event) => {
      const file = event?.target?.files?.[0];
      const rawValue = event?.target?.value || '';
      const sanitizedValue = sanitizeFilePath(rawValue);
      const selectedPath = file?.path || sanitizedValue;

      if (selectedPath) {
        setValue(selectedPath, {persist: true});
        return;
      }

      // Fallback: show the file name even if the sandbox hides the path.
      if (file?.name) {
        render(file.name);
      }
    });

    clearEl.addEventListener('click', () => {
      clear();
    });

    render('');
    if (rootEl) {
      refreshTexts();
      root.SCPI?.i18n?.onChange?.(refreshTexts);
    }

    if (initialValue) {
      setValue(initialValue, {persist: false, silent: true});
    }

    if (typeof settingsKey === 'string' && settingsKey.length > 0 && root.SDPIComponents?.useSettings) {
      const [getSetting, saveSetting] = root.SDPIComponents.useSettings(settingsKey, (value) => {
        revision++;
        const next = typeof value === 'string' ? value : '';
        if (next !== currentValue) {
          setValue(next, {persist: false});
        }
      });
      setSetting = saveSetting;

      const initialRevision = revision;
      Promise
        .resolve(getSetting())
        .then((value) => {
          if (revision === initialRevision) {
            setValue(typeof value === 'string' ? value : '', {persist: false});
          }
        })
        .catch(() => {
          // Ignore.
        });
    }

    return {
      setValue,
      clear,
      getValue: () => currentValue
    };
  }

  function initFilePicker(options = {}) {
    if (typeof options.rootId === 'string' && options.rootId.length > 0) {
      return createFilePicker(options);
    }
    return createFilePicker(options, {
      inputEl: document.getElementById(options.inputId),
      buttonEl: document.getElementById(options.buttonId),
      clearEl: document.getElementById(options.clearId),
      displayEl: document.getElementById(options.displayId)
    });
  }

  const SCPI = root.SCPI = root.SCPI || {};
  SCPI.ui = SCPI.ui || {};
  SCPI.ui.filePicker = {
    createFilePicker,
    initFilePicker
  };

  // Back-compat
  root.SCFilePicker = root.SCFilePicker || {
    initFilePicker
  };
})();
