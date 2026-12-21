//// ****************************************************************
// * Control Panel PI Entrypoint
//// ****************************************************************

(function () {
  const SCPI = globalThis.SCPI;
  const CHANNELS = ['Live', 'Hotfix', 'Ptu', 'Eptu', 'TechPreview'];
  const CHANNEL_LABELS = {
    Live: 'LIVE',
    Hotfix: 'HOTFIX',
    Ptu: 'PTU',
    Eptu: 'EPTU',
    TechPreview: 'TECH-PREVIEW'
  };
  SCPI?.i18n?.init?.();
  SCPI?.i18n?.apply?.();
  const AUTO_PLUGIN_LOCALE = 'auto';
  const OVERRIDE_PLUGIN_LOCALE = 'override';
  const SUPPORTED_PLUGIN_LOCALES = ['en', 'de', 'fr', 'es'];
  const PLUGIN_LOCALE_LABELS = {
    en: 'English',
    de: 'German',
    fr: 'French',
    es: 'Spanish'
  };

  function t(key, fallback, replacements) {
    return SCPI?.i18n?.t?.(key, fallback, replacements) || fallback;
  }

  const getChannelLabel = (channel) => CHANNEL_LABELS[channel] || String(channel || '').toUpperCase();

  function normalizePluginLocaleMode(mode) {
    return String(mode || '').toLowerCase() === OVERRIDE_PLUGIN_LOCALE
      ? OVERRIDE_PLUGIN_LOCALE
      : AUTO_PLUGIN_LOCALE;
  }

  function normalizePluginLocaleValue(locale) {
    const text = String(locale || '').trim().toLowerCase();
    if (!text) {
      return null;
    }

    if (SUPPORTED_PLUGIN_LOCALES.includes(text)) {
      return text;
    }

    const [head] = text.split('-');
    return SUPPORTED_PLUGIN_LOCALES.includes(head) ? head : null;
  }

  function createDefaultPluginLocaleState() {
    return {
      mode: AUTO_PLUGIN_LOCALE,
      override: null,
      detected: null,
      effective: SUPPORTED_PLUGIN_LOCALES[0],
      supported: [...SUPPORTED_PLUGIN_LOCALES]
    };
  }

  function resolvePluginLocaleEffective(state) {
    if (state.mode === OVERRIDE_PLUGIN_LOCALE && state.override) {
      return state.override;
    }

    return state.detected || SUPPORTED_PLUGIN_LOCALES[0];
  }

  function normalizePluginLocaleState(data) {
    const base = createDefaultPluginLocaleState();
    const mode = normalizePluginLocaleMode(data?.mode);
    const overrideLocale = normalizePluginLocaleValue(data?.override);
    const detectedLocale = normalizePluginLocaleValue(data?.detected);
    const supportedValues = Array.isArray(data?.supported)
      ? data.supported.map((locale) => normalizePluginLocaleValue(locale)).filter(Boolean)
      : [];
    const effectiveLocale = normalizePluginLocaleValue(data?.effective);

    return {
      mode,
      override: overrideLocale,
      detected: detectedLocale,
      effective: effectiveLocale || resolvePluginLocaleEffective({
        mode,
        override: overrideLocale,
        detected: detectedLocale
      }),
      supported: supportedValues.length > 0 ? [...new Set(supportedValues)] : base.supported
    };
  }

  function formatPluginLocale(locale) {
    const normalized = normalizePluginLocaleValue(locale);
    if (!normalized) {
      return t('PropertyInspector.ControlPanel.PluginLocale.Unavailable', 'Unavailable');
    }

    const label = t(
      `PropertyInspector.ControlPanel.PluginLocale.Language.${normalized}`,
      PLUGIN_LOCALE_LABELS[normalized] || normalized.toUpperCase()
    );
    return `${label} (${normalized})`;
  }

  function buildPluginLocaleItems(state) {
    const autoTarget = state.detected
      ? t('PropertyInspector.ControlPanel.PluginLocale.AutoDetectedTarget', 'Detected: {locale}', {
        locale: formatPluginLocale(state.detected)
      })
      : t('PropertyInspector.ControlPanel.PluginLocale.AutoDefaultTarget', 'Default: {locale}', {
        locale: formatPluginLocale(state.effective)
      });
    const items = [{
      value: AUTO_PLUGIN_LOCALE,
      text: t('PropertyInspector.ControlPanel.PluginLocale.AutoOption', 'Auto ({target})', {target: autoTarget})
    }];

    for (const locale of SUPPORTED_PLUGIN_LOCALES) {
      items.push({
        value: locale,
        text: t(
          `PropertyInspector.ControlPanel.PluginLocale.Language.${locale}`,
          PLUGIN_LOCALE_LABELS[locale] || locale.toUpperCase()
        )
      });
    }

    return items;
  }

  function getPluginLocaleSelectionValue(state) {
    return state.mode === OVERRIDE_PLUGIN_LOCALE && state.override
      ? state.override
      : AUTO_PLUGIN_LOCALE;
  }

  function setText(id, value) {
    const element = document.getElementById(id);
    if (!element) {
      return;
    }

    element.textContent = String(value || '');
  }

  function updateBindingStatus(cp) {
    const status = cp?.bindingStatus;
    const date = status?.refreshedAt ? new Date(status.refreshedAt) : null;
    setText('bindingStatusChannel', status ? getChannelLabel(cp?.currentChannel) : '--');
    setText('bindingStatusFile', !status ? '--' : status.actionMapsFound
      ? t('PropertyInspector.BindingHealth.FileFound', 'Found at extraction')
      : t('PropertyInspector.BindingHealth.FileNotFound', 'Not found at extraction'));
    setText('bindingStatusRefreshed', date && !Number.isNaN(date.getTime()) ? date.toLocaleString() : '--');
  }

  function updatePluginLocaleStatus(state) {
    setText(
      'pluginLocaleMode',
      state.mode === OVERRIDE_PLUGIN_LOCALE
        ? t('PropertyInspector.ControlPanel.PluginLocale.ModeOverride', 'Manual override')
        : t('PropertyInspector.ControlPanel.PluginLocale.ModeAuto', 'Auto-detected')
    );
    setText(
      'pluginLocaleOverride',
      state.override
        ? formatPluginLocale(state.override)
        : t('PropertyInspector.ControlPanel.PluginLocale.None', 'None')
    );
    setText(
      'pluginLocaleDetected',
      state.detected
        ? formatPluginLocale(state.detected)
        : t('PropertyInspector.ControlPanel.PluginLocale.Unavailable', 'Unavailable')
    );
    setText('pluginLocaleEffective', formatPluginLocale(state.effective));
  }

  function buildChannelItems(cp) {
    const channelMap = new Map();
    const arr = Array.isArray(cp?.channels) ? cp.channels : [];
    for (const c of arr) {
      if (c && typeof c.channel === 'string') {
        channelMap.set(c.channel, c);
      }
    }

    const items = [];
    for (const ch of CHANNELS) {
      const info = channelMap.get(ch);
      const valid = !!info?.valid;
      if (!valid) {
        continue;
      }

      const custom = !!info?.isCustomPath;
        items.push({
          value: ch,
          text: `${getChannelLabel(ch)} - ${custom
            ? t('PropertyInspector.ControlPanel.ChannelSuffixCustom', 'Custom')
            : t('PropertyInspector.ControlPanel.ChannelSuffixAuto', 'Auto')}`
        });
    }

    return items;
  }

  function setInlineError(elementId, text) {
    const el = document.getElementById(elementId);
    if (!el) {
      return;
    }

    const frame = el.parentElement && el.parentElement.classList.contains('pi-inline-banner')
      ? el.parentElement
      : null;

    const msg = String(text || '').trim();
    if (msg.length === 0) {
      el.textContent = '';
      el.style.display = 'none';
      if (frame) {
        frame.style.display = 'none';
      }
      return;
    }

    el.textContent = msg;
    el.style.display = 'block';
    if (frame) {
      frame.style.display = 'flex';
    }
  }

  function updateInstallWarning(cp) {
    const list = Array.isArray(cp?.channels) ? cp.channels : [];
    const anyConfigured = list.some((r) => !!r?.configured);
    const anyValid = list.some((r) => !!r?.valid);

    if (anyValid) {
      setInlineError('pi-install-warning', '');
      return;
    }

    if (!anyConfigured) {
      setInlineError(
        'pi-install-warning',
        t('PropertyInspector.Common.Status.NoInstallationDetected', 'No installation detected. Set custom path.')
      );
      return;
    }

    setInlineError(
      'pi-install-warning',
      t('PropertyInspector.Common.Status.NoInstallationDetected', 'No installation detected. Set custom path.')
    );
  }

  function initPickers() {
    const pickers = new Map();

    const send = SCPI?.bus?.send || SCPI?.util?.sendToPlugin || globalThis.sendToPlugin;

    function wire(channel, rootId) {
      const picker = SCPI?.ui?.filePicker?.createFilePicker?.({
        rootId,
        displayMode: 'full',
        placeholderText: {key: 'PropertyInspector.ControlPanel.OverridePlaceholder', fallback: 'No override'},
        buttonText: {key: 'PropertyInspector.Common.FilePicker.Button', fallback: 'FILE'},
        selectTitle: {
          key: 'PropertyInspector.ControlPanel.OverrideSelectTitle',
          fallback: 'Select {channel} Data.p4k',
          replacements: {channel: getChannelLabel(channel)}
        },
        clearTitle: {
          key: 'PropertyInspector.ControlPanel.OverrideClearTitle',
          fallback: 'Clear {channel} override',
          replacements: {channel: getChannelLabel(channel)}
        },
        onValueChanged: (value) => {
          send?.('setDataP4KOverride', {
            channel,
            dataP4KPath: value || ''
          });
        }
      });

      pickers.set(channel, picker);
    }

    wire('Live', 'liveP4KPicker');
    wire('Hotfix', 'hotfixP4KPicker');
    wire('Ptu', 'ptuP4KPicker');
    wire('Eptu', 'eptuP4KPicker');
    wire('TechPreview', 'techPreviewP4KPicker');

    return pickers;
  }

  function applyOverridePickerValues(cp, pickers) {
    const list = Array.isArray(cp?.channels) ? cp.channels : [];
    const byChannel = new Map();
    for (const row of list) {
      if (row && typeof row.channel === 'string') {
        byChannel.set(row.channel, row);
      }
    }

    for (const ch of CHANNELS) {
      const picker = pickers.get(ch);
      if (!picker) {
        continue;
      }
      const row = byChannel.get(ch);
      const value = row?.isCustomPath ? String(row?.dataP4KPath || '') : '';
      picker.setValue(value, {persist: false, silent: true});
    }
  }

  SCPI?.util?.onDocumentReady?.(() => {
    SCPI?.bus?.start?.();

    SCPI?.theme?.initThemeDropdown?.({
      rootId: 'themeDropdown',
      linkId: 'pi-theme-styles'
    });

    const pickers = initPickers();
    let pluginLocaleState = createDefaultPluginLocaleState();
    let latestControlPanel = null;
    let latestTelemetry = null;
    let telemetryOperation = null;
    let pendingChannel = null;

    const send = SCPI?.bus?.send || SCPI?.util?.sendToPlugin || globalThis.sendToPlugin;

    const channelDropdown = SCPI?.ui?.dropdown?.initDropdown?.({
      rootId: 'channelDropdown',
      placeholder: {key: 'PropertyInspector.ControlPanel.ChannelPlaceholder', fallback: 'Preferred channel'},
      searchEnabled: false,
      displaySelectedInInput: true,
      minLoadingMs: 500,
      successFlashMs: 220,
      emptyText: {key: 'PropertyInspector.Common.Dropdown.NoValidChannels', fallback: 'No valid channels'},
      getText: (t) => String(t?.text ?? ''),
      getValue: (t) => String(t?.value ?? ''),
      onSelect: (t) => {
        const value = String(t?.value || '');
        if (!value) {
          return;
        }
        pendingChannel = value;
        latestTelemetry = null;
        telemetryOperation = null;
        const input = document.getElementById('telemetryPassphraseInput');
        if (input) input.value = '';
        renderTelemetry();
        send?.('setChannel', {channel: value});
      }
    });

    const pluginLocaleDropdown = SCPI?.ui?.dropdown?.initDropdown?.({
      rootId: 'pluginLocaleDropdown',
      placeholder: {
        key: 'PropertyInspector.ControlPanel.PluginLocale.Placeholder',
        fallback: 'Plugin language'
      },
      searchEnabled: false,
      displaySelectedInInput: true,
      minLoadingMs: 500,
      successFlashMs: 220,
      emptyText: {
        key: 'PropertyInspector.ControlPanel.PluginLocale.NoLanguagesFound',
        fallback: 'No languages found'
      },
      getText: (t) => String(t?.text ?? ''),
      getValue: (t) => String(t?.value ?? ''),
      onSelect: (t) => {
        const value = normalizePluginLocaleValue(t?.value);
        const isAuto = String(t?.value || '') === AUTO_PLUGIN_LOCALE;
        const nextState = normalizePluginLocaleState({
          mode: isAuto ? AUTO_PLUGIN_LOCALE : OVERRIDE_PLUGIN_LOCALE,
          override: isAuto ? null : value,
          detected: pluginLocaleState.detected,
          effective: isAuto ? pluginLocaleState.detected || pluginLocaleState.effective : value,
          supported: pluginLocaleState.supported
        });

        pluginLocaleState = nextState;
        pluginLocaleDropdown?.setItems?.(buildPluginLocaleItems(pluginLocaleState));
        pluginLocaleDropdown?.setSelectedValue?.(getPluginLocaleSelectionValue(pluginLocaleState), {rerender: true});
        updatePluginLocaleStatus(pluginLocaleState);

        send?.('setPluginLocale', {
          mode: nextState.mode,
          override: nextState.override
        });
      }
    });

    channelDropdown?.setLoading?.(true, {
      key: 'PropertyInspector.Common.Status.LoadingStatus',
      fallback: 'Loading status'
    });
    pluginLocaleDropdown?.setItems?.(buildPluginLocaleItems(pluginLocaleState));
    pluginLocaleDropdown?.setSelectedValue?.(getPluginLocaleSelectionValue(pluginLocaleState), {rerender: true});
    pluginLocaleDropdown?.setLoading?.(true, {
      key: 'PropertyInspector.ControlPanel.PluginLocale.Loading',
      fallback: 'Loading language'
    });
    updatePluginLocaleStatus(pluginLocaleState);

    const factoryResetBtn = document.getElementById('factoryResetBtn');
    const redetectBtn = document.getElementById('forceRedetectBtn');
    const telemetryPassphraseInput = document.getElementById('telemetryPassphraseInput');
    const telemetrySavePassphraseBtn = document.getElementById('telemetrySavePassphraseBtn');
    const telemetryClearPassphraseBtn = document.getElementById('telemetryClearPassphraseBtn');
    const telemetryRetryBtn = document.getElementById('telemetryRetryBtn');
    const preferTelemetry = document.getElementById('preferTelemetry');
    preferTelemetry?.addEventListener('change', () => {
      if (!preferTelemetry.disabled)
        send?.('setPreferTelemetry', {enabled: preferTelemetry.checked});
    });

    function renderTelemetry() {
      const state = latestTelemetry;
      if (preferTelemetry) {
        preferTelemetry.disabled = typeof state?.preferTelemetry !== 'boolean';
        preferTelemetry.checked = state?.preferTelemetry !== false;
      }
      const expectedChannel = latestControlPanel?.currentChannel;
      const canEdit = !pendingChannel && CHANNELS.includes(state?.channel)
        && (!expectedChannel || expectedChannel === state.channel);
      if (telemetryPassphraseInput) telemetryPassphraseInput.disabled = !canEdit;
      if (telemetrySavePassphraseBtn) telemetrySavePassphraseBtn.disabled = !canEdit;
      if (telemetryClearPassphraseBtn) telemetryClearPassphraseBtn.disabled = !canEdit;
      const connection = String(state?.connection || 'Unknown');
      if (telemetryRetryBtn) telemetryRetryBtn.disabled = !canEdit
        || !['Connecting', 'Disconnected', 'Error', 'AuthenticationFailed'].includes(connection);
      setText('telemetryChannel', state?.channel ? getChannelLabel(state.channel) : '--');
      const connectionLabels = {
        Connecting: 'Connecting',
        Connected: 'Connected',
        Disconnected: 'Disconnected',
        Error: 'Connection error',
        AuthenticationFailed: 'Authentication failed - check the passphrase',
        Stale: 'Telemetry frozen'
      };
      const connectionKey = Object.prototype.hasOwnProperty.call(connectionLabels, connection)
        ? `PropertyInspector.ControlPanel.Telemetry.Connection${connection}`
        : 'PropertyInspector.ControlPanel.Telemetry.Unknown';
      setText('telemetryConnection', t(connectionKey, connectionLabels[connection] || 'Unknown'));
      setText('telemetryActions', state?.actionsAvailable === true
        ? t('PropertyInspector.ControlPanel.Telemetry.ActionsAvailable', 'Available')
        : state?.actionsAvailable === false
          ? t('PropertyInspector.ControlPanel.Telemetry.ActionsUnavailable', 'Unavailable')
          : t('PropertyInspector.ControlPanel.Telemetry.Unknown', 'Unknown'));
      setText('telemetryPassphrase', state?.passphraseConfigured === true
        ? state.passphraseSource === 'GameProfile'
          ? t('PropertyInspector.ControlPanel.Telemetry.PassphraseGameProfile', 'Game profile')
          : state.passphraseSource === 'Manual'
            ? t('PropertyInspector.ControlPanel.Telemetry.PassphraseManual', 'Manual override')
            : t('PropertyInspector.ControlPanel.Telemetry.PassphraseConfigured', 'Configured')
        : state?.passphraseConfigured === false
          ? t('PropertyInspector.ControlPanel.Telemetry.PassphraseNotConfigured', 'Not configured')
          : t('PropertyInspector.ControlPanel.Telemetry.Unknown', 'Unknown'));
      const actionStatus = String(state?.lastActionStatus || '');
      const actionFallback = {
        Ok: 'Accepted',
        Unknown: 'Unavailable or outcome unknown',
        UnknownAction: 'Not supported by the connected game',
        MapInactive: 'Unavailable in the current game context',
        RateLimited: 'Rate limited - wait before pressing again',
        Failed: 'The game could not perform the action',
        HoldNotAllowed: 'This action cannot be held',
        Filtered: 'Blocked by the game'
      };
      setText('telemetryLastAction', actionStatus
        ? t(`PropertyInspector.ControlPanel.Telemetry.ActionStatus${actionStatus}`, actionFallback[actionStatus] || actionStatus)
        : '--');
      let message = '';
      if (telemetryOperation?.success === false) {
        message = telemetryOperation.error === 'InvalidPassphrase'
          ? t('PropertyInspector.ControlPanel.Telemetry.InvalidPassphrase', 'Use at most 128 printable ASCII characters. Surrounding whitespace is removed.')
          : t('PropertyInspector.ControlPanel.Telemetry.PassphraseFailed', 'The passphrase could not be applied.');
      } else if (telemetryOperation?.success) {
        message = telemetryOperation.passphraseConfigured
          ? t('PropertyInspector.ControlPanel.Telemetry.PassphraseApplied', 'Passphrase saved securely. Reconnecting to telemetry.')
          : t('PropertyInspector.ControlPanel.Telemetry.PassphraseCleared', 'Manual override cleared; the game profile will be used if available.');
      }
      if (state?.connection === 'AuthenticationFailed' && telemetryOperation?.success !== false) {
        message = t('PropertyInspector.ControlPanel.Telemetry.AuthenticationHelp', 'Check the game passphrase and retry. A saved manual override takes precedence over the game profile.');
      }
      setText('telemetryMessage', message);
      const messageSection = document.getElementById('telemetryMessageSection');
      if (messageSection) messageSection.style.display = message ? '' : 'none';
    }

    renderTelemetry();
    telemetryRetryBtn?.addEventListener('click', () => {
      if (!telemetryRetryBtn.disabled) send?.('retryTelemetry', {channel: latestTelemetry.channel});
    });

    telemetrySavePassphraseBtn?.addEventListener('click', () => {
      if (telemetrySavePassphraseBtn.disabled) return;
      const passphrase = String(telemetryPassphraseInput?.value || '');
      send?.('setTelemetryPassphrase', {channel: latestTelemetry.channel, passphrase});
    });
    telemetryClearPassphraseBtn?.addEventListener('click', () => {
      if (telemetryClearPassphraseBtn.disabled) return;
      if (telemetryPassphraseInput) telemetryPassphraseInput.value = '';
      send?.('setTelemetryPassphrase', {channel: latestTelemetry.channel, passphrase: ''});
    });

    factoryResetBtn?.addEventListener('click', () => {
      const ok = globalThis.confirm?.(
        t(
          'PropertyInspector.ControlPanel.FactoryResetConfirm',
          'Factory Reset will remove cached installations, clear all custom Data.p4k overrides, reset theme selection, and rebuild keybindings from scratch.\n\nContinue?'
        )
      );
      if (!ok) {
        return;
      }
      send?.('factoryReset');
    });

    redetectBtn?.addEventListener('click', () => {
      send?.('forceRedetection');
    });

    const migrateProfilesBtn = document.getElementById('migrateProfilesBtn');
    const updateProfileActionsBtn = document.getElementById('updateProfileActionsBtn');
    function setMigrationBusy(busy) {
      if (migrateProfilesBtn) migrateProfilesBtn.disabled = busy;
      if (updateProfileActionsBtn) updateProfileActionsBtn.disabled = busy;
    }
    migrateProfilesBtn?.addEventListener('click', () => {
      setMigrationBusy(true);
      setText('migrationMessage', t('PropertyInspector.ControlPanel.Migration.Scanning', 'Scanning profiles...'));
      send?.('scanLegacyProfiles');
    });
    updateProfileActionsBtn?.addEventListener('click', () => {
      setMigrationBusy(true);
      setText('profileActionsMessage', t('PropertyInspector.ControlPanel.Migration.Scanning', 'Scanning profiles...'));
      send?.('scanProfileActions');
    });
    document.getElementById('openPluginFolderBtn')?.addEventListener('click', () => send?.('openPluginFolder'));
    const exportButton = document.getElementById('exportAgentReferenceBtn');
    exportButton?.addEventListener('click', () => {
      exportButton.disabled = true;
      setText('agentReferenceMessage', t('PropertyInspector.ControlPanel.AgentExport.Working', 'Creating reference...'));
      send?.('exportAgentReference');
    });

    SCPI?.bus?.on?.((payload) => {
      if (payload?.agentReferenceExport) {
        if (exportButton) exportButton.disabled = false;
        const status = payload.agentReferenceExport;
        setText('agentReferenceMessage', status.cancelled ? '' : status.success
          ? t('PropertyInspector.ControlPanel.AgentExport.Success', 'Saved: {path}', {path: status.path || ''})
          : t('PropertyInspector.ControlPanel.AgentExport.Failed', 'Export failed. Check the destination and the plugin log.'));
      }
      if (payload?.migrationStatus) {
        const status = payload.migrationStatus;
        const updateProfileActions = status.kind === 'profileActions' || status.kind === 'telemetryStats';
        const messageId = updateProfileActions ? 'profileActionsMessage' : 'migrationMessage';
        if (status.phase !== 'folderFailed') setMigrationBusy(false);
        if (status.phase === 'scanned' && status.count > 0) {
          setText(messageId, '');
          let message = t(
            `PropertyInspector.ControlPanel.Migration.${updateProfileActions ? 'ProfileActions.Confirm' : 'Confirm'}`,
            updateProfileActions
              ? 'Update {converted} supported profile actions in {count} profiles? Other or unsupported actions are left unchanged; existing images are retained. Quit Stream Deck before continuing; an automatic backup is created before changes.'
              : 'Found {count} profiles. If you want an export backup, first use Stream Deck Settings > Profiles > select the device > right-click each profile > Export. Double-click an exported file to import it later.\n\nConverted mhwlng dials send one press per rotation tick instead of holding the key, use the game\'s activation mode on push, and use Adaptive Dial touch duration. Long touches also trigger the short-touch assignment. Dials with long-touch assignments, custom delays or no touch assignment remain unchanged.\n\nAn automatic backup is also created. Continue?',
            {count: status.count, converted: status.converted}
          );
          if (status.skipped > 0) message += '\n\n' + t(
            'PropertyInspector.ControlPanel.Migration.Skipped',
            '{count} unsupported, unconfigured or unavailable actions were left unchanged.',
            {count: status.skipped}
          );
          const ok = globalThis.confirm?.(message);
          if (ok) {
            setMigrationBusy(true);
            send?.(updateProfileActions ? 'updateProfileActions' : 'migrateLegacyProfiles', {locale: pluginLocaleState.effective});
          }
        } else {
          const messages = {
            scanned: updateProfileActions ? ['ProfileActions.NothingFound', 'No supported profile actions to update were found.'] : ['NothingFound', 'No legacy profiles were found.'],
            started: ['Started', 'Follow the conversion window to finish.'],
            scanFailed: ['ScanFailed', 'Could not scan profiles. Check the plugin log.'],
            startFailed: ['StartFailed', 'Could not start conversion. Check the plugin log.'],
            folderFailed: ['FolderFailed', 'Could not open the plugin folder. Check the plugin log.']
          };
          const message = messages[status.phase];
          if (message) setText(messageId, t(`PropertyInspector.ControlPanel.Migration.${message[0]}`, message[1]));
          if (status.phase === 'scanned' && status.skipped > 0) {
            setText(messageId, t(
              'PropertyInspector.ControlPanel.Migration.Skipped',
              '{count} unsupported, unconfigured or unavailable actions were left unchanged.',
              {count: status.skipped}
            ));
          }
        }
      }
      if (payload?.telemetryStatus) {
        if (latestTelemetry?.channel !== payload.telemetryStatus.channel) {
          if (telemetryPassphraseInput) telemetryPassphraseInput.value = '';
          telemetryOperation = null;
        }
        latestTelemetry = payload.telemetryStatus;
        if (payload.telemetryOperation && (!payload.telemetryOperation.channel
          || payload.telemetryOperation.channel === latestTelemetry.channel)) {
          telemetryOperation = payload.telemetryOperation;
        }
        renderTelemetry();
      }
      if (!payload?.controlPanelLoaded) {
        return;
      }

      const cp = payload.controlPanel || {};
      latestControlPanel = cp;
      pendingChannel = null;
      renderTelemetry();
      send?.('getTelemetryStatus');
      pluginLocaleState = normalizePluginLocaleState(cp?.pluginLocale);
      pluginLocaleDropdown?.setItems?.(buildPluginLocaleItems(pluginLocaleState));
      pluginLocaleDropdown?.setSelectedValue?.(getPluginLocaleSelectionValue(pluginLocaleState), {rerender: true});
      pluginLocaleDropdown?.setLoading?.(false);
      updatePluginLocaleStatus(pluginLocaleState);

      const items = buildChannelItems(cp);
      channelDropdown?.setItems?.(items);
      channelDropdown?.setLoading?.(false);

      const preferred = String(cp?.preferredChannel || '');
      const current = String(cp?.currentChannel || '');
      const desired = current || preferred;

      const hasDesired = desired && items.some((it) => String(it?.value || '') === desired);
      if (hasDesired) {
        channelDropdown?.setSelectedValue?.(desired, {rerender: true});
      } else if (items.length > 0) {
        channelDropdown?.setSelectedValue?.(String(items[0].value || ''), {rerender: true});
      } else {
        // Clear any stale selection text when no valid channels exist.
        channelDropdown?.setSelectedValue?.('', {rerender: true});
      }

      updateInstallWarning(cp);
      updateBindingStatus(cp);
      applyOverridePickerValues(cp, pickers);
    });

    SCPI?.i18n?.onChange?.(() => {
      renderTelemetry();
      pluginLocaleDropdown?.setItems?.(buildPluginLocaleItems(pluginLocaleState));
      pluginLocaleDropdown?.setSelectedValue?.(getPluginLocaleSelectionValue(pluginLocaleState), {rerender: true});
      updatePluginLocaleStatus(pluginLocaleState);

      if (!latestControlPanel) {
        return;
      }

      const items = buildChannelItems(latestControlPanel);
      channelDropdown?.setItems?.(items);

      const preferred = String(latestControlPanel?.preferredChannel || '');
      const current = String(latestControlPanel?.currentChannel || '');
      const desired = current || preferred;
      const hasDesired = desired && items.some((it) => String(it?.value || '') === desired);

      if (hasDesired) {
        channelDropdown?.setSelectedValue?.(desired, {rerender: true});
      } else if (items.length > 0) {
        channelDropdown?.setSelectedValue?.(String(items[0].value || ''), {rerender: true});
      } else {
        channelDropdown?.setSelectedValue?.('', {rerender: true});
      }

      updateInstallWarning(latestControlPanel);
      updateBindingStatus(latestControlPanel);
    });

    // Ask plugin for Control Panel status (themes + channel state).
    SCPI?.bus?.sendOnce?.('pi.connected', 'propertyInspectorConnected');
    send?.('getTelemetryStatus');
    setInterval(() => send?.('getTelemetryStatus'), 4000);
  });
})();
