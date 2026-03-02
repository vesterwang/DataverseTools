const templateConfig = window.DataverseToolsTemplateConfig || {};
    let monacoEditor = null;
    const defaultQuery = templateConfig.defaultQuery || "";
    const environmentUrl = templateConfig.environmentUrl || "";

    const state = {
        rows: [],
        pageNumber: 1,
        pageSize: templateConfig.defaultPageSize || 100,
        pagingCookie: null,
        moreRecords: false,
        queryText: defaultQuery,
        selectedRecordId: null,
        selectedEntityLogicalName: null,
        detailById: new Map(),
        historyRows: [],
        historyMoreRecords: false,
        selectedTimelineAuditId: null,
        viewMode: "list",
        isAuditTarget: false,
        sortColumn: null,
        sortDirection: "asc",
        knownTables: new Set(),
        knownFieldsByTable: {}
    };
    const exampleQueries = [
        {
            name: "Contacts",
            query: `FROM contact
SELECT fullname
ORDER BY createdon DESC`
        },
        {
            name: "Accounts with alias",
            query: `FROM account
SELECT name as "Account Name", accountnumber as "Account Number"
ORDER BY createdon DESC`
        },
        {
            name: "Account updates",
            query: `FROM audit
SELECT createdon, action, userid
WHERE objecttypecode = 'account'
ORDER BY createdon DESC`
        },
        {
            name: "Recent user events",
            query: `FROM audit
SELECT createdon, action, objectid
WHERE userid <> NULL
ORDER BY createdon DESC`
        },
        {
            name: "Deleted records",
            query: `FROM audit
SELECT createdon, operation, userid, objecttypecode
WHERE operation = 3
ORDER BY createdon DESC`
        }
    ];

    const newQueryButton = document.getElementById("newQueryButton");
    const saveQueryButton = document.getElementById("saveQueryButton");
    const openQueryButton = document.getElementById("openQueryButton");
    const openQueryFileInput = document.getElementById("openQueryFileInput");
    const exampleQuerySelect = document.getElementById("exampleQuerySelect");
    const insertExampleButton = document.getElementById("insertExampleButton");
    const searchButton = document.getElementById("searchButton");
    const closeButton = document.getElementById("closeButton");
    const resultsTable = document.getElementById("resultsTable");
    const listSummary = document.getElementById("listSummary");
    const prevButton = document.getElementById("prevButton");
    const nextButton = document.getElementById("nextButton");
    const jumpPage = document.getElementById("jumpPage");
    const jumpButton = document.getElementById("jumpButton");
    const meta = document.getElementById("meta");
    const paginationContainer = document.getElementById("paginationContainer");
    const detailTitle = document.getElementById("detailTitle");
    const detailSubtitle = document.getElementById("detailSubtitle");
    const detailContent = document.getElementById("detailContent");
    const detailHeader = document.querySelector(".detail-panel .header");
    const eventFilterSelect = document.getElementById("eventFilterSelect");
    const viewListButton = document.getElementById("viewListButton");
    const viewTimelineButton = document.getElementById("viewTimelineButton");
    const historySummary = document.getElementById("historySummary");
    const queryFileStatus = document.getElementById("queryFileStatus");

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

    newQueryButton.addEventListener("click", () => resetSearch());
    searchButton.addEventListener("click", () => runSearch(1, null));
    prevButton.addEventListener("click", () => { if (state.pageNumber > 1) runSearch(state.pageNumber - 1, null); });
    nextButton.addEventListener("click", () => { if (state.moreRecords) runSearch(state.pageNumber + 1, state.pagingCookie); });
    jumpButton.addEventListener("click", () => {
        const targetPage = Number.parseInt(jumpPage.value, 10);
        if (!Number.isInteger(targetPage) || targetPage < 1) {
            listSummary.textContent = "Enter a valid page number (>= 1).";
            return;
        }

        if (targetPage === state.pageNumber) {
            return;
        }

        runSearch(targetPage, null);
    });
    closeButton.addEventListener("click", () => shutdown());
    eventFilterSelect.addEventListener("change", () => renderDetail());
    viewListButton.addEventListener("click", () => setViewMode("list"));
    viewTimelineButton.addEventListener("click", () => setViewMode("timeline"));
    DataverseToolsTemplateUi.registerBeforeUnloadShutdown("/api/shutdown");

    async function initializeMetadata() {
      setMetadataStatus("Metadata is still loading (intellisense partially available)...");
      try {
        const response = await fetch('/api/metadata', { method: 'GET' });
        const data = await response.json();
        if (!data.success) {
          setMetadataStatus("Metadata failed to load. Intellisense may be incomplete.");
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
        setMetadataStatus("");
      } catch {
        setMetadataStatus("Metadata failed to load. Intellisense may be incomplete.");
      }
    }

    function setMetadataStatus(value) {
      const status = document.getElementById("metadataStatus");
      if (!status) {
        return;
      }

      status.textContent = value || "";
    }

    function initializeQueryEditor() {
      const fallbackTextarea = document.getElementById('query');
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
            const completionPrefix = DataverseToolsTemplateHelpers.getCompletionTokenPrefix(currentLineText);
            const completionRange = new monaco.Range(
              position.lineNumber,
              Math.max(1, position.column - completionPrefix.length),
              position.lineNumber,
              position.column
            );

            const keywordSuggestions = [
              'FROM', 'SELECT', 'INNER JOIN', 'ON', 'AS', 'WHERE', 'ORDER BY', 'ASC', 'DESC', 'AND', 'OR', 'LIKE', 'NULL'
            ].map(keyword => ({
              label: keyword,
              kind: monaco.languages.CompletionItemKind.Keyword,
              insertText: keyword,
              range: completionRange
            }));

            const activeSources = DataverseToolsTemplateHelpers.getActiveSources(textUntilPosition);
            const sourceQualifier = DataverseToolsTemplateHelpers.detectSourceQualifier(textUntilPosition);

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
            const context = DataverseToolsTemplateHelpers.detectCompletionContext(textUntilPosition);

            let suggestions = keywordSuggestions;
            if (context === 'from' || context === 'join') {
              suggestions = [...tableSuggestions, ...keywordSuggestions];
            } else if (context === 'select' || context === 'where' || context === 'order' || context === 'on') {
              suggestions = [...fieldSuggestions, ...sourceSuggestions, ...keywordSuggestions, ...tableSuggestions];
            }

            return { suggestions };
          }
        });
      }, () => {
        fallbackTextarea.style.display = 'block';
      });
    }

    function initializeExampleQueries() {
      for (let index = 0; index < exampleQueries.length; index++) {
        const option = document.createElement("option");
        option.value = `${index}`;
        option.textContent = exampleQueries[index].name;
        exampleQuerySelect.appendChild(option);
      }

      insertExampleButton.disabled = true;
      exampleQuerySelect.addEventListener("change", () => {
        insertExampleButton.disabled = !exampleQuerySelect.value;
      });

      insertExampleButton.addEventListener("click", () => {
        const index = Number.parseInt(exampleQuerySelect.value, 10);
        if (!Number.isInteger(index) || index < 0 || index >= exampleQueries.length) {
          return;
        }

        setQueryText(exampleQueries[index].query);
      });
    }

    function initializeQueryFileActions() {
      saveQueryButton.addEventListener("click", async () => {
        setQueryFileStatus("");
        const query = getQueryText().trim();
        if (!query) {
          setQueryFileStatus("Query is empty.");
          return;
        }

        try {
          const fileName = `audit-history-${new Date().toISOString().slice(0, 19).replace(/[:T]/g, "-")}.sql`;
          if (window.showSaveFilePicker) {
            const handle = await window.showSaveFilePicker({
              suggestedName: fileName,
              types: [{
                description: "SQL query file",
                accept: { "text/plain": [".sql", ".txt"] }
              }]
            });

            const writable = await handle.createWritable();
            await writable.write(query);
            await writable.close();
            setQueryFileStatus(`Saved query file '${handle.name || fileName}'.`);
            return;
          }

          const blob = new Blob([query], { type: "text/plain;charset=utf-8;" });
          const url = URL.createObjectURL(blob);
          const link = document.createElement("a");
          link.href = url;
          link.download = fileName;
          document.body.appendChild(link);
          link.click();
          document.body.removeChild(link);
          URL.revokeObjectURL(url);
          setQueryFileStatus(`Saved query file '${fileName}'.`);
        } catch (error) {
          if (error && error.name === "AbortError") {
            return;
          }

          setQueryFileStatus(`Unable to save query file: ${error?.message || "unknown error"}`);
        }
      });

      openQueryButton.addEventListener("click", async () => {
        setQueryFileStatus("");
        try {
          if (window.showOpenFilePicker) {
            const handles = await window.showOpenFilePicker({
              multiple: false,
              types: [{
                description: "SQL query file",
                accept: { "text/plain": [".sql", ".txt"] }
              }]
            });

            if (!handles || handles.length === 0) {
              return;
            }

            const file = await handles[0].getFile();
            setQueryText((await file.text()) || "");
            setQueryFileStatus(`Opened query file '${file.name}'.`);
            return;
          }

          openQueryFileInput.value = "";
          openQueryFileInput.click();
        } catch (error) {
          if (error && error.name === "AbortError") {
            return;
          }

          setQueryFileStatus(`Unable to open query file: ${error?.message || "unknown error"}`);
        }
      });

      openQueryFileInput.addEventListener("change", async () => {
        const selected = openQueryFileInput.files && openQueryFileInput.files.length > 0
          ? openQueryFileInput.files[0]
          : null;

        if (!selected) {
          return;
        }

        try {
          setQueryText((await selected.text()) || "");
          setQueryFileStatus(`Opened query file '${selected.name}'.`);
        } catch (error) {
          setQueryFileStatus(`Unable to read query file: ${error?.message || "unknown error"}`);
        }
      });
    }

    function buildFieldSuggestions(activeSources, sourceQualifier, completionRange) {
      if (typeof monaco === 'undefined') {
        return [];
      }

      const includeUnqualified = DataverseToolsTemplateHelpers.shouldIncludeUnqualifiedFieldSuggestions(sourceQualifier);
      const seen = new Set();
      const suggestions = [];

      activeSources
        .filter(source => !sourceQualifier || source.name === sourceQualifier)
        .forEach(source => {
          const fields = Array.from(state.knownFieldsByTable[source.table] || [])
            .filter(field => !(source.table === "audit" && field.toLowerCase() === "changedata"));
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

    function getQueryText() {
      if (monacoEditor) {
        return monacoEditor.getValue();
      }

      return document.getElementById('query').value;
    }

    function setQueryText(value) {
      if (monacoEditor) {
        monacoEditor.setValue(value || "");
        return;
      }

      document.getElementById("query").value = value || "";
    }

    function setQueryFileStatus(value) {
      queryFileStatus.textContent = value || "";
    }

    function resetSearch() {
        state.rows = [];
        state.pageNumber = 1;
        state.pagingCookie = null;
        state.moreRecords = false;
        state.isAuditTarget = false;
        state.selectedRecordId = null;
        state.selectedEntityLogicalName = null;
        state.historyRows = [];
      state.historyMoreRecords = false;
      state.selectedTimelineAuditId = null;
      state.sortColumn = null;
        state.sortDirection = "asc";
        updateDetailPanelMode();
        setQueryText("");
      eventFilterSelect.value = "";
      detailContent.innerHTML = "";
      renderResultsTable();
      bindEventFilter();
      renderDetail();
      listSummary.textContent = "Click Search to load results.";
      meta.textContent = "";
      prevButton.disabled = true;
      nextButton.disabled = true;
      jumpButton.disabled = true;
      paginationContainer.style.display = "none";
      jumpPage.value = "";
      setQueryFileStatus("");
    }

    async function runSearch(pageNumber, pagingCookie) {
        state.queryText = (getQueryText() || "").trim() || defaultQuery;
        state.isAuditTarget = getTargetTable(state.queryText) === "audit";
        updateDetailPanelMode();
        setQueryFileStatus("");
        listSummary.textContent = "Searching...";

        const request = { queryText: state.queryText, pageNumber, pageSize: state.pageSize, pagingCookie };
        const response = await fetch("/api/search", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(request)
        });

        const payload = await response.json();
        if (!payload.success) {
            state.rows = [];
            state.selectedRecordId = null;
            state.selectedEntityLogicalName = null;
            state.historyRows = [];
            state.selectedTimelineAuditId = null;
            state.sortColumn = null;
            state.sortDirection = "asc";
            renderResultsTable();
            bindEventFilter();
            renderDetail();
            listSummary.textContent = payload.error || "Search failed.";
            meta.textContent = "";
            prevButton.disabled = pageNumber <= 1;
            nextButton.disabled = true;
            jumpButton.disabled = true;
            paginationContainer.style.display = "none";
            return;
        }

        state.rows = payload.data.rows || [];
        state.pageNumber = payload.data.pageNumber || pageNumber;
        state.pagingCookie = payload.data.nextPagingCookie || null;
        state.moreRecords = !!payload.data.moreRecords;

        const firstRow = state.rows[0] || null;
        state.selectedRecordId = firstRow ? firstRow.recordId : null;
        state.selectedEntityLogicalName = firstRow ? firstRow.entityLogicalName : null;
        state.selectedTimelineAuditId = null;
        state.sortColumn = null;
        state.sortDirection = "asc";

        if (!state.isAuditTarget) {
            await loadSelectedHistory();
        } else {
            state.historyRows = [];
            state.historyMoreRecords = false;
        }
        renderResultsTable();
        bindEventFilter();
        await renderDetail();

        listSummary.textContent = `${state.rows.length} row(s)`;
        meta.textContent = `Current page: ${state.pageNumber} | Rows on page: ${state.rows.length} | More records: ${state.moreRecords ? "yes" : "no"}`;
        prevButton.disabled = state.pageNumber <= 1;
        nextButton.disabled = !state.moreRecords;
        jumpButton.disabled = false;
        paginationContainer.style.display = state.rows.length > 0 ? "block" : "none";
    }

    function renderResultsTable() {
        resultsTable.innerHTML = "";
        if (state.rows.length === 0) {
            const tbody = document.createElement("tbody");
            const tr = document.createElement("tr");
            const td = document.createElement("td");
            td.textContent = "No rows in this page.";
            td.colSpan = 1;
            tr.appendChild(td);
            tbody.appendChild(tr);
            resultsTable.appendChild(tbody);
            paginationContainer.style.display = "none";
            return;
        }

        const columns = getResultColumns(state.rows);
        const sortedRows = getSortedRows(state.rows);

        const thead = document.createElement("thead");
        const headerRow = document.createElement("tr");
        for (const column of columns) {
            const th = document.createElement("th");
            const isActiveSort = state.sortColumn === column;
            const sortIndicator = isActiveSort ? (state.sortDirection === "asc" ? " ▲" : " ▼") : "";
            th.textContent = `${column}${sortIndicator}`;
            th.addEventListener("click", () => {
                if (state.sortColumn === column) {
                    state.sortDirection = state.sortDirection === "asc" ? "desc" : "asc";
                } else {
                    state.sortColumn = column;
                    state.sortDirection = "asc";
                }

                renderResultsTable();
            });
            headerRow.appendChild(th);
        }
        thead.appendChild(headerRow);
        resultsTable.appendChild(thead);

        const tbody = document.createElement("tbody");
        for (const row of sortedRows) {
            const tr = document.createElement("tr");
            if (state.selectedRecordId === row.recordId) {
                tr.classList.add("selected");
            }

            for (const column of columns) {
                const td = document.createElement("td");
                td.textContent = (row.values || {})[column] || "";
                tr.appendChild(td);
            }

            tr.addEventListener("click", async () => {
                state.selectedRecordId = row.recordId;
                state.selectedEntityLogicalName = row.entityLogicalName || null;
                state.selectedTimelineAuditId = null;
                if (!state.isAuditTarget) {
                    await loadSelectedHistory();
                }
                renderResultsTable();
                bindEventFilter();
                await renderDetail();
            });

            tbody.appendChild(tr);
        }

        resultsTable.appendChild(tbody);
    }

    function bindEventFilter() {
        if (state.isAuditTarget || !state.selectedRecordId) {
            eventFilterSelect.innerHTML = "<option value=''>Event: All</option>";
            eventFilterSelect.disabled = true;
            viewListButton.disabled = true;
            viewTimelineButton.disabled = true;
            historySummary.textContent = "";
            updateViewToggleUi();
            return;
        }

        const events = Array.from(new Set(state.historyRows.map(r => r.operationLabel || "Unknown"))).sort((a, b) => a.localeCompare(b));
        const current = eventFilterSelect.value;
        eventFilterSelect.innerHTML = "";

        const allOption = document.createElement("option");
        allOption.value = "";
        allOption.textContent = "Event: All";
        eventFilterSelect.appendChild(allOption);

        for (const name of events) {
            const option = document.createElement("option");
            option.value = name;
            option.textContent = `Event: ${name}`;
            eventFilterSelect.appendChild(option);
        }

        if (events.includes(current)) {
            eventFilterSelect.value = current;
        }

        eventFilterSelect.disabled = false;
        viewListButton.disabled = false;
        viewTimelineButton.disabled = false;
        updateViewToggleUi();
        historySummary.textContent = `${state.historyRows.length} audits` + (state.historyMoreRecords ? " (latest 500 shown)" : "");
    }

    async function renderDetail() {
        if (!state.selectedRecordId) {
            detailTitle.textContent = "Select a result row";
            detailSubtitle.textContent = "Pick a result row to view audits.";
            detailContent.innerHTML = "";
            return;
        }

        if (state.isAuditTarget) {
            await renderAuditTargetDetail();
            return;
        }

        const recordUrl = getRecordUrl(state.selectedEntityLogicalName, state.selectedRecordId);
        if (recordUrl) {
            detailTitle.innerHTML = `${escapeHtml(state.selectedEntityLogicalName || "Entity")} | <a href="${escapeAttribute(recordUrl)}" target="_blank" rel="noopener">${escapeHtml(state.selectedRecordId)}</a>`;
        } else {
            detailTitle.textContent = `${state.selectedEntityLogicalName || "Entity"} | ${state.selectedRecordId}`;
        }
        detailSubtitle.textContent = "Record audit history";

        const eventFilter = eventFilterSelect.value || "";
        const rows = eventFilter
            ? state.historyRows.filter(r => (r.operationLabel || "Unknown") === eventFilter)
            : state.historyRows;

        if (rows.length === 0) {
            detailContent.innerHTML = "<div class='muted'>No audits for this selection/filter.</div>";
            return;
        }

        if (state.viewMode === "timeline") {
            await renderTimeline(rows);
            return;
        }

        await renderListView(rows);
    }

    async function renderAuditTargetDetail() {
        detailTitle.textContent = `Audit | ${state.selectedRecordId}`;
        detailSubtitle.textContent = "Audit row details";

        if (!isGuid(state.selectedRecordId)) {
            detailContent.innerHTML = "<div class='muted'>Selected row is not a valid audit id.</div>";
            return;
        }

        const selectedRow = state.rows.find(row => row.recordId === state.selectedRecordId) || null;
        const detail = await ensureDetail(state.selectedRecordId);
        const auditRow = await ensureAuditRow(state.selectedRecordId);
        const rows = auditRow && auditRow.values
          ? Object.entries(auditRow.values || {})
          : selectedRow ? Object.entries(selectedRow.values || {}) : [];
        const summaryTable = rows.length === 0
            ? "<div class='muted'>No selected columns to display for this row.</div>"
            : `<table><thead><tr><th>Column</th><th>Value</th></tr></thead><tbody>${rows.map(entry => `<tr><td>${escapeHtml(entry[0])}</td><td>${escapeHtml(entry[1] ?? "")}</td></tr>`).join("")}</tbody></table>`;

        detailContent.innerHTML = `<div class='detail-card'>
            <div class='audit-item-title-row'><strong>Selected Audit Row</strong><div class='audit-item-title-actions'>${buildRestoreButtonHtml(auditRow)}</div></div>
            <div class='meta'>Audit Id: ${escapeHtml(state.selectedRecordId)}</div>
            ${summaryTable}
            ${renderDetailCard(detail)}
        </div>`;

        const restoreButton = detailContent.querySelector(".restore-audit-button");
        if (restoreButton && auditRow) {
            restoreButton.addEventListener("click", () => restoreDeletedRecord(auditRow, restoreButton));
        }
    }

    async function loadSelectedHistory() {
        state.historyRows = [];
        state.historyMoreRecords = false;
        detailContent.innerHTML = "";

        if (!state.selectedRecordId || !isGuid(state.selectedRecordId)) {
            return;
        }

        const query = new URLSearchParams({ recordId: state.selectedRecordId });
        if (state.selectedEntityLogicalName) {
            query.set("entityLogicalName", state.selectedEntityLogicalName);
        }

        const response = await fetch(`/api/history?${query.toString()}`);
        const payload = await response.json();
        if (!payload.success) {
            detailContent.innerHTML = `<div class='muted'>${escapeHtml(payload.error || "Failed to load history.")}</div>`;
            return;
        }

        state.historyRows = payload.data.rows || [];
        state.historyMoreRecords = !!payload.data.moreRecords;
    if (!state.selectedTimelineAuditId || !state.historyRows.some(row => row.auditId === state.selectedTimelineAuditId)) {
      state.selectedTimelineAuditId = getBeginningTimelineAuditId(state.historyRows);
        }
    }

  function getBeginningTimelineAuditId(rows) {
    if (!rows || rows.length === 0) {
      return null;
    }

    const orderedRows = [...rows].sort((left, right) => {
      const leftTime = Date.parse(left.createdOnUtc || "");
      const rightTime = Date.parse(right.createdOnUtc || "");
      const safeLeft = Number.isNaN(leftTime) ? 0 : leftTime;
      const safeRight = Number.isNaN(rightTime) ? 0 : rightTime;
      return safeLeft - safeRight;
    });

    return orderedRows[0].auditId;
  }

    async function renderListView(rows) {
        const container = document.createElement("div");
        container.className = "audit-list";

        const entries = await Promise.all(rows.map(async row => ({ row, detail: await ensureDetail(row.auditId) })));
        for (const entry of entries) {
            const item = document.createElement("div");
            item.className = "audit-item";
            item.innerHTML = `<div class='audit-item-title-row'><strong>${escapeHtml(entry.row.operationLabel || "Unknown")}</strong><div class='audit-item-title-actions'><span class='audit-item-summary'>${escapeHtml(getChangeSummaryText(entry.row, entry.detail))}</span>${buildRestoreButtonHtml(entry.row)}</div></div>
                              <div class='meta'>${escapeHtml(formatDateSecond(entry.row.createdOnUtc))} | ${escapeHtml(entry.row.userName || "Unknown user")}</div>
                              ${renderDetailCard(entry.detail)}`;
            const restoreButton = item.querySelector(".restore-audit-button");
            if (restoreButton) {
                restoreButton.addEventListener("click", () => restoreDeletedRecord(entry.row, restoreButton));
            }
            container.appendChild(item);
        }

        detailContent.innerHTML = "";
        detailContent.appendChild(container);
    }

    async function renderTimeline(rows) {
        const orderedRows = [...rows].sort((left, right) => {
            const leftTime = Date.parse(left.createdOnUtc || "");
            const rightTime = Date.parse(right.createdOnUtc || "");
            const safeLeft = Number.isNaN(leftTime) ? 0 : leftTime;
            const safeRight = Number.isNaN(rightTime) ? 0 : rightTime;
            return safeLeft - safeRight;
        });

        if (!state.selectedTimelineAuditId || !orderedRows.some(r => r.auditId === state.selectedTimelineAuditId)) {
            state.selectedTimelineAuditId = orderedRows[0].auditId;
        }

        const legend = document.createElement("div");
        legend.className = "timeline-legend";
        for (const icon of getTimelineLegendItems(orderedRows)) {
            const item = document.createElement("span");
            item.className = "legend-item";
            item.innerHTML = `<span class='event-icon ${icon.cssClass}'>${escapeHtml(icon.symbol)}</span><span>${escapeHtml(icon.label)}</span>`;
            legend.appendChild(item);
        }

        const canvas = document.createElement("div");
        canvas.className = "timeline-canvas";
        const lines = document.createElementNS("http://www.w3.org/2000/svg", "svg");
        lines.classList.add("timeline-lines");
        const grid = document.createElement("div");
        grid.className = "timeline-grid";
        const columnCount = getTimelineColumnCount();
        grid.style.setProperty("--timeline-cols", `${columnCount}`);

        for (let index = 0; index < orderedRows.length; index++) {
            const row = orderedRows[index];
            const node = document.createElement("div");
            node.className = "timeline-node" + (state.selectedTimelineAuditId === row.auditId ? " active" : "");
            const icon = getEventIcon(row.operationLabel || "");
            const position = getSnakePosition(index, columnCount);
            node.style.gridColumn = `${position.column + 1}`;
            node.style.gridRow = `${position.row + 1}`;
            node.innerHTML = `<span class='event-icon ${icon.cssClass}' title='${escapeHtml(icon.label)}'>${escapeHtml(icon.symbol)}</span>
                              <span class='event-date'>${escapeHtml(formatDateSecond(row.createdOnUtc))}</span>`;
            node.dataset.auditId = row.auditId;
            node.dataset.timelineIndex = `${index}`;
            node.addEventListener("click", async () => {
                state.selectedTimelineAuditId = row.auditId;
                await renderTimeline(orderedRows);
            });
            grid.appendChild(node);
        }

        const selected = orderedRows.find(r => r.auditId === state.selectedTimelineAuditId) || orderedRows[0];
        const detail = await ensureDetail(selected.auditId);
        const detailCard = document.createElement("div");
        detailCard.className = "detail-card";
        detailCard.innerHTML = `<div class='audit-item-title-row'><strong>${escapeHtml(selected.operationLabel || "Unknown")}</strong><div class='audit-item-title-actions'><span class='audit-item-summary'>${escapeHtml(getChangeSummaryText(selected, detail))}</span>${buildRestoreButtonHtml(selected)}</div></div>
                                <div class='meta'>${escapeHtml(formatDateSecond(selected.createdOnUtc))} | ${escapeHtml(selected.userName || "Unknown user")}</div>
                                ${renderDetailCard(detail)}`;
        const restoreButton = detailCard.querySelector(".restore-audit-button");
        if (restoreButton) {
            restoreButton.addEventListener("click", () => restoreDeletedRecord(selected, restoreButton));
        }

        canvas.appendChild(lines);
        canvas.appendChild(grid);

        detailContent.innerHTML = "";
        detailContent.appendChild(legend);
        detailContent.appendChild(canvas);
        detailContent.appendChild(detailCard);

        requestAnimationFrame(() => drawTimelineConnections(canvas, grid, lines));
    }

    function drawTimelineConnections(canvas, grid, svg) {
        while (svg.firstChild) {
            svg.removeChild(svg.firstChild);
        }

        const nodes = Array.from(grid.querySelectorAll(".timeline-node"));
        if (nodes.length < 2) {
            return;
        }

        const canvasRect = canvas.getBoundingClientRect();
        svg.setAttribute("viewBox", `0 0 ${Math.max(1, Math.round(canvasRect.width))} ${Math.max(1, Math.round(canvasRect.height))}`);

        for (let index = 0; index < nodes.length - 1; index++) {
            const fromRect = nodes[index].getBoundingClientRect();
            const toRect = nodes[index + 1].getBoundingClientRect();
            const x1 = (fromRect.left - canvasRect.left) + (fromRect.width / 2);
            const y1 = (fromRect.top - canvasRect.top) + (fromRect.height / 2);
            const x2 = (toRect.left - canvasRect.left) + (toRect.width / 2);
            const y2 = (toRect.top - canvasRect.top) + (toRect.height / 2);
            const fromIndex = parseInt(nodes[index].dataset.timelineIndex || "0", 10);
            const toIndex = parseInt(nodes[index + 1].dataset.timelineIndex || "0", 10);
            const fromRow = Math.floor(fromIndex / getTimelineColumnCount());
            const toRow = Math.floor(toIndex / getTimelineColumnCount());

            const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
            if (fromRow === toRow) {
                path.setAttribute("d", `M ${x1} ${y1} L ${x2} ${y2}`);
            } else {
                const side = x1 >= (canvasRect.width / 2) ? 1 : -1;
                const bend = 22 * side;
                path.setAttribute("d", `M ${x1} ${y1} C ${x1 + bend} ${y1} ${x2 + bend} ${y2} ${x2} ${y2}`);
            }

            svg.appendChild(path);
        }
    }

    function getSnakePosition(index, columns) {
        const row = Math.floor(index / columns);
        const columnOffset = index % columns;
        const column = row % 2 === 0 ? columnOffset : (columns - columnOffset - 1);
        return { row, column };
    }

    function getTimelineColumnCount() {
        if (window.matchMedia("(max-width: 720px)").matches) {
            return 2;
        }

        if (window.matchMedia("(max-width: 1024px)").matches) {
            return 3;
        }

        return 4;
    }

    function getTimelineLegendItems(rows) {
        const map = new Map();
        for (const row of rows) {
            const icon = getEventIcon(row.operationLabel || "");
            if (!map.has(icon.cssClass)) {
                map.set(icon.cssClass, icon);
            }
        }

        return map.size > 0 ? Array.from(map.values()) : [getEventIcon("")];
    }

    async function ensureDetail(auditId) {
        if (state.detailById.has(auditId)) {
            return state.detailById.get(auditId);
        }

        const response = await fetch(`/api/detail?auditId=${encodeURIComponent(auditId)}`);
        const payload = await response.json();
        const detail = payload.success
            ? payload.data
            : { summary: payload.error || "Failed to load detail.", changes: [] };

        state.detailById.set(auditId, detail);
        return detail;
    }

    async function ensureAuditRow(auditId) {
        const response = await fetch(`/api/audit-row?auditId=${encodeURIComponent(auditId)}`);
        const payload = await response.json();
        if (!payload || !payload.success || !payload.data) {
            return null;
        }

        return payload.data;
    }

    function renderDetailCard(detail) {
        if (!detail || !detail.changes || detail.changes.length === 0) {
            return `<div class='muted' style='margin-top:8px;'>${escapeHtml(detail ? detail.summary : "No details available.")}</div>`;
        }

        const rows = detail.changes
            .map(change => `<tr><td>${escapeHtml(change.attributeLogicalName)}</td><td>${escapeHtml(change.oldValue)}</td><td>${escapeHtml(change.newValue)}</td></tr>`)
            .join("");

        return `<details open style='margin-top:8px;'><summary>Changed fields (${detail.changes.length})</summary>
                    <table><thead><tr><th>Field</th><th>Old</th><th>New</th></tr></thead><tbody>${rows}</tbody></table>
                </details>`;
    }

    function getChangeSummaryText(row, detail) {
        const changeCount = detail && Array.isArray(detail.changes) ? detail.changes.length : 0;
        if (changeCount > 0) {
            return `${changeCount} field${changeCount === 1 ? "" : "s"} changed`;
        }

        const fallback = (row && row.summary) || (detail && detail.summary) || "";
        return fallback || "No field changes";
    }

    function isDeleteAction(row) {
        if (!row) {
            return false;
        }

        if (row.actionCode === 3) {
            return true;
        }

        const label = (row.actionLabel || "").toLowerCase();
        return label.includes("delete");
    }

    function canRestoreAuditRow(row) {
        return state.isAuditTarget
            && isDeleteAction(row)
            && !!row
            && !!row.entityLogicalName
            && isGuid(row.recordId);
    }

    function buildRestoreButtonHtml(row) {
        if (!canRestoreAuditRow(row)) {
            return "";
        }

        return "<button type='button' class='restore-audit-button'>Restore</button>";
    }

    async function restoreDeletedRecord(row, button) {
        if (!canRestoreAuditRow(row)) {
            alert("This audit row cannot be restored.");
            return;
        }

        const prompt = `Restore deleted record ${row.recordId} (${row.entityLogicalName})?`;
        if (!window.confirm(prompt)) {
            return;
        }

        const targetButton = button || null;
        if (targetButton) {
            targetButton.disabled = true;
        }

        try {
            const response = await fetch("/api/restore", {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({
                    entityLogicalName: row.entityLogicalName,
                    recordId: row.recordId,
                    auditId: row.auditId || null,
                    allowCreateFallback: false
                })
            });

            const payload = await response.json();
            if (!payload.success && payload.requiresConfirmation) {
                const confirmCreate = window.confirm(payload.confirmationMessage || "Recycle Bin restore is unavailable. Create a new record from audit details?");
                if (!confirmCreate) {
                    return;
                }

                const fallbackResponse = await fetch("/api/restore", {
                    method: "POST",
                    headers: { "Content-Type": "application/json" },
                    body: JSON.stringify({
                        entityLogicalName: row.entityLogicalName,
                        recordId: row.recordId,
                        auditId: row.auditId || null,
                        allowCreateFallback: true
                    })
                });

                const fallbackPayload = await fallbackResponse.json();
                if (!fallbackPayload.success) {
                    throw new Error(fallbackPayload.error || "Fallback create failed.");
                }

                const createdEntity = fallbackPayload.data?.entityLogicalName || row.entityLogicalName;
                const createdRecordId = fallbackPayload.data?.recordId || row.recordId;
                const createdUrl = getRecordUrl(createdEntity, createdRecordId);
                alert(`New record created: ${createdRecordId}`);
                if (createdUrl) {
                    window.open(createdUrl, "_blank", "noopener");
                }
                return;
            }

            if (!payload.success) {
                throw new Error(payload.error || "Restore failed.");
            }

            alert(`Record restored: ${row.recordId}`);
            const restoredEntity = payload.data?.entityLogicalName || row.entityLogicalName;
            const restoredRecordId = payload.data?.recordId || row.recordId;
            const restoredUrl = getRecordUrl(restoredEntity, restoredRecordId);
            if (restoredUrl) {
                window.open(restoredUrl, "_blank", "noopener");
            }
        } catch (error) {
            alert(`Unable to restore record: ${error?.message || "unknown error"}`);
        } finally {
            if (targetButton) {
                targetButton.disabled = false;
            }
        }
    }

    function getEventIcon(operationLabel) {
        const text = (operationLabel || "").toLowerCase();
        if (text.includes("create")) {
            return { symbol: "+", cssClass: "event-create", label: "Create" };
        }

        if (text.includes("update") || text.includes("write")) {
            return { symbol: "~", cssClass: "event-update", label: "Update" };
        }

        if (text.includes("delete")) {
            return { symbol: "x", cssClass: "event-delete", label: "Delete" };
        }

        if (text.includes("access") || text.includes("read")) {
            return { symbol: "o", cssClass: "event-access", label: "Access" };
        }

        if (text.includes("assign")) {
            return { symbol: "->", cssClass: "event-assign", label: "Assign" };
        }

        return { symbol: "*", cssClass: "event-generic", label: "Event" };
    }

    function formatDateSecond(value) {
        if (!value) {
            return "";
        }

        const date = new Date(value);
        if (Number.isNaN(date.getTime())) {
            return String(value);
        }

        const pad = n => `${n}`.padStart(2, "0");
        return `${date.getUTCFullYear()}-${pad(date.getUTCMonth() + 1)}-${pad(date.getUTCDate())} ${pad(date.getUTCHours())}:${pad(date.getUTCMinutes())}:${pad(date.getUTCSeconds())} UTC`;
    }

    function isGuid(value) {
        return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value || "");
    }

    function getResultColumns(rows) {
        if (!rows || rows.length === 0) {
            return [];
        }

        return Object.keys(rows[0].values || {});
    }

    function getSortedRows(rows) {
        if (!rows || rows.length === 0) {
            return [];
        }

        if (!state.sortColumn) {
            return rows;
        }

        const directionMultiplier = state.sortDirection === "desc" ? -1 : 1;
        return [...rows].sort((a, b) => {
            const left = ((a.values || {})[state.sortColumn] ?? "").toString();
            const right = ((b.values || {})[state.sortColumn] ?? "").toString();
            return left.localeCompare(right, undefined, { numeric: true, sensitivity: "base" }) * directionMultiplier;
        });
    }

    function setViewMode(mode) {
        if (mode !== "list" && mode !== "timeline") {
            return;
        }

        const changed = state.viewMode !== mode;
        state.viewMode = mode;
        if (changed && mode === "timeline") {
            state.selectedTimelineAuditId = null;
        }
        updateViewToggleUi();
        renderDetail();
    }

    function getTargetTable(queryText) {
        const sources = DataverseToolsTemplateHelpers.getActiveSources(queryText || "");
        if (!sources || sources.length === 0 || !sources[0].table) {
            return "";
        }

        return sources[0].table.toLowerCase();
    }

    function updateViewToggleUi() {
        viewListButton.classList.toggle("active", state.viewMode === "list");
        viewTimelineButton.classList.toggle("active", state.viewMode === "timeline");
    }

    function updateDetailPanelMode() {
        if (!detailHeader) {
            return;
        }

        detailHeader.style.display = state.isAuditTarget ? "none" : "";
    }

    function getRecordUrl(entityLogicalName, recordId) {
        const normalizedId = normalizeGuid(recordId);
        if (!environmentUrl || !entityLogicalName || !normalizedId) {
            return "";
        }

        const baseUrl = environmentUrl.endsWith("/") ? environmentUrl.slice(0, -1) : environmentUrl;
        return `${baseUrl}/main.aspx?etn=${encodeURIComponent(entityLogicalName)}&pagetype=entityrecord&id=${encodeURIComponent(normalizedId)}`;
    }

    function normalizeGuid(value) {
        if (!value) {
            return "";
        }

        const text = String(value).trim().replace(/^{|}$/g, "");
        return isGuid(text) ? text : "";
    }

    function escapeHtml(value) {
        return DataverseToolsTemplateHelpers.escapeHtml((value ?? "").toString());
    }

    function escapeAttribute(value) {
        return String(value || "")
            .replaceAll("&", "&amp;")
            .replaceAll("\"", "&quot;")
            .replaceAll("<", "&lt;")
            .replaceAll(">", "&gt;");
    }

    async function shutdown() {
        await DataverseToolsTemplateUi.shutdownAndClose("/api/shutdown");
    }
