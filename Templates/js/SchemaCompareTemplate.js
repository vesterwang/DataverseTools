"use strict";

const defaultSort = { key: "displayName", direction: 1 };

function indexColumnNames(items) {
  const index = { displayName: new Map(), schemaName: new Map() };
  for (const { category, properties: { displayName, schemaName } } of items) {
    if (category !== "Column" || !displayName?.trim() || !schemaName?.trim()) continue;
    for (const [sharedName, name, otherName] of [
      ["displayName", displayName, schemaName], ["schemaName", schemaName, displayName]
    ]) {
      const matches = index[sharedName].get(name) ?? new Set();
      matches.add(otherName);
      index[sharedName].set(name, matches);
    }
  }
  return index;
}

function hasNameMismatch(item, oppositeNames, sharedName, differentName) {
  if (item?.category !== "Column") return false;
  const shared = item.properties[sharedName];
  const different = item.properties[differentName];
  if (!shared?.trim() || !different?.trim()) return false;
  const matches = oppositeNames[sharedName].get(shared);
  return matches !== undefined && (matches.size > 1 || !matches.has(different));
}

function compareSchema(left, right) {
  const key = item => `${item.category}:${item.name.toLowerCase()}`;
  const leftItems = new Map(left.map(item => [key(item), item]));
  const rightItems = new Map(right.map(item => [key(item), item]));
  const leftNames = indexColumnNames(left);
  const rightNames = indexColumnNames(right);
  const keys = [...new Set([...leftItems.keys(), ...rightItems.keys()])];
  const categoryOrder = ["Table", "Column", "Relationship"];
  keys.sort((a, b) => categoryOrder.indexOf(a.split(":")[0]) - categoryOrder.indexOf(b.split(":")[0])
    || a.localeCompare(b));

  return keys.map(itemKey => {
    const leftItem = leftItems.get(itemKey);
    const rightItem = rightItems.get(itemKey);
    const { category } = leftItem ?? rightItem;
    const displayNames = [leftItem?.properties.displayName, rightItem?.properties.displayName];
    function pairedName(getName) {
      const left = getName(leftItem) || null;
      const right = getName(rightItem) || null;
      return leftItem && rightItem && left !== right
        ? `${left ?? "(not set)"} -> ${right ?? "(not set)"}`
        : (left ?? right ?? "");
    }

    const names = new Set([...Object.keys(leftItem?.properties ?? {}), ...Object.keys(rightItem?.properties ?? {})]);
    const properties = [...names].map(name => {
      const left = leftItem?.properties[name];
      const right = rightItem?.properties[name];
      return { name, left, right, changed: JSON.stringify(left) !== JSON.stringify(right) };
    });

    return {
      category,
      displayName: (leftItem ? displayNames[0] : displayNames[1]) ?? "",
      displayNames,
      schemaName: pairedName(item => item && (item.properties.schemaName ?? (category === "Relationship" ? item.name : null))),
      nameMismatches: ["displayName", "schemaName"].filter(sharedName => {
        if (category !== "Column") return false;
        const differentName = sharedName === "displayName" ? "schemaName" : "displayName";
        if (!leftItem || !rightItem) {
          return hasNameMismatch(leftItem, rightNames, sharedName, differentName)
            || hasNameMismatch(rightItem, leftNames, sharedName, differentName);
        }

        const shared = leftItem.properties[sharedName];
        const leftValue = leftItem.properties[differentName];
        const rightValue = rightItem.properties[differentName];
        return shared?.trim() && shared === rightItem.properties[sharedName]
          && leftValue?.trim() && rightValue?.trim() && leftValue !== rightValue;
      }),
      properties,
      result: !rightItem ? "left-only" : !leftItem ? "right-only"
        : properties.some(property => property.changed) ? "changed" : "unchanged"
    };
  });
}

function filterComparison(rows, types, statuses, { displayName = "", schemaName = "", sharedName = "" } = {},
  { key, direction } = defaultSort) {
  const displayQuery = displayName.trim().toLowerCase();
  const schemaQuery = schemaName.trim().toLowerCase();
  const secondary = key === "displayName" ? "schemaName" : "displayName";
  return rows.filter(row => types.has(row.category) && statuses.has(row.result)
    && (!displayQuery || row.displayNames.some(name => name?.toLowerCase().includes(displayQuery)))
    && (!schemaQuery || row.schemaName.toLowerCase().includes(schemaQuery))
    && (!sharedName || row.nameMismatches.includes(sharedName)))
    .sort((left, right) => Number(!left[key]) - Number(!right[key])
      || direction * (left[key] ?? "").localeCompare(right[key] ?? "")
      || (left[secondary] ?? "").localeCompare(right[secondary] ?? ""));
}

