const templateConfig = window.DataverseToolsTemplateConfig || {};
    let monacoEditor = null;
    const environmentUrl = templateConfig.environmentUrl || "";
    let busyCount = 0;
    const exampleQueries = [
      {
        name: 'Contacts (basic list)',
        query: `FROM contact
SELECT fullname AS "Full Name", emailaddress1 AS "Email"
ORDER BY fullname ASC`
      },
      {
        name: 'Contacts with account name (JOIN)',
        query: `FROM contact c
INNER JOIN account a ON a.primarycontactid = c.contactid
SELECT c.fullname AS "Full Name", c.emailaddress1 AS "Email", a.name AS "Account Name"
WHERE a.statecode = 0
ORDER BY a.name ASC`
      },
      {
        name: 'Accounts and owner (JOIN)',
        query: `FROM account a
INNER JOIN systemuser u ON u.systemuserid = a.ownerid
SELECT a.name AS "Account", u.fullname AS "Owner"
WHERE a.statecode = 0
ORDER BY a.name ASC`
      },
      {
        name: 'Open opportunities by account (JOIN)',
        query: `FROM opportunity o
INNER JOIN account a ON a.accountid = o.parentaccountid
SELECT o.name AS "Opportunity", a.name AS "Account", o.estimatedvalue AS "Estimated Value"
WHERE o.statecode = 0
ORDER BY o.name ASC`
      },
      {
        name: 'Contact count by account (GROUP BY)',
        query: `FROM contact c
INNER JOIN account a ON a.primarycontactid = c.contactid
SELECT a.name AS "Account Name", COUNT(c.contactid) AS "Contact Count"
WHERE a.statecode = 0
GROUP BY a.name`
      },
      {
        name: 'Opportunity totals by account (GROUP BY)',
        query: `FROM opportunity o
INNER JOIN account a ON a.accountid = o.parentaccountid
SELECT a.name AS "Account Name", SUM(o.estimatedvalue) AS "Total Estimated Value", COUNT(o.opportunityid) AS "Opportunity Count"
WHERE o.statecode = 0
GROUP BY a.name`
      }
    ];

    const state = {
      query: '',
      pageSize: templateConfig.defaultPageSize || 100,
      pages: [],
      currentIndex: -1,
      hasSearchResult: false,
      entity: '',
      columns: [],
      sortColumn: null,
      sortDirection: 'asc',
      translatedQuery: '',
      knownTables: new Set(),
      knownFieldsByTable: {}
    };

    initializeMetadata();
    initializeQueryEditor();
    DataverseToolsQueryCollapse.initializeById("queryCollapseButton", "querySection", {
      onExpanded: () => {
        if (monacoEditor) {
          monacoEditor.layout();
        }
      }
    });
    initializeExampleQueries();
    initializeQueryFileActions();
    updateActionButtonsState();

    function initializeExampleQueries() {
      const select = document.getElementById('exampleQuerySelect');
      const insertButton = document.getElementById('insertExampleBtn');
      if (!select || !insertButton) {
        return;
      }

      exampleQueries.forEach((example, index) => {
        const option = document.createElement('option');
        option.value = `${index}`;
        option.textContent = example.name;
        select.appendChild(option);
      });

      insertButton.disabled = true;

      select.addEventListener('change', () => {
        insertButton.disabled = !select.value;
      });

      insertButton.addEventListener('click', () => {
        const selected = getSelectedExampleQuery();
        if (!selected) {
          return;
        }

        setQueryText(selected.query);
      });
    }

    function initializeQueryFileActions() {
      const saveButton = document.getElementById('saveQueryBtn');
      const openButton = document.getElementById('openQueryBtn');
      const openFileInput = document.getElementById('openQueryFileInput');
      if (!saveButton || !openButton || !openFileInput) {
        return;
      }

      saveButton.addEventListener('click', async () => {
        await withBusy('Saving query file...', async () => {
          clearError();
          setQueryFileStatus('');
          const query = getQueryText().trim();

          if (!query) {
            setError('Query is required.');
            return;
          }

          try {
            const fileName = `fastsearch-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, '-')}.sql`;
            if (window.showSaveFilePicker) {
              const handle = await window.showSaveFilePicker({
                suggestedName: fileName,
                types: [{
                  description: 'SQL query file',
                  accept: {
                    'text/plain': ['.sql', '.txt']
                  }
                }]
              });

              const writable = await handle.createWritable();
              await writable.write(query);
              await writable.close();
              setQueryFileStatus(`Saved query file '${handle.name || fileName}'.`);
              return;
            }

            const blob = new Blob([query], { type: 'text/plain;charset=utf-8;' });
            const url = URL.createObjectURL(blob);
            const link = document.createElement('a');
            link.href = url;
            link.download = fileName;
            document.body.appendChild(link);
            link.click();
            document.body.removeChild(link);
            URL.revokeObjectURL(url);
            setQueryFileStatus(`Saved query file '${fileName}'.`);
          } catch (error) {
            if (error && error.name === 'AbortError') {
              return;
            }

            setError(`Unable to save query file: ${error?.message || 'unknown error'}`);
          }
        });
      });

      openButton.addEventListener('click', async () => {
        await withBusy('Opening query file...', async () => {
          clearError();
          setQueryFileStatus('');
          try {
            if (window.showOpenFilePicker) {
              const handles = await window.showOpenFilePicker({
                multiple: false,
                types: [{
                  description: 'SQL query file',
                  accept: {
                    'text/plain': ['.sql', '.txt']
                  }
                }]
              });

              if (!handles || handles.length === 0) {
                return;
              }

              const file = await handles[0].getFile();
              const text = await file.text();
              setQueryText(text || '');
              setQueryFileStatus(`Opened query file '${file.name}'.`);
              return;
            }

            openFileInput.value = '';
            openFileInput.click();
          } catch (error) {
            if (error && error.name === 'AbortError') {
              return;
            }

            setError(`Unable to open query file: ${error?.message || 'unknown error'}`);
          }
        });
      });

      openFileInput.addEventListener('change', async () => {
        const selectedFile = openFileInput.files && openFileInput.files.length > 0
          ? openFileInput.files[0]
          : null;
        if (!selectedFile) {
          return;
        }

        try {
          const text = await selectedFile.text();
          setQueryText(text || '');
          setQueryFileStatus(`Opened query file '${selectedFile.name}'.`);
        } catch (error) {
          setError(`Unable to read query file: ${error?.message || 'unknown error'}`);
        }
      });
    }

    function getSelectedExampleQuery() {
      const select = document.getElementById('exampleQuerySelect');
      if (!select || !select.value) {
        return null;
      }

      const index = Number.parseInt(select.value, 10);
      if (!Number.isInteger(index) || index < 0 || index >= exampleQueries.length) {
        return null;
      }

      return exampleQueries[index];
    }

    async function initializeMetadata() {
      setMetadataStatus('Metadata is still loading (intellisense partially available)...');
      try {
        const response = await fetch('/api/metadata', { method: 'GET' });
        const data = await response.json();
        if (!data.success) {
          setMetadataStatus('Metadata failed to load. Intellisense may be incomplete.');
          return;
        }

        (data.tables || []).forEach(table => {
          if (table) {
            state.knownTables.add(table.toLowerCase());
          }
        });

        const fieldsByTable = data.fieldsByTable || {};
        Object.keys(fieldsByTable).forEach(table => {
          const normalizedTable = table.toLowerCase();
          state.knownFieldsByTable[normalizedTable] = state.knownFieldsByTable[normalizedTable] || new Set();
          (fieldsByTable[table] || []).forEach(field => {
            if (field) {
              state.knownFieldsByTable[normalizedTable].add(field);
            }
          });
        });
        setMetadataStatus('');
      } catch {
        setMetadataStatus('Metadata failed to load. Intellisense may be incomplete.');
      }
    }

    function setMetadataStatus(value) {
      const status = document.getElementById('metadataStatus');
      if (!status) {
        return;
      }

      status.textContent = value || '';
    }

    function initializeQueryEditor() {
      const fallbackTextarea = document.getElementById('query');
      const defaultQuery = 'FROM contact\nSELECT fullname, emailaddress1\nORDER BY fullname DESC';
      fallbackTextarea.value = defaultQuery;

      if (typeof require === 'undefined' || typeof window.require === 'undefined') {
        fallbackTextarea.style.display = 'block';
        return;
      }

      window.require.config({ paths: { vs: 'https://cdnjs.cloudflare.com/ajax/libs/monaco-editor/0.52.2/min/vs' } });
      window.require(['vs/editor/editor.main'], () => {
        monacoEditor = monaco.editor.create(document.getElementById('queryEditor'), {
          value: defaultQuery,
          language: 'sql',
          minimap: { enabled: false },
          wordWrap: 'on',
          automaticLayout: true,
          fontSize: 13,
          scrollBeyondLastLine: false
        });

        monaco.languages.registerCompletionItemProvider('sql', {
          triggerCharacters: [' ', '.', ','],
          provideCompletionItems: (model, position) => {
            const textUntilPosition = model.getValueInRange({
              startLineNumber: 1,
              startColumn: 1,
              endLineNumber: position.lineNumber,
              endColumn: position.column
            });
            const currentLineText = model.getLineContent(position.lineNumber).slice(0, Math.max(0, position.column - 1));
            const completionPrefix = getCompletionTokenPrefix(currentLineText);
            const completionRange = new monaco.Range(
              position.lineNumber,
              Math.max(1, position.column - completionPrefix.length),
              position.lineNumber,
              position.column
            );

            const keywordSuggestions = [
              'FROM', 'SELECT', 'INNER JOIN', 'ON', 'AS', 'WHERE', 'GROUP BY', 'ORDER BY', 'ASC', 'DESC', 'AND', 'OR', 'LIKE', 'NULL', 'COUNT', 'SUM', 'AVG', 'MIN', 'MAX'
            ].map(keyword => ({
              label: keyword,
              kind: monaco.languages.CompletionItemKind.Keyword,
              insertText: keyword,
              range: completionRange
            }));

            const aggregateFunctionSuggestions = [
              { label: 'COUNT()', insertText: 'COUNT(${1:*}) AS "${2:Count}"' },
              { label: 'SUM()', insertText: 'SUM(${1:table.field}) AS "${2:Total}"' },
              { label: 'AVG()', insertText: 'AVG(${1:table.field}) AS "${2:Average}"' },
              { label: 'MIN()', insertText: 'MIN(${1:table.field}) AS "${2:Minimum}"' },
              { label: 'MAX()', insertText: 'MAX(${1:table.field}) AS "${2:Maximum}"' }
            ].map(item => ({
              label: item.label,
              kind: monaco.languages.CompletionItemKind.Function,
              insertText: item.insertText,
              insertTextRules: monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet,
              range: completionRange
            }));

            const activeSources = getActiveSources(textUntilPosition);
            const sourceQualifier = detectSourceQualifier(textUntilPosition);
            const tableSuggestions = Array.from(state.knownTables)
              .sort((a, b) => a.localeCompare(b))
              .map(table => ({
                label: table,
                kind: monaco.languages.CompletionItemKind.Class,
                insertText: table,
                range: completionRange
              }));

            const sourceSuggestions = activeSources
              .map(source => source.name)
              .filter((value, index, array) => array.indexOf(value) === index)
              .sort((a, b) => a.localeCompare(b))
              .map(name => ({
                label: name,
                kind: monaco.languages.CompletionItemKind.Variable,
                insertText: name,
                range: completionRange
              }));

            const fieldSuggestions = buildFieldSuggestions(activeSources, sourceQualifier, completionRange);

            const context = detectCompletionContext(textUntilPosition);
            let suggestions = keywordSuggestions;
            if (context === 'from' || context === 'join') {
              suggestions = [...tableSuggestions, ...keywordSuggestions];
            } else if (context === 'select') {
              suggestions = [...fieldSuggestions, ...aggregateFunctionSuggestions, ...sourceSuggestions, ...keywordSuggestions, ...tableSuggestions];
            } else if (context === 'where' || context === 'order' || context === 'on' || context === 'group') {
              suggestions = [...fieldSuggestions, ...sourceSuggestions, ...keywordSuggestions, ...tableSuggestions];
            }

            return { suggestions };
          }
        });
      }, () => {
        fallbackTextarea.style.display = 'block';
      });
    }

    function getQueryText() {
      if (monacoEditor) {
        return monacoEditor.getValue();
      }

      return document.getElementById('query').value;
    }

    function setQueryText(value) {
      if (monacoEditor) {
        monacoEditor.setValue(value);
        return;
      }

      document.getElementById('query').value = value;
    }

    function getActiveSources(text) {
      return DataverseToolsTemplateHelpers.getActiveSources(text);
    }

    function buildFieldSuggestions(activeSources, sourceQualifier, completionRange) {
      const includeUnqualified = shouldIncludeUnqualifiedFieldSuggestions(sourceQualifier);
      const seen = new Set();
      const suggestions = [];

      activeSources
        .filter(source => !sourceQualifier || source.name === sourceQualifier)
        .forEach(source => {
        const fields = Array.from(state.knownFieldsByTable[source.table] || []);
        fields.sort((a, b) => a.localeCompare(b)).forEach(field => {
          const unqualifiedKey = field.toLowerCase();
          if (includeUnqualified && !seen.has(unqualifiedKey)) {
            seen.add(unqualifiedKey);
            suggestions.push({
              label: field,
              kind: monaco.languages.CompletionItemKind.Field,
              insertText: field,
              range: completionRange
            });
          }

          const qualifiedLabel = `${source.name}.${field}`;
          const qualifiedKey = qualifiedLabel.toLowerCase();
          if (!seen.has(qualifiedKey)) {
            seen.add(qualifiedKey);
            suggestions.push({
              label: qualifiedLabel,
              kind: monaco.languages.CompletionItemKind.Field,
              insertText: qualifiedLabel,
              range: completionRange
            });
          }
        });
      });

      return suggestions;
    }

    function detectSourceQualifier(text) {
      return DataverseToolsTemplateHelpers.detectSourceQualifier(text);
    }

    function detectCompletionContext(text) {
      return DataverseToolsTemplateHelpers.detectCompletionContext(text);
    }

    function getCompletionTokenPrefix(text) {
      return DataverseToolsTemplateHelpers.getCompletionTokenPrefix(text);
    }

    function shouldIncludeUnqualifiedFieldSuggestions(sourceQualifier) {
      return DataverseToolsTemplateHelpers.shouldIncludeUnqualifiedFieldSuggestions(sourceQualifier);
    }

    document.getElementById('searchBtn').addEventListener('click', async () => {
      const loadInfo = document.getElementById('loadInfo');
      if (loadInfo) {
        loadInfo.style.display = 'none';
      }

      await withBusy('Searching...', async () => {
        clearError();
        setQueryFileStatus('');
        const query = getQueryText().trim();
        const pageSize = parseInt(document.getElementById('pageSize').value, 10);
        if (!query) {
          setError('Query is required.');
          return;
        }

        state.query = query;
        state.pageSize = Number.isFinite(pageSize) ? pageSize : (templateConfig.defaultPageSize || 100);
        state.pages = [];
        state.currentIndex = -1;
        state.hasSearchResult = false;
        state.columns = [];
        state.sortColumn = null;
        state.sortDirection = 'asc';
        state.translatedQuery = '';
        updateActionButtonsState();
        renderTranslatedQuery();

        const page = await fetchPage(1, null);
        if (!page) return;
        state.pages.push(page);
        state.currentIndex = 0;
        state.hasSearchResult = state.pages.some(current => Array.isArray(current.rows) && current.rows.length > 0);
        updateActionButtonsState();
        renderCurrent();
      });
    });

    document.getElementById('newBtn').addEventListener('click', () => {
      state.pages = [];
      state.currentIndex = -1;
      state.hasSearchResult = false;
      state.entity = '';
      state.columns = [];
      state.translatedQuery = '';
      clearError();
      setQueryFileStatus('');
      setQueryText('');
      document.getElementById('meta').textContent = '';
      document.getElementById('jumpPage').value = '';
      document.getElementById('resultsTable').innerHTML = '';
      document.getElementById('paginationContainer').style.display = 'none';
      updateActionButtonsState();
      renderTranslatedQuery();
    });

    document.getElementById('showTranslatedQuery').addEventListener('change', () => {
      renderTranslatedQuery();
    });

    document.getElementById('showIdsInValues')?.addEventListener('change', () => {
      renderCurrent();
    });

    document.getElementById('prevBtn').addEventListener('click', () => {
      if (state.currentIndex <= 0) return;
      state.currentIndex--;
      renderCurrent();
    });

    document.getElementById('nextBtn').addEventListener('click', async () => {
      if (state.currentIndex < 0) return;
      clearError();
      const current = state.pages[state.currentIndex];
      if (state.currentIndex < state.pages.length - 1) {
        state.currentIndex++;
        renderCurrent();
        return;
      }

      if (!current.moreRecords) {
        return;
      }

      const nextPage = await fetchPage(current.pageNumber + 1, current.nextPagingCookie || null);
      if (!nextPage) return;
      state.pages.push(nextPage);
      state.currentIndex++;
      renderCurrent();
    });

    document.getElementById('jumpBtn').addEventListener('click', async () => {
      if (state.currentIndex < 0 || state.pages.length === 0) return;
      clearError();
      const jumpValue = parseInt(document.getElementById('jumpPage').value, 10);
      if (!Number.isFinite(jumpValue) || jumpValue < 1) {
        setError('Enter a valid page number (>= 1).');
        return;
      }

      await jumpToPage(jumpValue);
    });

    document.getElementById('exportBtn').addEventListener('click', async () => {
      await withBusy('Exporting CSV...', async () => {
        if (state.currentIndex < 0 || state.pages.length === 0) {
          setError('No search result to export.');
          return;
        }

        clearError();

        const loadedAll = await ensureAllPagesLoaded();
        if (!loadedAll) {
          return;
        }

        const allRows = state.pages.flatMap(page => page.rows || []);
        const rows = getSortedRows(allRows);
        if (!rows || rows.length === 0) {
          setError('No search result to export.');
          return;
        }

        const columns = getColumnsForRows(rows);
        const csvLines = [columns.map(escapeCsv).join(',')];
        rows.forEach(row => {
          csvLines.push(columns.map(column => escapeCsv(formatResultCellValue((row.values || {})[column] ?? ''))).join(','));
        });

        const blob = new Blob([csvLines.join('\r\n')], { type: 'text/csv;charset=utf-8;' });
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        const timestamp = new Date().toISOString().replace(/[:.]/g, '-');
        link.href = url;
        link.download = `fastsearch-${state.entity || 'result'}-all-${timestamp}.csv`;
        document.body.appendChild(link);
        link.click();
        document.body.removeChild(link);
        URL.revokeObjectURL(url);
      });
    });

    document.getElementById('closeBtn').addEventListener('click', async () => {
      await DataverseToolsTemplateUi.shutdownAndClose('/api/shutdown');
    });

    DataverseToolsTemplateUi.registerBeforeUnloadShutdown('/api/shutdown');

    async function fetchPage(pageNumber, pagingCookie) {
      const payload = {
        query: state.query,
        pageNumber,
        pageSize: state.pageSize,
        pagingCookie,
        includeTranslatedQuery: !!document.getElementById('showTranslatedQuery')?.checked
      };

      const response = await fetch('/api/search', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(payload)
      });
      const data = await response.json();
      if (!data.success) {
        setError(data.error || 'Search failed.');
        return null;
      }

      state.entity = data.entityLogicalName || '';
      state.columns = Array.isArray(data.columns) ? data.columns : [];
      state.translatedQuery = data.translatedQuery || '';
      if (state.entity) {
        const normalizedTable = state.entity.toLowerCase();
        state.knownTables.add(normalizedTable);
        state.knownFieldsByTable[normalizedTable] = state.knownFieldsByTable[normalizedTable] || new Set();
      }

      return data;
    }

    function renderCurrent() {
      const paginationContainer = document.getElementById('paginationContainer');
      state.hasSearchResult = state.pages.some(current => Array.isArray(current.rows) && current.rows.length > 0);
      updateActionButtonsState();
      const page = state.pages[state.currentIndex];
      renderTranslatedQuery();
      if (!page || !page.rows) {
        paginationContainer.style.display = 'none';
        return;
      }

      const rows = getSortedRows(page.rows);

      const start = ((page.pageNumber - 1) * state.pageSize) + 1;
      const end = start + rows.length - 1;

      const totalPagesText = page.totalPageCount && page.totalPageCount > 0
        ? `${page.totalPageCount}`
        : (page.moreRecords ? `${state.pages.length}+` : `${Math.max(state.pages.length, page.pageNumber)}`);

      const totalRecordsText = Number.isInteger(page.totalRecordCount) && page.totalRecordCount >= 0
        ? `${page.totalRecordCount}`
        : (page.moreRecords ? 'Unknown' : `${state.pages.reduce((sum, current) => sum + (current.rows?.length || 0), 0)}`);

      document.getElementById('meta').textContent =
        `Entity: ${state.entity} | Current page: ${page.pageNumber} | Total pages: ${totalPagesText} | Records on page: ${rows.length ? `${start}-${end}` : '0'} | Total records: ${totalRecordsText} | More records: ${page.moreRecords ? 'yes' : 'no'}`;

      const table = document.getElementById('resultsTable');
      table.innerHTML = '';

      if (!rows || rows.length === 0) {
        paginationContainer.style.display = 'none';
        return;
      }

      paginationContainer.style.display = 'block';

      const columns = getColumnsForRows(rows);
      const recordUrls = rows.map(row => getRecordUrl(row.recordId));
      const showLinkColumn = recordUrls.some(url => !!url);
      
      const hasDisplayIdValues = rows.some(row => 
        columns.some(column => hasDisplayIdFormat((row.values || {})[column] ?? ''))
      );
      updateShowIdsCheckboxVisibility(hasDisplayIdValues);

      const thead = document.createElement('thead');
      const headerRow = document.createElement('tr');
      if (showLinkColumn) {
        const linkHeader = document.createElement('th');
        linkHeader.className = 'link-col';
        linkHeader.textContent = '';
        headerRow.appendChild(linkHeader);
      }
      columns.forEach(column => {
        const th = document.createElement('th');
        const isActiveSort = state.sortColumn === column;
        const sortIndicator = isActiveSort ? (state.sortDirection === 'asc' ? ' ▲' : ' ▼') : '';
        th.textContent = `${column}${sortIndicator}`;
        th.addEventListener('click', () => {
          if (state.sortColumn === column) {
            state.sortDirection = state.sortDirection === 'asc' ? 'desc' : 'asc';
          } else {
            state.sortColumn = column;
            state.sortDirection = 'asc';
          }

          renderCurrent();
        });
        headerRow.appendChild(th);
      });
      thead.appendChild(headerRow);

      const tbody = document.createElement('tbody');
      rows.forEach((row, rowIndex) => {
        const tr = document.createElement('tr');
        if (showLinkColumn) {
          const linkCell = document.createElement('td');
          linkCell.className = 'link-col';
          const recordUrl = recordUrls[rowIndex] || '';
          if (recordUrl) {
            const anchor = document.createElement('a');
            anchor.className = 'row-link';
            anchor.href = recordUrl;
            anchor.target = '_blank';
            anchor.rel = 'noopener noreferrer';
            anchor.title = 'Open record';
            anchor.textContent = '🔗';
            linkCell.appendChild(anchor);
          }

          tr.appendChild(linkCell);
        }

        columns.forEach(column => {
          const td = document.createElement('td');
          td.textContent = formatResultCellValue((row.values || {})[column] ?? '');
          tr.appendChild(td);
        });
        tbody.appendChild(tr);
      });

      table.appendChild(thead);
      table.appendChild(tbody);
    }

    function renderTranslatedQuery() {
      const container = document.getElementById('translatedQueryContainer');
      const value = document.getElementById('translatedQueryValue');
      const showToggle = document.getElementById('showTranslatedQuery');
      const shouldShow = !!showToggle?.checked && !!state.translatedQuery;
      container.style.display = shouldShow ? 'block' : 'none';
      value.textContent = shouldShow ? formatXml(state.translatedQuery) : '';
    }

    function formatResultCellValue(value) {
      const rawValue = value == null ? '' : `${value}`;
      const showIdsToggle = document.getElementById('showIdsInValues');
      if (showIdsToggle?.checked) {
        return rawValue;
      }

      if (!hasDisplayIdFormat(rawValue)) {
        return rawValue;
      }

      const separator = ' | ';
      const separatorIndex = rawValue.lastIndexOf(separator);
      return rawValue.substring(0, separatorIndex).trimEnd();
    }

    function hasDisplayIdFormat(value) {
      const rawValue = value == null ? '' : `${value}`;
      const separator = ' | ';
      const separatorIndex = rawValue.lastIndexOf(separator);
      if (separatorIndex < 0) {
        return false;
      }

      const idPart = rawValue.substring(separatorIndex + separator.length).trim();
      return idPart.length > 0;
    }

    function updateShowIdsCheckboxVisibility(visible) {
      const label = document.getElementById('showIdsInValuesLabel');
      if (label) {
        label.style.display = visible ? '' : 'none';
      }
    }

    function formatXml(xmlText) {
      if (!xmlText) {
        return '';
      }

      try {
        const parser = new DOMParser();
        const xmlDocument = parser.parseFromString(xmlText, 'application/xml');
        if (xmlDocument.getElementsByTagName('parsererror').length > 0) {
          return xmlText;
        }

        return prettyPrintXmlNode(xmlDocument.documentElement, 0).trim();
      } catch {
        return xmlText;
      }
    }

    function prettyPrintXmlNode(node, level) {
      const indent = '  '.repeat(level);
      const attributes = Array.from(node.attributes || [])
        .map(attribute => ` ${attribute.name}="${attribute.value}"`)
        .join('');

      const children = Array.from(node.childNodes || []);
      const elementChildren = children.filter(child => child.nodeType === Node.ELEMENT_NODE);
      const textChildren = children
        .filter(child => child.nodeType === Node.TEXT_NODE)
        .map(child => (child.textContent || '').trim())
        .filter(text => text.length > 0);

      if (elementChildren.length === 0 && textChildren.length === 0) {
        return `${indent}<${node.nodeName}${attributes} />`;
      }

      if (elementChildren.length === 0 && textChildren.length === 1) {
        return `${indent}<${node.nodeName}${attributes}>${textChildren[0]}</${node.nodeName}>`;
      }

      const innerParts = [];
      textChildren.forEach(text => {
        innerParts.push(`${'  '.repeat(level + 1)}${text}`);
      });

      elementChildren.forEach(child => {
        innerParts.push(prettyPrintXmlNode(child, level + 1));
      });

      return `${indent}<${node.nodeName}${attributes}>\n${innerParts.join('\n')}\n${indent}</${node.nodeName}>`;
    }

    function setError(message) {
      document.getElementById('error').textContent = message || '';
    }

    function setQueryFileStatus(message) {
      document.getElementById('queryFileStatus').textContent = message || '';
    }

    function setButtonsDisabled(disabled) {
      document.querySelectorAll('button').forEach(button => {
        button.disabled = disabled;
      });

      if (!disabled) {
        updateActionButtonsState();
      }
    }

    function updateActionButtonsState() {
      const saveButton = document.getElementById('saveQueryBtn');
      const exportButton = document.getElementById('exportBtn');
      const shouldEnableResultActions = !!state.hasSearchResult && busyCount === 0;
      if (saveButton) {
        saveButton.disabled = !shouldEnableResultActions;
      }

      if (exportButton) {
        exportButton.disabled = !shouldEnableResultActions;
      }
    }

    function showProgress(message) {
      document.getElementById('progressText').textContent = message || 'Processing...';
      document.getElementById('progressContainer').style.display = 'block';
    }

    function hideProgress() {
      document.getElementById('progressContainer').style.display = 'none';
      document.getElementById('progressText').textContent = 'Processing...';
    }

    async function withBusy(message, operation) {
      if (busyCount === 0) {
        setButtonsDisabled(true);
        showProgress(message);
      }

      busyCount++;
      try {
        await operation();
      } finally {
        busyCount = Math.max(0, busyCount - 1);
        if (busyCount === 0) {
          hideProgress();
          setButtonsDisabled(false);
        }
      }
    }

    function clearError() {
      setError('');
    }

    async function jumpToPage(targetPageNumber) {
      if (targetPageNumber <= state.pages.length) {
        state.currentIndex = targetPageNumber - 1;
        renderCurrent();
        return;
      }

      let current = state.pages[state.pages.length - 1];
      while (state.pages.length < targetPageNumber) {
        if (!current.moreRecords) {
          setError(`Page ${targetPageNumber} is not available.`);
          return;
        }

        const nextPage = await fetchPage(current.pageNumber + 1, current.nextPagingCookie || null);
        if (!nextPage) {
          return;
        }

        state.pages.push(nextPage);
        current = nextPage;
      }

      state.currentIndex = targetPageNumber - 1;
      renderCurrent();
    }

    function getSortedRows(rows) {
      if (!rows || rows.length === 0) {
        return [];
      }

      if (!state.sortColumn) {
        return rows;
      }

      const directionMultiplier = state.sortDirection === 'desc' ? -1 : 1;
      return [...rows].sort((a, b) => {
        const left = ((a.values || {})[state.sortColumn] ?? '').toString();
        const right = ((b.values || {})[state.sortColumn] ?? '').toString();
        return left.localeCompare(right, undefined, { numeric: true, sensitivity: 'base' }) * directionMultiplier;
      });
    }

    function getColumnsForRows(rows) {
      if (Array.isArray(state.columns) && state.columns.length > 0) {
        return state.columns
          .map(column => column && column.name ? column.name : null)
          .filter(name => !!name);
      }

      if (!rows || rows.length === 0) {
        return [];
      }

      return Object.keys(rows[0].values || {});
    }

    function getRecordUrl(recordId) {
      if (!environmentUrl || !state.entity || !recordId) {
        return '';
      }

      if (/^0{8}-0{4}-0{4}-0{4}-0{12}$/i.test(recordId)) {
        return '';
      }

      const baseUrl = environmentUrl.endsWith('/') ? environmentUrl.slice(0, -1) : environmentUrl;
      return `${baseUrl}/main.aspx?etn=${encodeURIComponent(state.entity)}&pagetype=entityrecord&id=${encodeURIComponent(recordId)}`;
    }

    function escapeCsv(value) {
      const text = (value ?? '').toString();
      if (text.includes('"') || text.includes(',') || text.includes('\n') || text.includes('\r')) {
        return `"${text.replace(/"/g, '""')}"`;
      }

      return text;
    }

    async function ensureAllPagesLoaded() {
      if (state.pages.length === 0) {
        return false;
      }

      let current = state.pages[state.pages.length - 1];
      while (current.moreRecords) {
        const nextPage = await fetchPage(current.pageNumber + 1, current.nextPagingCookie || null);
        if (!nextPage) {
          setError('Unable to fetch all pages for export.');
          return false;
        }

        state.pages.push(nextPage);
        current = nextPage;
      }

      return true;
    }
