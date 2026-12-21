//// ****************************************************************
// * SC Dropdown
// * Shared dropdown logic for Property Inspector pages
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

  function createSvgArrow() {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('class', 'pi-dropdown__arrow');
    svg.setAttribute('fill', 'none');
    svg.setAttribute('height', '20');
    svg.setAttribute('width', '20');
    svg.setAttribute('xmlns', 'http://www.w3.org/2000/svg');

    const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    path.setAttribute('d', 'm5 7.5 5 5 5-5');
    path.setAttribute('stroke', 'var(--color-primary)');
    path.setAttribute('stroke-linecap', 'round');
    path.setAttribute('stroke-linejoin', 'round');
    path.setAttribute('stroke-width', '2');
    svg.appendChild(path);

    return svg;
  }

  function ensureDropdownMarkup(rootEl, opts = {}) {
    const hasInput = !!rootEl.querySelector('.pi-dropdown__search');
    const hasToggle = !!rootEl.querySelector('.pi-dropdown__toggle');
    const hasMenu = !!rootEl.querySelector('.pi-dropdown__menu');
    if (hasInput && hasToggle && hasMenu) {
      return;
    }

    const placeholderSource = opts.placeholder !== undefined
      ? opts.placeholder
      : (rootEl.getAttribute('data-placeholder') || '');
    const placeholder = resolveText(placeholderSource, rootEl.getAttribute('data-placeholder') || '');

    const inputRow = document.createElement('div');
    inputRow.className = 'pi-dropdown__input-row';

    const inputWrapper = document.createElement('div');
    inputWrapper.className = 'pi-dropdown__input-wrapper';

    const input = document.createElement('input');
    input.className = 'pi-dropdown__search';
    input.type = 'text';
    input.placeholder = placeholder;
    inputWrapper.appendChild(input);

    const toggle = document.createElement('div');
    toggle.className = 'pi-dropdown__toggle';
    toggle.appendChild(createSvgArrow());

    inputRow.appendChild(inputWrapper);
    inputRow.appendChild(toggle);

    const menu = document.createElement('div');
    menu.className = 'pi-dropdown__menu';

    rootEl.replaceChildren(inputRow, menu);
  }

  function initDropdown(options = {}) {
    const rootEl = options.rootElement || (options.rootId && document.getElementById(options.rootId));
    if (!rootEl) {
      return null;
    }

    ensureDropdownMarkup(rootEl, {placeholder: options.placeholder});

    const inputEl = rootEl.querySelector('.pi-dropdown__search');
    const toggleEl = rootEl.querySelector('.pi-dropdown__toggle');
    const arrowEl = rootEl.querySelector('.pi-dropdown__arrow');
    const menuEl = rootEl.querySelector('.pi-dropdown__menu');
    const inputWrapperEl = rootEl.querySelector('.pi-dropdown__input-wrapper');
    if (!inputEl || !toggleEl || !menuEl) {
      return null;
    }
    if (options.ariaLabel) inputEl.setAttribute('aria-label', options.ariaLabel);
    inputEl.setAttribute('role', 'combobox');
    inputEl.setAttribute('aria-expanded', 'false');
    inputEl.setAttribute('aria-autocomplete', options.searchEnabled === false ? 'none' : 'list');
    menuEl.setAttribute('role', 'listbox');

    const searchEnabled = options.searchEnabled !== false;
    const maxResults = typeof options.maxResults === 'number' ? options.maxResults : 50;
    const getText = typeof options.getText === 'function' ? options.getText : (item) => String(item?.text ?? '');
    const getValue = typeof options.getValue === 'function' ? options.getValue : (item) => String(item?.value ?? '');
    const getGroup = typeof options.getGroup === 'function' ? options.getGroup : null;
    const searchGroups = options.searchGroups === true;
    const isDisabled = typeof options.isDisabled === 'function' ? options.isDisabled : (item) => !!item?.disabled;
    const onSelect = typeof options.onSelect === 'function' ? options.onSelect : null;
    const onClear = typeof options.onClear === 'function' ? options.onClear : null;
    const clearButton = onClear ? document.createElement('button') : null;
    if (clearButton) {
      clearButton.type = 'button';
      clearButton.className = 'file-picker-clear pi-dropdown__clear';
      clearButton.textContent = '×';
      clearButton.disabled = true;
      rootEl.querySelector('.pi-dropdown__input-row')?.appendChild(clearButton);
    }
    const placeholderSpec = options.placeholder !== undefined
      ? options.placeholder
      : (rootEl.getAttribute('data-placeholder') || '');
    const emptyTextSpec = options.emptyText !== undefined
      ? options.emptyText
      : {key: 'PropertyInspector.Common.Dropdown.NoItemsFound', fallback: 'No items found'};
    const successTextSpec = options.successText !== undefined ? options.successText : '';
    const unboundTitleSpec = options.unboundTitle !== undefined
      ? options.unboundTitle
      : {key: 'PropertyInspector.Common.State.Unbound', fallback: 'Unbound'};
    const displaySelectedInInput = options.displaySelectedInInput !== undefined
      ? !!options.displaySelectedInInput
      : !searchEnabled;
    const selectionPreview = searchEnabled && displaySelectedInInput ? document.createElement('div') : null;
    if (selectionPreview) {
      selectionPreview.className = 'pi-dropdown__selection-preview';
      selectionPreview.setAttribute('aria-hidden', 'true');
      selectionPreview.hidden = true;
      rootEl.appendChild(selectionPreview);
    }

    const minLoadingMs = typeof options.minLoadingMs === 'number' ? options.minLoadingMs : 500;
    const successFlashMs = typeof options.successFlashMs === 'number' ? options.successFlashMs : 220;

    let items = [];
    let selectedValue = '';
    let optionElements = [];
    let activeIndex = -1;
    let isSelecting = false;
    let isBusy = false;
    let loadingStartedAt = 0;
    let loadingToken = 0;
    let pendingTimer = null;
    let searchRevision = 0;
    let currentLoadingSpec = {key: 'PropertyInspector.Common.Status.Loading', fallback: 'Loading'};

    // Inline loading overlay (spinner + "Loading" text + animated dots)
    let loadingEl = null;
    let loadingLabelEl = null;
    let loadingDotsEl = null;

    if (inputWrapperEl) {
      loadingEl = document.createElement('div');
      loadingEl.className = 'pi-dropdown__loading';
      loadingEl.setAttribute('aria-hidden', 'true');

      const spinner = document.createElement('span');
      spinner.className = 'pi-spinner';
      spinner.setAttribute('aria-hidden', 'true');

      loadingLabelEl = document.createElement('span');
      loadingLabelEl.className = 'pi-dropdown__loading-label';

      loadingDotsEl = document.createElement('span');
      loadingDotsEl.className = 'pi-dropdown__loading-dots';

      for (let i = 0; i < 3; i += 1) {
        const dot = document.createElement('span');
        dot.className = 'pi-dropdown__loading-dot';
        dot.textContent = '.';
        loadingDotsEl.appendChild(dot);
      }

      // Keep label aligned with the input text (spinner on the right avoids a left "snap" when loading ends).
      loadingEl.appendChild(loadingLabelEl);
      loadingEl.appendChild(loadingDotsEl);
      loadingEl.appendChild(spinner);
      inputWrapperEl.appendChild(loadingEl);
    }

    if (!searchEnabled) {
      inputEl.readOnly = true;
      inputEl.setAttribute('readonly', '');
    }

    function updatePlaceholder() {
      inputEl.placeholder = resolveText(placeholderSpec, rootEl.getAttribute('data-placeholder') || '');
    }

    function isOpen() {
      return rootEl.classList.contains('pi-dropdown--open');
    }

    function setArrowOpen(open) {
      if (!arrowEl) {
        return;
      }
      if (open) {
        arrowEl.classList.add('pi-dropdown__arrow--open');
      } else {
        arrowEl.classList.remove('pi-dropdown__arrow--open');
      }
    }

    function updateSelectionPreview() {
      if (!selectionPreview) return;
      const selectedItem = items.find(item => getValue(item) === selectedValue);
      const label = selectedItem ? getText(selectedItem) : '';
      selectionPreview.textContent = label;
      selectionPreview.hidden = !label || inputEl.value !== label ||
        !inputEl.clientWidth || inputEl.scrollWidth <= inputEl.clientWidth + 1;
    }

    function updateMenuWidth() {
      if (!isOpen() || typeof rootEl.getBoundingClientRect !== 'function') return;
      const bounds = rootEl.getBoundingClientRect();
      const viewportWidth = document.documentElement?.clientWidth || root.innerWidth;
      const viewportHeight = document.documentElement?.clientHeight || root.innerHeight;
      if (!viewportWidth || !viewportHeight) return;
      if (bounds.bottom <= 0 || bounds.top >= viewportHeight) {
        close();
        return;
      }
      const panel = searchEnabled && rootEl.closest?.('.pi-panel');
      const panelBounds = panel?.getBoundingClientRect?.();
      let left = Math.max(0, bounds.left);
      let right = Math.min(viewportWidth, bounds.right);
      if (panelBounds) {
        const panelLeft = Math.max(8, panelBounds.left + 8);
        const panelRight = Math.min(viewportWidth - 8, panelBounds.right - 8);
        if (panelRight - panelLeft > right - left) {
          left = panelLeft;
          right = panelRight;
        }
      }
      const above = Math.max(0, bounds.top - 4);
      const below = Math.max(0, viewportHeight - bounds.bottom - 4);
      menuEl.style.maxHeight = '';
      const heightLimit = rootEl.id === 'themeDropdown' ? Infinity : 300;
      const desired = Math.min(menuEl.scrollHeight || 300, heightLimit);
      const opensAbove = desired > below && above > below;
      const available = opensAbove ? above : below;
      menuEl.style.width = `${Math.max(0, right - left)}px`;
      menuEl.style.left = `${left}px`;
      menuEl.style.maxHeight = `${Math.min(available, heightLimit)}px`;
      menuEl.style.top = opensAbove ? 'auto' : `${bounds.bottom + 4}px`;
      menuEl.style.bottom = opensAbove ? `${viewportHeight - bounds.top + 4}px` : 'auto';
    }

    function handleResize() {
      updateMenuWidth();
      updateSelectionPreview();
    }

    function handleScroll(event) {
      if (event?.target === menuEl || menuEl.contains?.(event?.target)) return;
      updateMenuWidth();
    }

    function render(list) {
      menuEl.textContent = '';
      optionElements = [];
      activeIndex = -1;

      if (!Array.isArray(list) || list.length === 0) {
        const emptyEl = document.createElement('div');
        emptyEl.className = 'pi-dropdown__empty-state';
        emptyEl.textContent = resolveText(emptyTextSpec, 'No items found');
        menuEl.appendChild(emptyEl);
        return;
      }

      if (getGroup) {
        const grouped = new Map();
        for (const item of list) {
          const groupName = String(getGroup(item) ?? '');
          if (!grouped.has(groupName)) {
            grouped.set(groupName, []);
          }
          grouped.get(groupName).push(item);
        }

        for (const [groupName, groupItems] of grouped.entries()) {
          if (groupName) {
            const header = document.createElement('div');
            header.className = 'pi-dropdown__group-header';
            header.textContent = groupName;
            menuEl.appendChild(header);
          }

          for (const item of groupItems) {
            menuEl.appendChild(renderOption(item));
          }
        }
      } else {
        for (const item of list) {
          menuEl.appendChild(renderOption(item));
        }
      }
    }

    function renderOption(item) {
      const optionEl = document.createElement('div');
      optionEl.className = 'pi-dropdown__option';
      optionEl.setAttribute('role', 'option');
      optionElements.push({item, element: optionEl});

      const isUnbound = !!item?.unbound;

      const disabled = isDisabled(item);
      if (disabled) {
        optionEl.classList.add('disabled');
      }

      const nameEl = document.createElement('span');
      nameEl.className = 'pi-dropdown__option-label';
      nameEl.textContent = getText(item);
      optionEl.appendChild(nameEl);

      if (isUnbound) {
        const badgeEl = document.createElement('span');
        badgeEl.className = 'pi-dropdown__option-badge pi-dropdown__option-badge--warn';
        badgeEl.textContent = '!';
        badgeEl.title = resolveText(unboundTitleSpec, 'Unbound');
        optionEl.appendChild(badgeEl);
      }

      optionEl.addEventListener('mousedown', () => {
        if (!disabled) isSelecting = true;
      });

      optionEl.addEventListener('click', () => {
        if (disabled) {
          return;
        }
        selectItem(item);
      });

      return optionEl;
    }

    function filter(searchText) {
      const q = (searchText || '').toLowerCase().trim();
      let filtered = items.filter((item) => getText(item).toLowerCase().includes(q) ||
        (searchGroups && getGroup && String(getGroup(item) ?? '').toLowerCase().includes(q)));
      if (filtered.length > maxResults) {
        filtered = filtered.slice(0, maxResults);
      }
      return filtered;
    }

    function open() {
      if (isBusy) {
        return;
      }
      rootEl.classList.add('pi-dropdown--open');
      inputEl.setAttribute('aria-expanded', 'true');
      setArrowOpen(true);

      if (searchEnabled) {
        const selectedItem = displaySelectedInInput && items.find((item) => getValue(item) === selectedValue);
        const q = selectedItem && inputEl.value === getText(selectedItem) ? '' : (inputEl.value || '').trim();
        render(q ? filter(q) : items);
      } else {
        render(items);
      }
      updateMenuWidth();
      if (isOpen()) root.addEventListener?.('scroll', handleScroll, true);
    }

    function close() {
      searchRevision++;
      rootEl.classList.remove('pi-dropdown--open');
      inputEl.setAttribute('aria-expanded', 'false');
      setArrowOpen(false);
      updateSelectionPreview();
      root.removeEventListener?.('scroll', handleScroll, true);
    }

    function toggle() {
      if (isBusy) {
        return;
      }
      if (isOpen()) {
        close();
      } else {
        open();
      }
    }

    function setItems(newItems) {
      items = Array.isArray(newItems) ? newItems : [];
      if (isOpen()) {
        open();
      }
      updateSelectionPreview();
    }

    function setSelectedValue(value, opts = {}) {
      searchRevision++;
      selectedValue = typeof value === 'string' ? value : '';
      if (clearButton) clearButton.disabled = !selectedValue;
      if (displaySelectedInInput) {
        const selectedItem = items.find((it) => getValue(it) === selectedValue);
        inputEl.value = selectedItem ? getText(selectedItem) : '';
      }

      if (opts.rerender && isOpen()) {
        open();
      }
      updateSelectionPreview();
    }

    function restoreInput() {
      searchRevision++;
      const selectedItem = displaySelectedInInput && items.find((item) => getValue(item) === selectedValue);
      inputEl.value = selectedItem ? getText(selectedItem) : '';
      updateSelectionPreview();
    }

    function selectItem(item) {
      if (isBusy) {
        return;
      }
      selectedValue = getValue(item);
      if (clearButton) clearButton.disabled = !selectedValue;

      if (displaySelectedInInput) {
        inputEl.value = getText(item);
      }

      if (searchEnabled && !displaySelectedInInput) {
        restoreInput();
      }

      close();
      isSelecting = false;

      if (onSelect) {
        onSelect(item);
      }
    }

    function handleInput(e) {
      if (!searchEnabled) {
        return;
      }

      if (isBusy) {
        return;
      }

      const q = e?.target?.value ?? '';
      render(filter(q));
      if (!isOpen() && String(q).trim()) {
        open();
      } else {
        updateMenuWidth();
      }
    }

    function handleBlur() {
      if (!searchEnabled) {
        return;
      }

      if (isSelecting) {
        return;
      }

      searchRevision++;
      if (isOpen()) {
        close();
      }

      restoreInput();
    }

    function handleInputClick(e) {
      if (searchEnabled) {
        return;
      }

      if (isBusy) {
        return;
      }
      e?.stopPropagation?.();
      toggle();
    }

    function handleKeyDown(event) {
      if (isBusy) return;
      if (event.key === 'Escape') {
        if (isOpen()) { event.preventDefault(); close(); restoreInput(); }
        return;
      }
      if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
        event.preventDefault();
        if (!isOpen()) open();
        const enabled = optionElements.filter(entry => !isDisabled(entry.item));
        if (!enabled.length) return;
        const step = event.key === 'ArrowDown' ? 1 : -1;
        activeIndex = activeIndex < 0 ? (step > 0 ? 0 : enabled.length - 1)
          : (activeIndex + step + enabled.length) % enabled.length;
        for (const entry of optionElements) entry.element.classList.remove('pi-dropdown__option--active');
        enabled[activeIndex].element.classList.add('pi-dropdown__option--active');
        enabled[activeIndex].element.scrollIntoView?.({block: 'nearest'});
        return;
      }
      if (event.key === 'Enter' && !isOpen()) {
        event.preventDefault();
        open();
        return;
      }
      if (event.key === 'Enter' && isOpen()) {
        const enabled = optionElements.filter(entry => !isDisabled(entry.item));
        if (activeIndex >= 0 && enabled[activeIndex]) {
          event.preventDefault();
          selectItem(enabled[activeIndex].item);
        }
      }
    }

    const initialReadOnly = inputEl.readOnly;
    const initialReadonlyAttr = inputEl.hasAttribute('readonly');

    function refreshI18n() {
      updatePlaceholder();
      if (clearButton) {
        const label = resolveText({key: 'PropertyInspector.Common.Dropdown.ClearSelection', fallback: 'Clear selection'}, 'Clear selection');
        clearButton.title = label;
        clearButton.setAttribute('aria-label', label);
      }

      if (loadingLabelEl && isBusy) {
        loadingLabelEl.textContent = resolveText(currentLoadingSpec, 'Loading');
      }

      if (loadingLabelEl && rootEl.classList.contains('pi-dropdown--success')) {
        const resolvedSuccessText = resolveText(successTextSpec, '');
        if (resolvedSuccessText.trim().length > 0) {
          loadingLabelEl.textContent = resolvedSuccessText;
        }
      }

      if (isOpen()) {
        if (searchEnabled) {
          const q = (inputEl.value || '').trim();
          render(q ? filter(q) : items);
        } else {
          render(items);
        }
      }
    }

    function setLoading(loading, text = {key: 'PropertyInspector.Common.Status.Loading', fallback: 'Loading'}) {
      const next = !!loading;
      if (next === isBusy) {
        currentLoadingSpec = text === undefined ? currentLoadingSpec : text;
        if (isBusy && loadingLabelEl) {
          loadingLabelEl.textContent = resolveText(currentLoadingSpec, 'Loading');
        }
        return;
      }

      // Cancel any pending state transitions.
      loadingToken += 1;
      if (pendingTimer) {
        clearTimeout(pendingTimer);
        pendingTimer = null;
      }

      if (next) {
        currentLoadingSpec = text === undefined ? currentLoadingSpec : text;
        isBusy = true;
        loadingStartedAt = Date.now();

        close();
        rootEl.classList.remove('pi-dropdown--success');
        rootEl.classList.add('pi-dropdown--loading');
        inputEl.readOnly = true;
        inputEl.setAttribute('readonly', '');
        inputEl.blur?.();
        toggleEl.setAttribute('aria-disabled', 'true');

        if (loadingLabelEl) {
          loadingLabelEl.textContent = resolveText(currentLoadingSpec, 'Loading');
        }
        return;
      }

      // Transition from loading -> success -> idle.
      const token = loadingToken;
      const elapsed = Date.now() - loadingStartedAt;
      const remaining = Math.max(0, minLoadingMs - elapsed);

      pendingTimer = setTimeout(() => {
        if (token !== loadingToken) {
          return;
        }

        rootEl.classList.remove('pi-dropdown--loading');
        rootEl.classList.add('pi-dropdown--success');

        const resolvedSuccessText = resolveText(successTextSpec, '');
        if (loadingLabelEl && resolvedSuccessText.trim().length > 0) {
          loadingLabelEl.textContent = resolvedSuccessText;
        }

        pendingTimer = setTimeout(() => {
          if (token !== loadingToken) {
            return;
          }

          rootEl.classList.remove('pi-dropdown--success');
          toggleEl.removeAttribute('aria-disabled');

          inputEl.readOnly = initialReadOnly;
          if (initialReadonlyAttr) {
            inputEl.setAttribute('readonly', '');
          } else {
            inputEl.removeAttribute('readonly');
          }

          isBusy = false;
          pendingTimer = null;
        }, successFlashMs);
      }, remaining);
    }

    // Wire listeners
    updatePlaceholder();
    if (clearButton) {
      const label = resolveText({key: 'PropertyInspector.Common.Dropdown.ClearSelection', fallback: 'Clear selection'}, 'Clear selection');
      clearButton.title = label;
      clearButton.setAttribute('aria-label', label);
      clearButton.addEventListener('mousedown', event => event.preventDefault());
      clearButton.addEventListener('click', () => {
        if (!selectedValue) return;
        close();
        setSelectedValue('');
        onClear();
      });
    }
    const unsubscribeI18n = root.SCPI?.i18n?.onChange?.(() => {
      refreshI18n();
    });
    inputEl.addEventListener('keydown', handleKeyDown);

    if (searchEnabled) {
      const debouncer = root.SCPI?.util?.debounce || root.debounce;
      const handleSearch = request => {
        if (request.revision === searchRevision) handleInput({target: {value: request.value}});
      };
      const debounced = typeof debouncer === 'function' ? debouncer(handleSearch, 150) : handleSearch;
      inputEl.addEventListener('input', event => {
        searchRevision++;
        debounced({value: event.target.value, revision: searchRevision});
      });
      inputEl.addEventListener('blur', handleBlur);
      inputEl.addEventListener('focus', () => {
        const selected = items.find(item => getValue(item) === selectedValue);
        if (selected && inputEl.value === getText(selected)) inputEl.select?.();
      });
    } else {
      inputEl.addEventListener('click', handleInputClick);
    }

    toggleEl.addEventListener('click', (e) => {
      e.stopPropagation();
      toggle();
    });

    function handleDocumentClick(event) {
      isSelecting = false;
      if (!rootEl.contains(event.target)) {
        if (isOpen()) {
          close();
        }
        if (searchEnabled) {
          restoreInput();
        }
      }
    }
    document.addEventListener('click', handleDocumentClick, true);
    root.addEventListener?.('resize', handleResize);
    const resizeObserver = typeof root.ResizeObserver === 'function' && searchEnabled
      ? new root.ResizeObserver(handleResize) : null;
    resizeObserver?.observe(inputEl);

    return {
      setItems,
      setSelectedValue,
      setLoading,
      isOpen,
      dispose() {
        close();
        if (pendingTimer) clearTimeout(pendingTimer);
        document.removeEventListener('click', handleDocumentClick, true);
        root.removeEventListener?.('resize', handleResize);
        resizeObserver?.disconnect();
        if (typeof unsubscribeI18n === 'function') unsubscribeI18n();
      }
    };
  }

  const SCPI = root.SCPI = root.SCPI || {};
  SCPI.ui = SCPI.ui || {};
  SCPI.ui.dropdown = {
    initDropdown
  };

  // Back-compat
  root.SCDropdown = root.SCDropdown || SCPI.ui.dropdown;
})();