function summarizeComparison(items, types) {
  const counts = { changed: 0, "left-only": 0, "right-only": 0, unchanged: 0, total: 0 };
  for (const item of items) {
    if (!types.has(item.category)) continue;
    counts[item.result]++;
    counts.total++;
  }
  return counts;
}

function formatProperties(item, side) {
  if ((side === "left" && item.result === "right-only") || (side === "right" && item.result === "left-only")) {
    return "Not present";
  }

  function formatValue(value) {
    if (value === undefined) return "Not present";
    if (value === null) return "Not set";
    if (value === "") return "(empty)";
    if (Array.isArray(value)) {
      const values = value.map(entry => typeof entry === "object" ? `${entry.value}: ${entry.label ?? "(no label)"}` : entry);
      return values.join("\n") || "None";
    }
    return String(value);
  }

  return item.properties
    .filter(property => item.result !== "changed" || property.changed)
    .map(property => {
      const label = property.name.replace(/([a-z])([A-Z])/g, "$1 $2").replace(/^./, c => c.toUpperCase());
      const value = formatValue(property[side]);
      return `${label}:${value.includes("\n") ? "\n" : " "}${value}`;
    }).join("\n");
}

function toCsv(headers, rows) {
  function escapeCell(text) {
    // Keep metadata and environment labels from being interpreted as spreadsheet formulas.
    const safeText = /^(?:\s*[=+\-@＝＋－＠]|[\t\r\n])/.test(text) ? `'${text}` : text;
    return `"${safeText.replace(/"/g, '""')}"`;
  }

  return [headers, ...rows].map(row => row.map(escapeCell).join(",")).join("\r\n");
}

