
    const state = {
        solutions: [],
        selectedSolution: "",
        roles: [],
        rows: [],
        matchedTablesByRoleId: {},
        filteredRoles: [],
        selectedRoleId: null,
        checkedRoleIds: [],
        compareRoleIds: []
    };

    const solutionSelect = document.getElementById("solutionSelect");
    const compareButton = document.getElementById("compareButton");
    const clearCompareButton = document.getElementById("clearCompareButton");
    const refreshButton = document.getElementById("refreshButton");
    const closeButton = document.getElementById("closeButton");
    const searchInput = document.getElementById("searchInput");
    const searchScopeSelect = document.getElementById("searchScopeSelect");
    const roleList = document.getElementById("roleList");
    const listSummary = document.getElementById("listSummary");
    const detailTitle = document.getElementById("detailTitle");
    const detailSubtitle = document.getElementById("detailSubtitle");
    const detailContent = document.getElementById("detailContent");
    const powerAppsLinks = document.getElementById("powerAppsLinks");

    solutionSelect.addEventListener("change", () => {
        state.selectedSolution = solutionSelect.value || "";
        resetLoadedData();

        if (!state.selectedSolution) {
            listSummary.textContent = "Select a solution to load roles.";
            renderRoleList();
            renderDetail();
            setControlsEnabled(false);
            return;
        }

        loadMatrix(state.selectedSolution);
    });

    searchInput.addEventListener("input", () => applyFilters());
    searchScopeSelect.addEventListener("change", () => applyFilters());

    compareButton.addEventListener("click", () => {
        if (state.checkedRoleIds.length < 2 || state.checkedRoleIds.length > 4) {
            return;
        }

        state.compareRoleIds = [...state.checkedRoleIds];
        renderRoleList();
        renderDetail();
        updateCompareButtons();
    });

    clearCompareButton.addEventListener("click", () => {
        state.compareRoleIds = [];
        renderRoleList();
        renderDetail();
        updateCompareButtons();
    });

    refreshButton.addEventListener("click", () => {
        if (state.selectedSolution) {
            loadMatrix(state.selectedSolution);
        }
    });

    closeButton.addEventListener("click", () => shutdown());
    window.addEventListener("beforeunload", () => {
        DataverseToolsTemplate.requestShutdown("/api/shutdown", true);
    });

    function norm(value) {
        return (value || "").toString().toLowerCase();
    }

    function tokens(text) {
        return norm(text).split(/\s+/).map(item => item.trim()).filter(item => item.length > 0);
    }

    function includesAll(haystack, requiredTokens) {
        for (const token of requiredTokens) {
            if (!haystack.includes(token)) {
                return false;
            }
        }

        return true;
    }

    function roleIndex(roleId) {
        return state.roles.findIndex(role => role.roleId === roleId);
    }

    function roleById(roleId) {
        return state.roles.find(role => role.roleId === roleId) || null;
    }

    function tableEntryForRow(row) {
        return {
            displayName: row.tableDisplayName || row.tableLogicalName || "General",
            logicalName: row.tableLogicalName || "general"
        };
    }

    function getAssignedTableEntriesForRole(roleId) {
        const index = roleIndex(roleId);
        if (index < 0) {
            return [];
        }

        const byLogicalName = new Map();
        for (const row of state.rows) {
            const depth = row.depths[index] || "None";
            if (depth === "None") {
                continue;
            }

            const table = tableEntryForRow(row);
            if (!byLogicalName.has(table.logicalName)) {
                byLogicalName.set(table.logicalName, table);
            }
        }

        return Array.from(byLogicalName.values());
    }

    function getMatchedTablesForRole(roleId, queryTokens) {
        const assignedTables = getAssignedTableEntriesForRole(roleId);
        if (queryTokens.length === 0) {
            return assignedTables;
        }

        return assignedTables.filter(table => {
            const haystack = norm(`${table.displayName} ${table.logicalName}`);
            return includesAll(haystack, queryTokens);
        });
    }

    function tablesForRole(roleId) {
        return getAssignedTableEntriesForRole(roleId).map(table => `${table.displayName} ${table.logicalName}`.trim());
    }

    function tableSearchTextForRole(roleId) {
        return norm(tablesForRole(roleId).join(" "));
    }

    function assignedPrivilegesForRole(roleId) {
        const index = roleIndex(roleId);
        if (index < 0) {
            return [];
        }

        return state.rows
            .map(row => ({
                tableDisplayName: row.tableDisplayName || row.tableLogicalName || "General",
                tableLogicalName: row.tableLogicalName || "",
                task: row.task,
                depth: row.depths[index] || "None"
            }))
            .filter(item => item.depth !== "None");
    }

    function applyFilters() {
        const queryTokens = tokens(searchInput.value || "");
        const scope = searchScopeSelect.value || "solution";
        const matchedTablesByRoleId = {};

        state.filteredRoles = state.roles.filter(role => {
            const roleText = norm(role.roleName);
            if (scope === "table") {
                const matchedTables = getMatchedTablesForRole(role.roleId, queryTokens);
                if (matchedTables.length === 0) {
                    return false;
                }

                matchedTablesByRoleId[role.roleId] = matchedTables;
                return true;
            }

            return includesAll(roleText, queryTokens);
        });
        state.matchedTablesByRoleId = matchedTablesByRoleId;

        if (!state.filteredRoles.some(role => role.roleId === state.selectedRoleId)) {
            state.selectedRoleId = state.filteredRoles.length > 0 ? state.filteredRoles[0].roleId : null;
        }

        syncCheckedRolesWithAvailable();
        renderRoleList();
        renderDetail();
        updateCompareButtons();
    }

    function syncCheckedRolesWithAvailable() {
        const validIds = new Set(state.filteredRoles.map(role => role.roleId));
        state.checkedRoleIds = state.checkedRoleIds.filter(id => validIds.has(id));
        state.compareRoleIds = state.compareRoleIds.filter(id => validIds.has(id));
        if (state.compareRoleIds.length < 2) {
            state.compareRoleIds = [];
        }
    }

    function renderPowerAppsLinks(roles) {
        powerAppsLinks.innerHTML = "";
        const links = (roles || []).filter(role => role && role.powerAppsUrl);
        if (links.length === 0) {
            return;
        }

        for (const role of links) {
            const link = document.createElement("a");
            link.href = role.powerAppsUrl;
            link.target = "_blank";
            link.rel = "noopener";
            link.textContent = `Open ${role.roleName} in Power Apps`;
            powerAppsLinks.appendChild(link);
        }
    }

    function renderRoleList() {
        roleList.innerHTML = "";

        if (!state.selectedSolution) {
            const li = document.createElement("li");
            li.className = "list-item";
            li.innerHTML = "<span>Select a solution to view security roles.</span>";
            roleList.appendChild(li);
            return;
        }

        listSummary.textContent = `${state.filteredRoles.length} role(s) | Checked: ${state.checkedRoleIds.length}/4`;

        if (state.filteredRoles.length === 0) {
            const li = document.createElement("li");
            li.className = "list-item";
            li.innerHTML = "<span class='warn'>No roles matched your search.</span>";
            roleList.appendChild(li);
            return;
        }

        for (const role of state.filteredRoles) {
            const li = document.createElement("li");
            li.className = "list-item" + (role.roleId === state.selectedRoleId ? " active" : "");

            const line = document.createElement("div");
            line.className = "table-name";

            const left = document.createElement("div");
            const checkbox = document.createElement("input");
            checkbox.className = "role-check";
            checkbox.type = "checkbox";
            checkbox.checked = state.checkedRoleIds.includes(role.roleId);
            checkbox.addEventListener("click", event => event.stopPropagation());
            checkbox.addEventListener("change", () => toggleRoleCheck(role.roleId, checkbox.checked));

            const text = document.createElement("span");
            text.textContent = role.roleName;
            left.appendChild(checkbox);
            left.appendChild(text);

            const tables = tablesForRole(role.roleId);
            const matchedTables = state.matchedTablesByRoleId[role.roleId] || [];
            const right = document.createElement("span");
            right.className = "badge";
            right.textContent = (searchScopeSelect.value === "table" && tokens(searchInput.value || "").length > 0)
                ? `${matchedTables.length} matched table(s)`
                : `${tables.length} table(s)`;

            line.appendChild(left);
            line.appendChild(right);
            li.appendChild(line);

            const meta = document.createElement("div");
            meta.className = "table-meta";
            meta.textContent = `${assignedPrivilegesForRole(role.roleId).length} privilege(s)`;
            li.appendChild(meta);

            li.addEventListener("click", () => {
                state.selectedRoleId = role.roleId;
                renderRoleList();
                renderDetail();
            });

            roleList.appendChild(li);
        }
    }

    function toggleRoleCheck(roleId, isChecked) {
        const exists = state.checkedRoleIds.includes(roleId);
        if (isChecked && !exists) {
            if (state.checkedRoleIds.length >= 4) {
                renderRoleList();
                return;
            }

            state.checkedRoleIds.push(roleId);
        }

        if (!isChecked && exists) {
            state.checkedRoleIds = state.checkedRoleIds.filter(id => id !== roleId);
            if (state.compareRoleIds.includes(roleId)) {
                state.compareRoleIds = [];
            }
        }

        updateCompareButtons();
        renderRoleList();
        renderDetail();
    }

    function updateCompareButtons() {
        compareButton.disabled = state.checkedRoleIds.length < 2 || state.checkedRoleIds.length > 4;
        clearCompareButton.disabled = state.compareRoleIds.length < 2;
    }

    function renderDetail() {
        detailContent.innerHTML = "";

        if (state.compareRoleIds.length >= 2) {
            renderCompareDetail();
            return;
        }

        const selectedRole = roleById(state.selectedRoleId);
        if (!selectedRole) {
            detailTitle.textContent = "No role selected";
            detailSubtitle.textContent = "Select a role from the list.";
            renderPowerAppsLinks([]);
            return;
        }

        detailTitle.textContent = selectedRole.roleName;
        detailSubtitle.textContent = "Privileges grouped by table/area.";
        renderPowerAppsLinks([selectedRole]);

        const tableScopeActive = searchScopeSelect.value === "table" && tokens(searchInput.value || "").length > 0;
        const matchedTables = state.matchedTablesByRoleId[selectedRole.roleId] || [];
        const matchedTableLogicalNames = new Set(matchedTables.map(table => table.logicalName));
        const privileges = assignedPrivilegesForRole(selectedRole.roleId)
            .filter(item => !tableScopeActive || matchedTableLogicalNames.has(item.tableLogicalName));
        const grouped = new Map();
        for (const item of privileges) {
            const tableGroupName = item.tableDisplayName || item.tableLogicalName || "General";
            if (!grouped.has(tableGroupName)) {
                grouped.set(tableGroupName, []);
            }

            grouped.get(tableGroupName).push(item);
        }

        const summary = document.createElement("div");
        summary.className = "summary-grid";
        summary.appendChild(summaryItem("Role", selectedRole.roleName));
        summary.appendChild(summaryItem("Tables", `${grouped.size}`));
        summary.appendChild(summaryItem("Privileges", `${privileges.length}`));
        detailContent.appendChild(summary);

        if (privileges.length === 0) {
            const empty = document.createElement("div");
            empty.className = "warn";
            empty.textContent = "No privileges found for this role in the selected solution.";
            detailContent.appendChild(empty);
            return;
        }

        for (const [tableName, items] of Array.from(grouped.entries()).sort((a, b) => a[0].localeCompare(b[0]))) {
            const title = document.createElement("div");
            title.className = "muted result-section-title";
            title.innerHTML = `<strong>${escapeHtml(tableName)}</strong> - ${items.length} privilege(s)`;
            detailContent.appendChild(title);

            const table = document.createElement("table");
            table.innerHTML = `
                <thead>
                    <tr>
                        <th>Privilege</th>
                        <th>Depth</th>
                    </tr>
                </thead>
                <tbody></tbody>`;

            const tbody = table.querySelector("tbody");
            items.sort((a, b) => a.task.localeCompare(b.task));
            for (const item of items) {
                const tr = document.createElement("tr");
                appendTextCell(tr, item.task);
                appendTextCell(tr, item.depth);
                tbody.appendChild(tr);
            }

            detailContent.appendChild(table);
        }
    }

    function renderCompareDetail() {
        try {
            const compareRoles = state.compareRoleIds
                .map(roleId => roleById(roleId))
                .filter(role => role !== null);
            if (compareRoles.length < 2) {
                state.compareRoleIds = [];
                renderDetail();
                return;
            }

            detailTitle.textContent = `Compare ${compareRoles.length} Roles`;
            detailSubtitle.textContent = "Difference-first view to identify privilege mismatches quickly.";
            renderPowerAppsLinks(compareRoles);

            const rolePrivilegeMaps = new Map();
            const tableDisplayByLogical = new Map();
            for (const role of compareRoles) {
                const privileges = assignedPrivilegesForRole(role.roleId);
                rolePrivilegeMaps.set(
                    role.roleId,
                    new Map(privileges.map(item => [`${item.tableLogicalName}|${item.task}`, item.depth])));

                for (const item of privileges) {
                    if (!tableDisplayByLogical.has(item.tableLogicalName)) {
                        tableDisplayByLogical.set(item.tableLogicalName, item.tableDisplayName);
                    }
                }
            }

            const allKeys = new Set();
            for (const map of rolePrivilegeMaps.values()) {
                for (const key of map.keys()) {
                    allKeys.add(key);
                }
            }

            const rows = [];
            const tableScopeActive = searchScopeSelect.value === "table" && tokens(searchInput.value || "").length > 0;
            const matchedTableLogicalNames = new Set();
            for (const role of compareRoles) {
                const matched = state.matchedTablesByRoleId[role.roleId] || [];
                for (const table of matched) {
                    matchedTableLogicalNames.add(table.logicalName);
                }
            }

            for (const key of allKeys) {
                const split = key.split("|");
                const tableLogicalName = split[0];
                if (tableScopeActive && !matchedTableLogicalNames.has(tableLogicalName)) {
                    continue;
                }

                const depthsByRole = compareRoles.map(role => {
                    const map = rolePrivilegeMaps.get(role.roleId);
                    return map?.get(key) || "None";
                });
                if (depthsByRole.every(depth => depth === "None")) {
                    continue;
                }

                const different = new Set(depthsByRole).size > 1;
                rows.push({
                    tableLogicalName,
                    tableDisplayName: tableDisplayByLogical.get(tableLogicalName) || tableLogicalName || "General",
                    task: split[1],
                    depthsByRole,
                    different
                });
            }

            const summary = document.createElement("div");
            summary.className = "summary-grid";
            summary.appendChild(summaryItem("Compared Roles", `${compareRoles.length}`));
            summary.appendChild(summaryItem("Rows with Difference", `${rows.filter(row => row.different).length}`));
            summary.appendChild(summaryItem("Rows with Same Depth", `${rows.filter(row => !row.different).length}`));
            summary.appendChild(summaryItem("Total Rows", `${rows.length}`));
            detailContent.appendChild(summary);

            if (rows.length === 0) {
                const empty = document.createElement("div");
                empty.className = "warn";
                empty.textContent = "No comparable privileges found for current roles/filter.";
                detailContent.appendChild(empty);
                return;
            }

            const byTable = new Map();
            for (const row of rows) {
                const table = row.tableDisplayName || row.tableLogicalName || "General";
                if (!byTable.has(table)) {
                    byTable.set(table, []);
                }

                byTable.get(table).push(row);
            }

            const tableEntries = Array.from(byTable.entries())
                .map(([tableName, rows]) => ({
                    tableName,
                    rows,
                    diffCount: rows.filter(row => row.different).length
                }))
                .sort((a, b) => {
                    if (a.diffCount !== b.diffCount) {
                        return b.diffCount - a.diffCount;
                    }

                    return a.tableName.localeCompare(b.tableName);
                });

            for (const entry of tableEntries) {
                renderCompareSectionByTable(entry.tableName, entry.rows, compareRoles);
            }
        } catch (error) {
            const failed = document.createElement("div");
            failed.className = "warn";
            failed.textContent = `Compare failed: ${error && error.message ? error.message : "unknown error"}`;
            detailContent.appendChild(failed);
        }
    }

    function renderCompareSectionByTable(tableName, rows, compareRoles) {
        const header = document.createElement("div");
        header.className = "result-section-title";
        const diffCount = rows.filter(row => row.different).length;
        header.innerHTML = `<strong>${escapeHtml(tableName)}</strong> <span class='diff-chip diff'>Diff: ${diffCount}</span>`;
        detailContent.appendChild(header);

        if (rows.length === 0) {
            const empty = document.createElement("div");
            empty.className = "muted";
            empty.textContent = "No entries.";
            detailContent.appendChild(empty);
            return;
        }

        const table = document.createElement("table");
        table.innerHTML = `
            <thead>
                <tr>
                    <th>Privilege</th>
                    ${compareRoles.map(role => `<th>${escapeHtml(role.roleName)}</th>`).join("")}
                </tr>
            </thead>
            <tbody></tbody>`;

        const tbody = table.querySelector("tbody");
        rows.sort((a, b) => `${a.task}`.localeCompare(`${b.task}`));
        for (const row of rows) {
            const tr = document.createElement("tr");
            appendTextCell(tr, row.task);
            for (const depth of row.depthsByRole) {
                appendDepthCell(tr, depth, row.different);
            }
            tbody.appendChild(tr);
        }

        detailContent.appendChild(table);
    }

    function appendDepthCell(row, value, emphasize) {
        const cell = document.createElement("td");
        const chip = document.createElement("span");
        chip.className = emphasize ? "diff-chip diff" : "diff-chip same";
        chip.textContent = value;
        cell.appendChild(chip);
        row.appendChild(cell);
    }

    function appendTextCell(row, text) {
        const cell = document.createElement("td");
        cell.textContent = text || "";
        row.appendChild(cell);
    }

    function summaryItem(label, value) {
        const node = document.createElement("div");
        node.className = "summary-item";
        node.innerHTML = `<div class='summary-label'>${escapeHtml(label)}</div><div class='summary-value'>${escapeHtml(value)}</div>`;
        return node;
    }

    function escapeHtml(value) {
        return (value || "")
            .replaceAll("&", "&amp;")
            .replaceAll("<", "&lt;")
            .replaceAll(">", "&gt;")
            .replaceAll('"', "&quot;")
            .replaceAll("'", "&#39;");
    }

    function setControlsEnabled(enabled) {
        searchInput.disabled = !enabled;
        searchScopeSelect.disabled = !enabled;
        refreshButton.disabled = !enabled;
        compareButton.disabled = !enabled || state.checkedRoleIds.length < 2 || state.checkedRoleIds.length > 4;
        clearCompareButton.disabled = !enabled || state.compareRoleIds.length < 2;
    }

    function resetLoadedData() {
        state.roles = [];
        state.rows = [];
        state.matchedTablesByRoleId = {};
        state.filteredRoles = [];
        state.selectedRoleId = null;
        state.checkedRoleIds = [];
        state.compareRoleIds = [];
        searchInput.value = "";
    }

    function populateSolutions() {
        solutionSelect.innerHTML = "";
        const placeholder = document.createElement("option");
        placeholder.value = "";
        placeholder.textContent = "Select solution...";
        solutionSelect.appendChild(placeholder);

        for (const solution of state.solutions) {
            const option = document.createElement("option");
            option.value = solution.uniqueName;
            option.textContent = solution.friendlyName
                ? `${solution.friendlyName} (${solution.uniqueName})`
                : solution.uniqueName;
            solutionSelect.appendChild(option);
        }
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
            populateSolutions();
            listSummary.textContent = "Select a solution to load roles.";
            setControlsEnabled(false);
            renderRoleList();
            renderDetail();
        } catch (error) {
            listSummary.innerHTML = "<span class='warn'>Failed to load solutions.</span>";
            detailTitle.textContent = "Load failed";
            detailSubtitle.textContent = (error && error.message) ? error.message : "Unknown error";
        }
    }

    async function loadMatrix(solutionUniqueName) {
        listSummary.textContent = "Loading security roles...";
        detailTitle.textContent = "Loading...";
        detailSubtitle.textContent = `Retrieving security role privileges for solution '${solutionUniqueName}'.`;
        detailContent.innerHTML = "";
        renderPowerAppsLinks([]);
        setControlsEnabled(false);

        try {
            const response = await fetch(`/api/matrix?solution=${encodeURIComponent(solutionUniqueName)}`, { method: "GET" });
            const payload = await response.json();
            if (!payload.success || !payload.data) {
                throw new Error(payload.error || "Matrix retrieval failed.");
            }

            state.roles = payload.data.roles || [];
            state.rows = payload.data.rows || [];
            state.filteredRoles = [...state.roles];
            state.selectedRoleId = state.filteredRoles.length > 0 ? state.filteredRoles[0].roleId : null;
            state.checkedRoleIds = [];
            state.compareRoleIds = [];

            applyFilters();
            setControlsEnabled(true);
        } catch (error) {
            listSummary.innerHTML = "<span class='warn'>Failed to load role matrix.</span>";
            detailTitle.textContent = "Load failed";
            detailSubtitle.textContent = (error && error.message) ? error.message : "Unknown error";
            setControlsEnabled(false);
        }
    }

    async function shutdown() {
        await DataverseToolsTemplate.requestShutdown("/api/shutdown", false);
        window.close();
    }

    loadSolutions();

