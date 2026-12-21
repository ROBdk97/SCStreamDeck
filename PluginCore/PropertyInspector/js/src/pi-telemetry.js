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
  let rules = [];
  let ruleFunctions = [];
  let ruleTelemetryActions = [];
  const rulePickers = new Map();
  const text = (key, fallback) => SCPI?.i18n?.t?.(`PropertyInspector.Telemetry.${key}`, fallback) || fallback;
  const maxRuleImageBytes = 8 * 1024 * 1024;
  const maxEmbeddedImageLength = 256 * 1024;
  function embedRuleImage(file) {
    return new Promise((resolve, reject) => {
      if (!file || file.size <= 0 || file.size > maxRuleImageBytes) {
        reject(new Error('size'));
        return;
      }
      const reader = new FileReader();
      reader.onerror = () => reject(new Error('invalid'));
      reader.onload = () => {
        const image = new Image();
        image.onerror = () => reject(new Error('invalid'));
        image.onload = () => {
          try {
            const width = image.naturalWidth;
            const height = image.naturalHeight;
            if (!width || !height) throw new Error('invalid');
            const scale = Math.min(1, 144 / Math.max(width, height));
            const canvas = document.createElement('canvas');
            canvas.width = Math.max(1, Math.round(width * scale));
            canvas.height = Math.max(1, Math.round(height * scale));
            const context = canvas.getContext('2d');
            if (!context) throw new Error('invalid');
            context.drawImage(image, 0, 0, canvas.width, canvas.height);
            const data = canvas.toDataURL('image/png');
            if (!data.startsWith('data:image/png;base64,') || data.length > maxEmbeddedImageLength)
              throw new Error('size');
            resolve(data);
          } catch (error) {
            reject(error);
          }
        };
        image.src = reader.result;
      };
      reader.readAsDataURL(file);
    });
  }
  const controls = {
    precision: 'fieldPrecision', multiplier: 'fieldMultiplier', unit: 'fieldUnit',
    numberFormat: 'fieldNumberFormat', direction: 'fieldDirection',
    warning: 'fieldWarning', danger: 'fieldDanger', critical: 'fieldCritical', warningColors: 'fieldWarningColors',
    dialMinimum: 'fieldDialMinimum', dialMaximum: 'fieldDialMaximum'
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
    renderSummary();
  });
  function initVisibilitySetting(key, defaultValue = true, changed) {
    const checkbox = document.getElementById(key);
    if (!checkbox) return () => {};
    const setting = bindSetting(key, value => {
      checkbox.checked = typeof value === 'boolean' ? value : defaultValue;
      changed?.(checkbox.checked);
      renderSummary();
    });
    checkbox.addEventListener('change', () => setting.save(checkbox.checked));
    return setting.load;
  }
  const initLabel = initVisibilitySetting('showLabel');
  const initValue = initVisibilitySetting('showValue');
  const initInstrumentStyle = initVisibilitySetting('instrumentStyle', !globalThis.SCPI_ADAPTIVE_TELEMETRY);
  let telemetryDialEnabled = false;
  function updateDialInstrumentVisibility() {
    const options = document.getElementById('dialInstrumentOptions');
    if (options) options.hidden = !telemetryDialEnabled &&
      !document.getElementById('telemetryDisplayEnabled')?.checked;
  }
  const initDisplayEnabled = initVisibilitySetting('telemetryDisplayEnabled', false, updateDialInstrumentVisibility);
  function applyDialMode(enabled) {
    telemetryDialEnabled = enabled;
    SCPI?.dialAction?.setTelemetryMode?.(enabled);
    const options = document.getElementById('telemetryDialOptions');
    if (options) options.hidden = !enabled;
    for (const id of ['telemetryCaptionOptions', 'telemetryCaptionLabel']) {
      const caption = document.getElementById(id);
      if (caption) caption.hidden = enabled;
    }
    updateDialInstrumentVisibility();
  }
  const dialModeSelect = document.getElementById('axisMode');
  const initDialMode = dialModeSelect ? (() => {
    const setting = bindSetting('telemetryDialMode', value => applyDialMode(value === true));
    const selectMode = mode => setting.save(mode === 'telemetry');
    if (typeof SCPI?.dialAction?.setModeSelectionHandler === 'function') {
      SCPI.dialAction.setModeSelectionHandler(selectMode);
    } else {
      dialModeSelect.addEventListener('change', () => selectMode(dialModeSelect.value));
    }
    return setting.load;
  })() : initVisibilitySetting('telemetryDialMode', false, applyDialMode);
  const initCompact = initVisibilitySetting('compactDisplay', false);
  const initActions = initVisibilitySetting('allowActions', false);
  const initRulesEnabled = initVisibilitySetting('telemetryRulesEnabled', false);
  const dialInstrumentInput = document.getElementById('dialInstrumentDesign');
  const dialInstrumentSetting = dialInstrumentInput ? bindSetting('dialInstrumentDesign', value => {
    dialInstrumentInput.value = ['digital', 'bar', 'gauge', 'vertical', 'compass'].includes(value) ? value : 'classic';
  }) : null;
  dialInstrumentInput?.addEventListener('change', () => dialInstrumentSetting.save(dialInstrumentInput.value));
  const rulesRoot = document.getElementById('telemetryRules');
  const rulesSetting = rulesRoot ? bindSetting('telemetryRules', value => {
    rules = Array.isArray(value) ? value.slice(0, 32).map(rule => ({
      match: rule?.match === 'any' ? 'any' : 'all',
      text: typeof rule?.text === 'string' ? rule.text : '',
      accent: ['normal', 'warning', 'danger', 'critical'].includes(rule?.accent) ? rule.accent : '',
      soundPath: typeof rule?.soundPath === 'string' ? rule.soundPath : '',
      imagePath: typeof rule?.imagePath === 'string' ? rule.imagePath : '',
      blink: rule?.blink === true,
      pressActionType: ['function', 'telemetry'].includes(rule?.pressActionType) ? rule.pressActionType : '',
      pressActionValue: typeof rule?.pressActionValue === 'string' ? rule.pressActionValue : '',
      pressActions: Array.isArray(rule?.pressActions)
        ? rule.pressActions.map(action => action && typeof action === 'object' && !Array.isArray(action) ? {...action} : action)
        : rule?.pressActions === undefined ? [] : rule.pressActions,
      conditions: Array.isArray(rule?.conditions) ? rule.conditions.slice(0, 8).map(condition => ({
        field: typeof condition?.field === 'string' ? condition.field : '',
        operator: typeof condition?.operator === 'string' ? condition.operator : 'eq',
        value: typeof condition?.value === 'string' ? condition.value : ''
      })) : []
    })) : [];
    renderRules();
  }) : null;

  function button(caption, handler, disabled = false) {
    const element = document.createElement('button');
    element.type = 'button';
    element.className = 'pi-button';
    element.textContent = caption;
    element.disabled = disabled;
    element.addEventListener('click', handler);
    return element;
  }
  function option(value, caption) {
    const element = document.createElement('option');
    element.value = value;
    element.textContent = caption;
    return element;
  }

  function savedRuleOption(value, choices) {
    const item = choices.find(choice => choice?.legacyValue === value);
    if (!item) return option(value, value);
    return option(value, `${item.group ? `${item.group} / ` : ''}${item.text || value}`);
  }
  function refreshRuleFields() {
    if (!rulesRoot) return;
    for (const select of rulesRoot.querySelectorAll('select[data-rule-field]')) {
      const current = select.value;
      select.replaceChildren(option('', text('RuleChooseField', 'Choose a field')));
      const fields = items.filter(item => String(item?.value || '').startsWith('field:'));
      if (current && !fields.some(item => item.value === current))
        select.appendChild(option(current, current));
      for (const field of fields)
        select.appendChild(option(field.value, `${field.group} / ${field.text}`));
      select.value = current;
      refreshRulePicker(select);
    }
  }
  function refreshRulePicker(select) {
    const picker = rulePickers.get(select);
    if (!picker) return;
    picker.setItems(Array.from(select.options, item => ({value: item.value, text: item.textContent})));
    if (!picker.isOpen()) picker.setSelectedValue(select.value);
  }
  function makeRulePicker(select) {
    const init = SCPI?.ui?.dropdown?.initDropdown;
    if (!init || typeof select.after !== 'function' || select.hidden || select.disabled) return;
    const root = document.createElement('div');
    root.className = 'pi-dropdown pi-rule-picker';
    select.after(root);
    const picker = init({
      rootElement: root,
      searchEnabled: true,
      displaySelectedInInput: true,
      ariaLabel: select.getAttribute('aria-label'),
      onClear: () => {
        select.value = '';
        select.dispatchEvent(new Event('change', {bubbles: true}));
      },
      onSelect: item => {
        select.value = item.value;
        select.dispatchEvent(new Event('change', {bubbles: true}));
      }
    });
    if (!picker) { root.remove(); return; }
    select.hidden = true;
    rulePickers.set(select, picker);
    refreshRulePicker(select);
  }
  function renderRules() {
    renderSummary();
    if (!rulesRoot) return;
    for (const picker of rulePickers.values()) picker.dispose?.();
    rulePickers.clear();
    const expandedSequences = Array.from(rulesRoot.children, section =>
      Array.from(section.children).some(child => child.tagName?.toLowerCase() === 'details' && child.open));
    rulesRoot.replaceChildren();
    rules.forEach((rule, index) => {
      const section = document.createElement('div');
      section.className = 'pi-section';
      const title = document.createElement('div');
      title.className = 'pi-section__header';
      title.textContent = `${text('Rule', 'Rule')} ${index + 1}`;
      section.appendChild(title);
      const match = document.createElement('select');
      match.appendChild(option('all', text('RuleAll', 'All conditions')));
      match.appendChild(option('any', text('RuleAny', 'Any condition')));
      match.value = rule.match;
      match.addEventListener('change', () => { rule.match = match.value; rulesSetting.save(rules); });
      section.appendChild(match);
      const titleInput = document.createElement('input');
      titleInput.type = 'text';
      titleInput.value = rule.text;
      titleInput.placeholder = text('RuleText', 'Title when matched');
      titleInput.setAttribute('aria-label', text('RuleText', 'Title when matched'));
      titleInput.addEventListener('input', () => { rule.text = titleInput.value; });
      titleInput.addEventListener('change', () => rulesSetting.save(rules));
      section.appendChild(titleInput);
      const accentLabel = document.createElement('label');
      accentLabel.className = 'pi-picker-row';
      const accentCaption = document.createElement('span');
      accentCaption.textContent = text('RuleAccent', 'Instrument accent');
      accentLabel.appendChild(accentCaption);
      const accent = document.createElement('select');
      accent.setAttribute('aria-label', text('RuleAccent', 'Instrument accent'));
      for (const [value, caption] of [
        ['', text('RuleAccentAuto', 'Automatic')],
        ['normal', text('RuleAccentNormal', 'Theme accent')],
        ['warning', text('RuleAccentWarning', 'Warning')],
        ['danger', text('RuleAccentDanger', 'Danger')],
        ['critical', text('RuleAccentCritical', 'Critical')]
      ]) accent.appendChild(option(value, caption));
      accent.value = rule.accent;
      accent.addEventListener('change', () => { rule.accent = accent.value; rulesSetting.save(rules); });
      accentLabel.appendChild(accent);
      section.appendChild(accentLabel);
      const blinkLabel = document.createElement('label');
      blinkLabel.className = 'pi-rule-blink';
      const blink = document.createElement('input');
      blink.type = 'checkbox';
      blink.className = 'pi-rule-blink__input';
      blink.checked = rule.blink === true;
      blink.addEventListener('change', () => { rule.blink = blink.checked; rulesSetting.save(rules); });
      blinkLabel.appendChild(blink);
      const blinkCaption = document.createElement('span');
      blinkCaption.textContent = text('RuleBlink', 'Blink generated title');
      blinkLabel.appendChild(blinkCaption);
      section.appendChild(blinkLabel);
      const imageRow = document.createElement('div');
      imageRow.className = 'pi-picker-row pi-picker-row--stacked';
      const imageCaption = document.createElement('span');
      imageCaption.textContent = text('RuleImage', 'Rule image');
      imageRow.appendChild(imageCaption);
      const imageInput = document.createElement('input');
      imageInput.type = 'file';
      imageInput.accept = '.png,.jpg,.jpeg';
      imageInput.style.display = 'none';
      imageInput.setAttribute('aria-label', text('RuleImage', 'Rule image'));
      imageRow.appendChild(imageInput);
      const imagePath = document.createElement('input');
      imagePath.type = 'text';
      const embeddedImage = rule.imagePath.startsWith('data:image/');
      imagePath.value = embeddedImage ? text('RuleImageEmbedded', 'Image embedded in profile') : rule.imagePath || '';
      imagePath.readOnly = embeddedImage;
      imagePath.placeholder = text('RuleNoImage', 'Use existing image');
      imagePath.setAttribute('aria-label', text('RuleImage', 'Rule image'));
      imagePath.addEventListener('input', () => { rule.imagePath = imagePath.value; });
      imagePath.addEventListener('change', () => rulesSetting.save(rules));
      imageRow.appendChild(imagePath);
      const imageStatus = document.createElement('span');
      imageStatus.setAttribute('role', 'status');
      imageInput.addEventListener('change', async event => {
        const file = event.target.files?.[0];
        if (!file) return;
        try {
          const data = await embedRuleImage(file);
          if (!rules.includes(rule)) return;
          rule.imagePath = data;
          rulesSetting.save(rules);
        } catch (error) {
          imageStatus.textContent = error?.message === 'size'
            ? text('RuleImageTooLarge', 'Image is too large (maximum 8 MB).')
            : text('RuleImageInvalid', 'Could not read this image. Choose a PNG or JPEG file.');
        }
      });
      imageRow.appendChild(button(text('RuleChooseImage', 'Choose image'), () => imageInput.click()));
      imageRow.appendChild(button(text('RuleClearImage', 'Clear image'), () => {
        rule.imagePath = '';
        rulesSetting.save(rules);
      }, !rule.imagePath));
      imageRow.appendChild(imageStatus);
      section.appendChild(imageRow);
      const pressActionLabel = document.createElement('label');
      pressActionLabel.className = 'pi-picker-row';
      const pressActionCaption = document.createElement('span');
      pressActionCaption.textContent = text('RulePressAction', 'Press action');
      pressActionLabel.appendChild(pressActionCaption);
      const pressActionType = document.createElement('select');
      pressActionType.setAttribute('aria-label', text('RulePressAction', 'Press action'));
      for (const [value, caption] of [
        ['', text('RuleActionNone', 'Use configured default')],
        ['function', text('RuleActionFunction', 'Keyboard/mouse function')],
        ['telemetry', text('RuleActionTelemetry', 'Direct telemetry action')]
      ]) pressActionType.appendChild(option(value, caption));
      pressActionType.value = rule.pressActionType;
      pressActionType.addEventListener('change', () => {
        rule.pressActionType = pressActionType.value;
        rule.pressActionValue = '';
        rulesSetting.save(rules);
      });
      pressActionLabel.appendChild(pressActionType);
      section.appendChild(pressActionLabel);
      const pressActionValue = document.createElement('select');
      pressActionValue.setAttribute('data-rule-search', '');
      pressActionValue.setAttribute('aria-label', text('RulePressAction', 'Press action'));
      const actionOptions = rule.pressActionType === 'function' ? ruleFunctions
        : rule.pressActionType === 'telemetry' ? ruleTelemetryActions : [];
      const actionPlaceholder = rule.pressActionType === 'function'
        ? text('RuleChooseFunction', 'Choose a function')
        : text('RuleChooseTelemetry', 'Choose a telemetry action');
      pressActionValue.appendChild(option('', actionPlaceholder));
      if (rule.pressActionValue && !actionOptions.some(item => item.value === rule.pressActionValue))
        pressActionValue.appendChild(savedRuleOption(rule.pressActionValue, actionOptions));
      for (const item of actionOptions) {
        const group = String(item?.group || '');
        const label = String(item?.text || item?.value || '');
        const unavailable = item?.available === false
          ? ` (${text('RuleActionUnavailable', 'Unavailable')})` : '';
        pressActionValue.appendChild(option(String(item?.value || ''),
          `${group ? `${group} / ` : ''}${label}${unavailable}`));
      }
      pressActionValue.value = rule.pressActionValue;
      pressActionValue.disabled = !rule.pressActionType;
      pressActionValue.hidden = !rule.pressActionType;
      pressActionValue.addEventListener('change', () => {
        rule.pressActionValue = pressActionValue.value;
        rulesSetting.save(rules);
      });
      section.appendChild(pressActionValue);
      const sequence = document.createElement('details');
      sequence.className = 'pi-section pi-rule-sequence';
      sequence.open = expandedSequences[index] === true;
      const sequenceTitle = document.createElement('summary');
      sequenceTitle.textContent = text('RuleSequence', 'Action sequence');
      sequence.appendChild(sequenceTitle);
      const sequenceHelp = document.createElement('div');
      sequenceHelp.className = 'pi-content-box';
      sequenceHelp.textContent = text('RuleSequenceHelp', 'When steps are present they replace the single press action. Steps run once in order and stop on failure. Keyboard steps are single presses, not held inputs.');
      sequence.appendChild(sequenceHelp);
      const actions = Array.isArray(rule.pressActions) ? rule.pressActions : null;
      if (!actions) {
        const invalid = document.createElement('div');
        invalid.className = 'pi-content-box';
        invalid.textContent = text('RuleSequenceInvalid', 'Invalid sequence; clear it before adding steps.');
        sequence.appendChild(invalid);
        sequence.appendChild(button(text('RuleClearSequence', 'Clear sequence'), () => {
          rule.pressActions = [];
          rulesSetting.save(rules);
        }));
      } else {
        actions.forEach((action, actionIndex) => {
          const row = document.createElement('div');
          row.className = 'pi-section';
          if (action && typeof action === 'object' && !Array.isArray(action)) {
            const type = document.createElement('select');
            type.setAttribute('aria-label', text('RuleActionType', 'Action type'));
            if (action.type !== 'function' && action.type !== 'telemetry')
              type.appendChild(option(String(action.type || ''), String(action.type || text('RuleActionType', 'Action type'))));
            type.appendChild(option('function', text('RuleActionFunction', 'Keyboard/mouse function')));
            type.appendChild(option('telemetry', text('RuleActionTelemetry', 'Direct telemetry action')));
            type.value = String(action.type || '');
            type.addEventListener('change', () => {
              action.type = type.value;
              action.value = '';
              rulesSetting.save(rules);
            });
            row.appendChild(type);
            const value = document.createElement('select');
            value.setAttribute('data-rule-search', '');
            value.setAttribute('aria-label', text('RulePressAction', 'Press action'));
            const choices = action.type === 'function' ? ruleFunctions : action.type === 'telemetry' ? ruleTelemetryActions : [];
            value.appendChild(option('', action.type === 'function'
              ? text('RuleChooseFunction', 'Choose a function') : text('RuleChooseTelemetry', 'Choose a telemetry action')));
            if (action.value && !choices.some(item => item.value === action.value))
              value.appendChild(savedRuleOption(String(action.value), choices));
            for (const item of choices) {
              const label = String(item?.text || item?.value || '');
              const unavailable = item?.available === false ? ` (${text('RuleActionUnavailable', 'Unavailable')})` : '';
              value.appendChild(option(String(item?.value || ''), `${item?.group ? `${item.group} / ` : ''}${label}${unavailable}`));
            }
            value.value = String(action.value || '');
            value.addEventListener('change', () => { action.value = value.value; rulesSetting.save(rules); });
            row.appendChild(value);
            const delayLabel = document.createElement('label');
            delayLabel.className = 'pi-picker-row';
            const delayCaption = document.createElement('span');
            delayCaption.textContent = text('RuleDelay', 'Delay before step (ms)');
            delayLabel.appendChild(delayCaption);
            const delay = document.createElement('input');
            delay.type = 'number';
            delay.min = '0';
            delay.max = '2000';
            delay.step = '1';
            delay.value = action.delayMs ?? 0;
            delay.setAttribute('aria-label', text('RuleDelay', 'Delay before step (ms)'));
            delay.addEventListener('change', () => {
              action.delayMs = delay.value === '' ? 0 : Number(delay.value);
              rulesSetting.save(rules);
            });
            delayLabel.appendChild(delay);
            row.appendChild(delayLabel);
          } else {
            const invalid = document.createElement('div');
            invalid.textContent = text('RuleSequenceInvalidStep', 'Invalid step; remove it.');
            row.appendChild(invalid);
          }
          row.appendChild(button(text('Up', 'Up'), () => {
            [actions[actionIndex - 1], actions[actionIndex]] = [actions[actionIndex], actions[actionIndex - 1]];
            rulesSetting.save(rules);
          }, actionIndex === 0));
          row.appendChild(button(text('Down', 'Down'), () => {
            [actions[actionIndex + 1], actions[actionIndex]] = [actions[actionIndex], actions[actionIndex + 1]];
            rulesSetting.save(rules);
          }, actionIndex === actions.length - 1));
          row.appendChild(button(text('Remove', 'Remove'), () => {
            actions.splice(actionIndex, 1);
            rulesSetting.save(rules);
          }));
          sequence.appendChild(row);
        });
        sequence.appendChild(button(text('RuleAddStep', 'Add step'), () => {
          actions.push({type: 'function', value: '', delayMs: 0});
          rulesSetting.save(rules);
        }, actions.length >= 8));
      }
      section.appendChild(sequence);
      const soundRow = document.createElement('div');
      soundRow.className = 'pi-picker-row pi-picker-row--stacked';
      const soundCaption = document.createElement('span');
      soundCaption.textContent = text('RuleSound', 'Entry sound');
      soundRow.appendChild(soundCaption);
      const soundInput = document.createElement('input');
      soundInput.type = 'file';
      soundInput.accept = '.wav,.mp3';
      soundInput.style.display = 'none';
      soundInput.setAttribute('aria-label', text('RuleSound', 'Entry sound'));
      soundRow.appendChild(soundInput);
      const soundPath = document.createElement('input');
      soundPath.type = 'text';
      soundPath.value = rule.soundPath;
      soundPath.placeholder = text('RuleNoSound', 'No sound');
      soundPath.setAttribute('aria-label', text('RuleSound', 'Entry sound'));
      soundPath.addEventListener('input', () => { rule.soundPath = soundPath.value; });
      soundPath.addEventListener('change', () => rulesSetting.save(rules));
      soundRow.appendChild(soundPath);
      const soundStatus = document.createElement('span');
      soundStatus.setAttribute('role', 'status');
      soundInput.addEventListener('change', event => {
        const path = event.target.files?.[0]?.path || event.target.value || '';
        if (!path || /^C:\\fakepath\\/i.test(path)) {
          if (path || event.target.files?.length) soundStatus.textContent = text('RuleSoundPathUnavailable', 'Could not read the file path. Enter it manually.');
          return;
        }
        rule.soundPath = path;
        rulesSetting.save(rules);
      });
      soundRow.appendChild(button(text('RuleChooseSound', 'Choose sound'), () => soundInput.click()));
      soundRow.appendChild(button(text('RuleClearSound', 'Clear sound'), () => {
        rule.soundPath = '';
        rulesSetting.save(rules);
      }, !rule.soundPath));
      section.appendChild(soundRow);
      section.appendChild(soundStatus);
      rule.conditions.forEach((condition, conditionIndex) => {
        const row = document.createElement('div');
        row.className = 'pi-section';
        const field = document.createElement('select');
        field.setAttribute('data-rule-search', '');
        field.setAttribute('data-rule-field', '');
        field.setAttribute('aria-label', text('RuleField', 'Condition field'));
        field.appendChild(option(condition.field, condition.field));
        field.value = condition.field;
        field.addEventListener('change', () => { condition.field = field.value; rulesSetting.save(rules); });
        row.appendChild(field);
        const operator = document.createElement('select');
        operator.setAttribute('aria-label', text('RuleOperator', 'Comparison'));
        for (const [value, caption] of [['eq', '='], ['ne', '!='], ['lt', '<'], ['le', '<='], ['gt', '>'], ['ge', '>=']])
          operator.appendChild(option(value, caption));
        operator.value = condition.operator;
        operator.addEventListener('change', () => { condition.operator = operator.value; rulesSetting.save(rules); });
        row.appendChild(operator);
        const value = document.createElement('input');
        value.type = 'text';
        value.value = condition.value;
        value.placeholder = text('RuleValue', 'Comparison value');
        value.setAttribute('aria-label', text('RuleValue', 'Comparison value'));
        value.addEventListener('input', () => { condition.value = value.value; });
        value.addEventListener('change', () => rulesSetting.save(rules));
        row.appendChild(value);
        row.appendChild(button(text('InsertField', 'Insert value in title'), () => {
          rule.text += `{${condition.field}}`;
          rulesSetting.save(rules);
        }, !condition.field));
        row.appendChild(button(text('Remove', 'Remove'), () => {
          rule.conditions.splice(conditionIndex, 1);
          rulesSetting.save(rules);
        }));
        section.appendChild(row);
      });
      section.appendChild(button(text('AddCondition', 'Add condition'), () => {
        rule.conditions.push({field: '', operator: 'eq', value: ''});
        rulesSetting.save(rules);
      }, rule.conditions.length >= 8));
      section.appendChild(button(text('Up', 'Up'), () => {
        [rules[index - 1], rules[index]] = [rules[index], rules[index - 1]];
        rulesSetting.save(rules);
      }, index === 0));
      section.appendChild(button(text('Down', 'Down'), () => {
        [rules[index + 1], rules[index]] = [rules[index], rules[index + 1]];
        rulesSetting.save(rules);
      }, index === rules.length - 1));
      section.appendChild(button(text('Remove', 'Remove'), () => {
        rules.splice(index, 1);
        rulesSetting.save(rules);
      }));
      rulesRoot.appendChild(section);
    });
    refreshRuleFields();
    for (const select of rulesRoot.querySelectorAll('select[data-rule-search]')) makeRulePicker(select);
    const add = document.getElementById('addTelemetryRule');
    if (add) add.disabled = rules.length >= 32;
  }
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
    const data = fieldDisplay.field === selected ? {...fieldDisplay} : {field: selected};
    for (const [key, id] of Object.entries(controls)) {
      const input = document.getElementById(id);
      if (!input) continue;
      delete data[key];
      if (key === 'warningColors') data[key] = input.checked;
      else if (['unit', 'numberFormat', 'direction'].includes(key)) {
        if (input.value.trim()) data[key] = input.value.trim();
      } else if (input.value.trim() && Number.isFinite(Number(input.value))) data[key] = Number(input.value);
    }
    fieldDisplaySetting.save(data);
  }
  function renderPages() {
    renderSummary();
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
  function renderSummary() {
    const summary = document.getElementById('summaryTelemetry');
    if (summary) {
      const dialMode = telemetryDialEnabled;
      const enabled = document.getElementById('telemetryDisplayEnabled')?.checked;
      const off = SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.Off', 'Off') || 'Off';
      const none = SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.NotSelected', 'Not selected') || 'Not selected';
      const override = SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.DialOverride',
        'Telemetry dial mode (bindings inactive)') || 'Telemetry dial mode (bindings inactive)';
      summary.textContent = dialMode ? override :
        enabled ? (items.find(item => item.value === selected)?.text || selected || none) : off;
    }
    const ruleSummary = document.getElementById('summaryRules');
    if (ruleSummary) {
      const enabled = document.getElementById('telemetryRulesEnabled')?.checked;
      const on = SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.On', 'On') || 'On';
      const off = SCPI?.i18n?.t?.('PropertyInspector.Common.Overview.Off', 'Off') || 'Off';
      ruleSummary.textContent = enabled ? `${on}: ${rules.length}` : off;
    }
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
    onClear: () => selectionSetting.save(''),
    onSelect: item => {
      selectionSetting.save(item.value);
    }
  });
  dropdown?.setLoading?.(true);
  SCPI?.bus?.on?.(payload => {
    let ruleActionsChanged = false;
    if (Array.isArray(payload?.ruleFunctions)) {
      ruleFunctions = payload.ruleFunctions;
      ruleActionsChanged = true;
    }
    if (Array.isArray(payload?.directTelemetryActions)) {
      ruleTelemetryActions = payload.directTelemetryActions;
      ruleActionsChanged = true;
    }
    if (ruleActionsChanged) renderRules();
    if (!Array.isArray(payload?.options)) return;
    dropdown?.setItems?.(payload.options);
    dropdown?.setLoading?.(false);
    dropdown?.setSelectedValue?.(selected, {rerender: true});
    items = payload.options;
    renderField({updateInputs: false});
    renderPages();
    refreshRuleFields();
  });
  SCPI?.i18n?.onChange?.(() => {
    renderRules();
    refreshRuleFields();
    renderSummary();
  });
  SCPI?.util?.onDocumentReady?.(async () => {
    for (const id of Object.values(controls)) document.getElementById(id)?.addEventListener('change', saveField);
    document.getElementById('addTelemetryPage')?.addEventListener('click', () => {
      if (!selected || pages.includes(selected) || pages.length >= 16) return;
      pages.push(selected);
      pagesSetting.save([...pages]);
    });
    document.getElementById('addTelemetryRule')?.addEventListener('click', () => {
      if (rules.length >= 32) return;
      rules.push({match: 'all', text: '', conditions: [{field: '', operator: 'eq', value: ''}]});
      rulesSetting?.save(rules);
    });
    await Promise.all([
      initLabel(), initValue(), initInstrumentStyle(), initCompact(), initActions(), initDisplayEnabled(), initDialMode(), initRulesEnabled(),
      rulesSetting?.load(),
      dialInstrumentSetting?.load(),
      fieldDisplaySetting.load(), pagesSetting.load(), selectionSetting.load()
    ]);
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
  });
})();