function startSchemaCompare() {
  const byId = id => document.getElementById(id);
  const environments = JSON.parse(byId("environments").textContent);
  const form = byId("compareForm");
  const pickers = byId("pickers");
  const status = byId("status");
  const summary = byId("comparisonSummary");
  const results = byId("results");
  const sortButtons = [...results.querySelectorAll("[data-sort]")];
  const rows = byId("comparisonRows");
  const matchButton = byId("matchButton");
  const compareButton = byId("compareButton");
  const exportButton = byId("exportButton");
  const closeButton = byId("closeButton");
  const itemTypes = byId("itemTypes");
  const typeInputs = [...itemTypes.querySelectorAll("input")];
  const supportedTypes = new Set(typeInputs.map(input => input.value));
  const statusTabs = [...byId("resultStatuses").querySelectorAll("button")];
  const nameFilters = byId("nameFilters");
  const displayNameFilter = byId("displayNameFilter");
  const schemaNameFilter = byId("schemaNameFilter");
  const sharedNameFilter = byId("sharedNameFilter");
  const tableValue = table => table.displayName ? `${table.displayName} (${table.logicalName})` : table.logicalName;
  const selectedTable = side => {
    const value = byId(`${side}Table`).value.trim().toLowerCase();
    return environments[side].tables.find(table => tableValue(table).toLowerCase() === value
      || table.logicalName.toLowerCase() === value);
  };
  let comparison = null;
  let sort = defaultSort;
  let visibleRows = [];
  let closed = false;

  function matchingRightTable() {
    const left = selectedTable("left");
    return left && environments.right.tables.find(table => table.logicalName.toLowerCase() === left.logicalName.toLowerCase());
  }

  function clearComparison() {
    comparison = null;
    visibleRows = [];
    exportButton.disabled = true;
    summary.hidden = true;
    results.hidden = true;
  }

  function updateSelection() {
    compareButton.disabled = !selectedTable("left") || !selectedTable("right");
    matchButton.disabled = !matchingRightTable();
    clearComparison();
    status.textContent = "";
  }

  for (const side of ["left", "right"]) {
    const name = environments[side].name;
    byId(`${side}Label`).textContent = name;
    const input = byId(`${side}Table`);
    input.addEventListener("input", updateSelection);
    input.addEventListener("focus", () => input.select());
    byId(`${side}Options`).replaceChildren(...environments[side].tables.map(table => new Option(tableValue(table))));
    byId(`${side}OnlySummaryLabel`).textContent = `Only in ${name}`;
  }

  matchButton.addEventListener("click", () => {
    const match = matchingRightTable();
    if (match) {
      byId("rightTable").value = tableValue(match);
      updateSelection();
    }
  });

  function renderComparison() {
    if (!comparison) return;
    const labels = {
      changed: "Changed", "left-only": `Only in ${environments.left.name}`,
      "right-only": `Only in ${environments.right.name}`, unchanged: "Unchanged"
    };
    const types = new Set(typeInputs.filter(input => input.checked).map(input => input.value));
    const counts = summarizeComparison(comparison, types);
    for (const tab of statusTabs) {
      tab.querySelector(".summary-value").textContent = counts[tab.dataset.result];
    }
    const statuses = new Set(statusTabs.filter(tab => tab.getAttribute("aria-pressed") === "true").map(tab => tab.dataset.result));
    const names = {
      displayName: displayNameFilter.value.trim(),
      schemaName: schemaNameFilter.value.trim(),
      sharedName: sharedNameFilter.value
    };
    const visible = filterComparison(comparison, types, statuses, names, sort);
    visibleRows = visible.map(item => [
      item.category, item.displayName, item.schemaName,
      formatProperties(item, "left"), formatProperties(item, "right"),
      labels[item.result]
    ]);
    rows.replaceChildren();
    for (const [index, values] of visibleRows.entries()) {
      const row = rows.insertRow();
      row.dataset.result = visible[index].result;
      for (const value of values) {
        row.insertCell().textContent = value;
      }
    }
    byId("summaryShown").textContent = `Showing ${visible.length} of ${counts.total} ${counts.total === 1 ? "item" : "items"}.`;
    const defaultView = types.size === supportedTypes.size && statuses.size === statusTabs.length - 1
      && !statuses.has("unchanged") && !names.displayName && !names.schemaName && !names.sharedName;
    results.hidden = exportButton.disabled = visible.length === 0;
    status.textContent = visible.length > 0 ? ""
      : defaultView ? "No differences found in the compared metadata."
      : "No rows match the selected filters.";
  }

  form.addEventListener("submit", async event => {
    event.preventDefault();
    const left = selectedTable("left")?.logicalName;
    const right = selectedTable("right")?.logicalName;
    if (!left || !right || pickers.disabled) return;
    pickers.disabled = true;
    closeButton.disabled = true;
    clearComparison();
    status.textContent = "Loading table schemas...";
    try {
      const response = await fetch(`./compare?${new URLSearchParams({ left, right })}`);
      const data = await response.json();
      if (!response.ok) throw new Error(data.error);
      comparison = compareSchema(data.left, data.right).filter(item => supportedTypes.has(item.category));
      byId("leftHeading").textContent = `${environments.left.name} / ${left}`;
      byId("rightHeading").textContent = `${environments.right.name} / ${right}`;
      renderComparison();
      summary.hidden = false;
    } catch (error) {
      status.textContent = `Comparison failed: ${error.message}`;
    } finally {
      pickers.disabled = false;
      closeButton.disabled = false;
    }
  });

  itemTypes.addEventListener("change", renderComparison);
  displayNameFilter.addEventListener("input", renderComparison);
  schemaNameFilter.addEventListener("input", renderComparison);
  sharedNameFilter.addEventListener("change", renderComparison);
  for (const button of sortButtons) {
    button.addEventListener("click", () => {
      const key = button.dataset.sort;
      sort = { key, direction: sort.key === key ? -sort.direction : 1 };
      for (const control of sortButtons) {
        const header = control.closest("th");
        if (control === button) {
          header.setAttribute("aria-sort", sort.direction === 1 ? "ascending" : "descending");
        } else {
          header.removeAttribute("aria-sort");
        }
      }
      renderComparison();
    });
  }
  for (const tab of statusTabs) {
    tab.addEventListener("click", () => {
      tab.setAttribute("aria-pressed", tab.getAttribute("aria-pressed") === "true" ? "false" : "true");
      renderComparison();
    });
  }
  exportButton.addEventListener("click", () => {
    if (!visibleRows.length) return;
    const headers = [...results.querySelectorAll("thead th")].map(cell => cell.textContent);
    const blob = new Blob(["\uFEFF", toCsv(headers, visibleRows)], { type: "text/csv;charset=utf-8;" });
    const link = document.createElement("a");
    const url = URL.createObjectURL(blob);
    link.href = url;
    link.download = `schema-compare-${selectedTable("left").logicalName}-${selectedTable("right").logicalName}.csv`;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 0);
  });
  closeButton.addEventListener("click", async () => {
    closeButton.disabled = true;
    try {
      const response = await fetch("./shutdown", { method: "POST" });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      closed = true;
      pickers.disabled = true;
      itemTypes.disabled = true;
      nameFilters.disabled = true;
      for (const tab of statusTabs) tab.disabled = true;
      for (const button of sortButtons) button.disabled = true;
      exportButton.disabled = true;
      status.textContent = "Schema comparison stopped. You can close this tab.";
      window.close();
    } catch (error) {
      status.textContent = `Could not stop the viewer: ${error.message}`;
      closeButton.disabled = false;
    }
  });
  window.addEventListener("pagehide", event => {
    if (!closed && !event.persisted) navigator.sendBeacon("./shutdown");
  });
}

if (typeof module !== "undefined" && module.exports) {
  module.exports = { compareSchema, filterComparison, formatProperties, summarizeComparison, toCsv };
} else {
  startSchemaCompare();
}
