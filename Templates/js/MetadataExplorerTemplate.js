const state = {
        solutions: [],
        selectedSolution: "",
        tables: [],
        filteredTables: [],
        selectedLogicalName: null
    };

    const solutionSelect = document.getElementById("solutionSelect");
    const searchInput = document.getElementById("searchInput");
    const focusSelect = document.getElementById("focusSelect");
    const refreshButton = document.getElementById("refreshButton");
    const closeButton = document.getElementById("closeButton");
    const tableList = document.getElementById("tableList");
    const listSummary = document.getElementById("listSummary");
    const detailTitle = document.getElementById("detailTitle");
    const detailSubtitle = document.getElementById("detailSubtitle");
    const detailContent = document.getElementById("detailContent");
    const detailPowerAppsLink = document.getElementById("detailPowerAppsLink");
    const queryCollapseButton = document.getElementById("queryCollapseButton");
    const querySection = document.getElementById("querySection");

    solutionSelect.addEventListener("change", () => {
        const selected = solutionSelect.value || "";
        state.selectedSolution = selected;
        if (!selected) {
            state.tables = [];
            state.filteredTables = [];
            state.selectedLogicalName = null;
            searchInput.value = "";
            setSearchEnabled(false);
            listSummary.textContent = "Select a solution to load tables.";
            renderTableList();
            renderDetail();
            return;
        }

        loadMetadata(selected);
    });
    refreshButton.addEventListener("click", () => {
        if (state.selectedSolution) {
            loadMetadata(state.selectedSolution);
        }
    });
    closeButton.addEventListener("click", () => shutdown());
    DataverseToolsTemplateUi.registerBeforeUnloadShutdown("/api/shutdown");
    searchInput.addEventListener("input", () => applyFilters());
    focusSelect.addEventListener("change", () => applyFilters());
    DataverseToolsQueryCollapse.initialize(queryCollapseButton, querySection, { expandedDisplay: "grid" });

    function compileSearchQuery(rawQuery) {
        return DataverseToolsTemplateHelpers.compileSearchQuery(rawQuery);
    }

    function matchesQuery(targets, compiledQuery) {
        return DataverseToolsTemplateHelpers.matchesQuery(targets, compiledQuery);
    }

    function getPositivePatterns(compiledQuery) {
        return DataverseToolsTemplateHelpers.getPositivePatterns(compiledQuery);
    }

    function highlightText(value, patterns) {
        return DataverseToolsTemplateHelpers.highlightText(value, patterns);
    }

    function getTableTargets(table) {
        return [
            table.logicalName,
            table.displayName,
            table.schemaName,
            table.displayCollectionName,
            table.description
        ];
    }

    function getColumnTargets(column) {
        return [
            column.logicalName,
            column.displayName,
            column.schemaName,
            column.description,
            column.attributeType
        ];
    }

    function matchTable(table, compiledQuery) {
        return matchesQuery(getTableTargets(table), compiledQuery);
    }

    function getColumnMatches(table, compiledQuery) {
        if (!compiledQuery || compiledQuery.clauses.length === 0) {
            return table.columns;
        }

        return table.columns.filter(column => {
            return matchesQuery(getColumnTargets(column), compiledQuery);
        });
    }

    function applyFilters() {
        const rawQuery = searchInput.value || "";
        const compiledQuery = compileSearchQuery(rawQuery);
        const hasQuery = compiledQuery.clauses.length > 0;
        const focus = focusSelect.value;

        state.filteredTables = state.tables
            .map(table => {
                const tableMatched = matchTable(table, compiledQuery);
                const columnMatches = getColumnMatches(table, compiledQuery);

                if (!hasQuery) {
                    return { table, tableMatched: true, columnMatches };
                }

                if (focus === "tables" && tableMatched) {
                    return { table, tableMatched, columnMatches: table.columns };
                }

                if (focus === "columns" && columnMatches.length > 0) {
                    return { table, tableMatched, columnMatches };
                }

                if (focus === "all" && (tableMatched || columnMatches.length > 0)) {
                    return { table, tableMatched, columnMatches };
                }

                return null;
            })
            .filter(item => item !== null);

        if (!state.filteredTables.some(item => item.table.logicalName === state.selectedLogicalName)) {
            state.selectedLogicalName = state.filteredTables.length > 0
                ? state.filteredTables[0].table.logicalName
                : null;
        }

        renderTableList();
        renderDetail();
    }

    function renderTableList() {
        const compiledQuery = compileSearchQuery(searchInput.value || "");
        const highlightPatterns = getPositivePatterns(compiledQuery);
        tableList.innerHTML = "";
        const totalColumns = state.filteredTables.reduce((sum, item) => sum + item.columnMatches.length, 0);
        listSummary.textContent = `${state.filteredTables.length} table(s), ${totalColumns} column match(es)`;

        if (state.filteredTables.length === 0) {
            const li = document.createElement("li");
            li.className = "list-item";
            if (!state.selectedSolution) {
                li.innerHTML = "<span>Select a solution to view tables.</span>";
            } else {
                li.innerHTML = "<span class='warn'>No tables matched your search.</span>";
            }
            tableList.appendChild(li);
            return;
        }

        for (const item of state.filteredTables) {
            const li = document.createElement("li");
            li.className = "list-item" + (item.table.logicalName === state.selectedLogicalName ? " active" : "");
            li.addEventListener("click", () => {
                state.selectedLogicalName = item.table.logicalName;
                renderTableList();
                renderDetail();
            });

            const title = document.createElement("div");
            title.className = "table-name";
            const display = item.table.displayName ? `${item.table.displayName} (${item.table.logicalName})` : item.table.logicalName;
            title.innerHTML = `<span>${highlightText(display, highlightPatterns)}</span><span class="badge">${item.columnMatches.length} column(s)</span>`;

            const meta = document.createElement("div");
            meta.className = "table-meta";
            meta.innerHTML = item.table.schemaName
                ? `Schema: ${highlightText(item.table.schemaName, highlightPatterns)}`
                : "Schema name unavailable";

            li.appendChild(title);
            li.appendChild(meta);
            tableList.appendChild(li);
        }
    }

    function renderDetail() {
        const compiledQuery = compileSearchQuery(searchInput.value || "");
        const highlightPatterns = getPositivePatterns(compiledQuery);
        detailContent.innerHTML = "";

        const selected = state.filteredTables.find(item => item.table.logicalName === state.selectedLogicalName);
        if (!selected) {
            detailTitle.textContent = "No table selected";
            detailSubtitle.textContent = "Select a table from the list.";
            detailPowerAppsLink.style.display = "none";
            return;
        }

        const table = selected.table;
        detailTitle.textContent = table.displayName
            ? `${table.displayName} (${table.logicalName})`
            : table.logicalName;
        detailSubtitle.textContent = table.description || "No table description.";
        if (table.powerAppsUrl) {
            detailPowerAppsLink.href = table.powerAppsUrl;
            detailPowerAppsLink.style.display = "inline";
        } else {
            detailPowerAppsLink.style.display = "none";
        }

        const summary = document.createElement("div");
        summary.className = "summary-grid";
        summary.appendChild(summaryItem("Logical Name", table.logicalName));
        summary.appendChild(summaryItem("Schema Name", table.schemaName || "N/A"));
        summary.appendChild(summaryItem("Collection Name", table.displayCollectionName || "N/A"));
        summary.appendChild(summaryItem("Ownership Type", table.ownershipType || "N/A"));
        summary.appendChild(summaryItem("Custom Table", table.isCustomEntity ? "Yes" : "No"));
        summary.appendChild(summaryItem("Columns", `${table.columnCount}`));
        detailContent.appendChild(summary);

        const heading = document.createElement("div");
        heading.className = "muted";
        heading.style.margin = "8px 0";
        heading.textContent = `Columns shown: ${selected.columnMatches.length} of ${table.columns.length}`;
        detailContent.appendChild(heading);

        const grid = document.createElement("table");
        grid.innerHTML = `
            <thead>
                <tr>
                    <th>Logical</th>
                    <th>Display</th>
                    <th>Schema</th>
                    <th>Type</th>
                    <th>Choices</th>
                    <th>Required</th>
                    <th>Flags</th>
                    <th>Description</th>
                </tr>
            </thead>
            <tbody></tbody>`;

        const tbody = grid.querySelector("tbody");
        for (const column of selected.columnMatches) {
            const flags = [];
            if (column.isPrimaryId) flags.push("PrimaryId");
            if (column.isPrimaryName) flags.push("PrimaryName");
            if (column.isSearchable) flags.push("Searchable");
            if (column.isCustomAttribute) flags.push("Custom");
            if (column.isValidForRead) flags.push("Read");
            if (column.isValidForCreate) flags.push("Create");
            if (column.isValidForUpdate) flags.push("Update");
            if (column.maxLength !== null && column.maxLength !== undefined) flags.push(`MaxLen:${column.maxLength}`);

            const row = document.createElement("tr");
            appendTextCell(row, column.logicalName, highlightPatterns);
            appendTextCell(row, column.displayName || "", highlightPatterns);
            appendTextCell(row, column.schemaName || "", highlightPatterns);
            appendTextCell(row, column.attributeType || "", highlightPatterns);
            appendChoicesCell(row, column.choices || "", highlightPatterns);
            appendTextCell(row, column.requiredLevel || "", highlightPatterns);
            appendTextCell(row, flags.join(", "), highlightPatterns);
            appendTextCell(row, column.description || "", highlightPatterns);
            tbody.appendChild(row);
        }

        detailContent.appendChild(grid);
    }

    function summaryItem(label, value) {
        const node = document.createElement("div");
        node.className = "summary-item";
        node.innerHTML = `<div class="summary-label">${escapeHtml(label)}</div><div class="summary-value">${escapeHtml(value)}</div>`;
        return node;
    }

    function splitChoices(choicesText) {
        return (choicesText || "")
            .split(" | ")
            .map(item => item.trim())
            .filter(item => item.length > 0);
    }

    function appendTextCell(row, text, highlightPatterns) {
        const cell = document.createElement("td");
        if (highlightPatterns && highlightPatterns.length > 0) {
            cell.innerHTML = highlightText(text || "", highlightPatterns);
        } else {
            cell.textContent = text || "";
        }
        row.appendChild(cell);
    }

    function appendChoicesCell(row, choicesText, highlightPatterns) {
        const cell = document.createElement("td");
        const items = splitChoices(choicesText);
        if (items.length === 0) {
            row.appendChild(cell);
            return;
        }

        if (items.length <= 4 && choicesText.length <= 120) {
            if (highlightPatterns && highlightPatterns.length > 0) {
                cell.innerHTML = highlightText(choicesText, highlightPatterns);
            } else {
                cell.textContent = choicesText;
            }
            row.appendChild(cell);
            return;
        }

        const details = document.createElement("details");
        details.className = "choice-details";

        const summary = document.createElement("summary");
        summary.textContent = `${items.length} option(s)`;
        details.appendChild(summary);

        const preview = document.createElement("div");
        preview.className = "choice-preview";
        if (highlightPatterns && highlightPatterns.length > 0) {
            preview.innerHTML = highlightText(items.slice(0, 2).join(" | "), highlightPatterns);
        } else {
            preview.textContent = items.slice(0, 2).join(" | ");
        }
        details.appendChild(preview);

        const list = document.createElement("div");
        list.className = "choice-options-list";
        items.forEach(item => {
            const line = document.createElement("div");
            line.className = "choice-item";
            if (highlightPatterns && highlightPatterns.length > 0) {
                line.innerHTML = highlightText(item, highlightPatterns);
            } else {
                line.textContent = item;
            }
            list.appendChild(line);
        });

        details.appendChild(list);
        cell.appendChild(details);
        row.appendChild(cell);
    }

    function escapeHtml(value) {
        return DataverseToolsTemplateHelpers.escapeHtml((value || "").toString());
    }

    function setSearchEnabled(enabled) {
        searchInput.disabled = !enabled;
    }

    async function loadSolutions() {
        listSummary.textContent = "Loading solutions...";
        try {
            const response = await fetch("/api/solutions", { method: "GET" });
            const payload = await response.json();
            if (!payload.success) {
                throw new Error(payload.error || "Solution retrieval failed.");
            }

            state.solutions = payload.solutions || [];
            solutionSelect.innerHTML = "";

            const placeholder = document.createElement("option");
            placeholder.value = "";
            placeholder.textContent = "Select solution...";
            solutionSelect.appendChild(placeholder);

            for (const solution of state.solutions) {
                const option = document.createElement("option");
                option.value = solution.uniqueName;
                const friendly = solution.friendlyName ? `${solution.friendlyName} (${solution.uniqueName})` : solution.uniqueName;
                option.textContent = friendly;
                solutionSelect.appendChild(option);
            }

            listSummary.textContent = "Select a solution to load tables.";
            detailTitle.textContent = "Select a solution";
            detailSubtitle.textContent = "Tables and columns load after a solution is selected.";
            detailContent.innerHTML = "";
            detailPowerAppsLink.style.display = "none";
            setSearchEnabled(false);
        } catch (error) {
            listSummary.innerHTML = "<span class='warn'>Failed to load solutions.</span>";
            detailTitle.textContent = "Load failed";
            detailSubtitle.textContent = (error && error.message) ? error.message : "Unknown error";
            setSearchEnabled(false);
        }
    }

    async function loadMetadata(solutionUniqueName) {
        setSearchEnabled(false);
        listSummary.textContent = "Loading metadata...";
        detailTitle.textContent = "Loading...";
        detailSubtitle.textContent = `Retrieving Dataverse table and column metadata for solution '${solutionUniqueName}'.`;
        detailContent.innerHTML = "";
        detailPowerAppsLink.style.display = "none";

        try {
            const response = await fetch(`/api/metadata?solution=${encodeURIComponent(solutionUniqueName)}`, { method: "GET" });
            const payload = await response.json();
            if (!payload.success) {
                throw new Error(payload.error || "Metadata retrieval failed.");
            }

            state.tables = payload.tables || [];
            state.selectedLogicalName = state.tables.length > 0 ? state.tables[0].logicalName : null;
            setSearchEnabled(true);
            applyFilters();
        } catch (error) {
            listSummary.innerHTML = `<span class="warn">Failed to load metadata.</span>`;
            detailTitle.textContent = "Load failed";
            detailSubtitle.textContent = (error && error.message) ? error.message : "Unknown error";
            setSearchEnabled(false);
        }
    }

    async function shutdown() {
        await DataverseToolsTemplateUi.shutdownAndClose("/api/shutdown");
    }

    loadSolutions();
