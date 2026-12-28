(function (globalScope) {
  "use strict";

  function canDelete(item) {
    return item.isManaged === false && item.dependencyError === null
      && Array.isArray(item.dependencies) && item.dependencies.length === 0
      && (item.componentType !== 380 || (!item.javaScriptScanError
        && Array.isArray(item.javaScriptReferences) && item.javaScriptReferences.length === 0));
  }

  const componentName = item => item.displayName || item.schemaName || "(no display name)";
  const dependencyCount = item => !item.dependencyError && Array.isArray(item.dependencies) ? item.dependencies.length : null;
  const compareText = new Intl.Collator(undefined, { sensitivity: "base", numeric: true }).compare;

  function compareComponents(left, right) {
    return compareText(componentName(left), componentName(right))
      || compareText(left.schemaName, right.schemaName)
      || compareText(left.id, right.id);
  }

  function sortRows(rows, key, direction) {
    return rows.sort((left, right) => {
      const a = left.item;
      const b = right.item;
      if (key === "component") return direction * compareComponents(a, b);
      const first = key === "type" ? a.typeLabel || null : dependencyCount(a);
      const second = key === "type" ? b.typeLabel || null : dependencyCount(b);
      if (first === null || second === null) {
        return (first === null) - (second === null) || compareComponents(a, b);
      }
      const order = key === "type" ? compareText(first, second) : first - second;
      return direction * order || compareComponents(a, b);
    });
  }

  function initialize() {
    const config = globalScope.DataverseToolsTemplateConfig;
    const document = globalScope.document;
    const status = document.getElementById("status");
    const items = document.getElementById("items");
    const refresh = document.getElementById("refresh");
    const deploymentSettings = document.getElementById("deployment-settings");
    const solutionSelect = document.getElementById("solution");
    const tableSort = new Map();
    const panels = new Map();
    let reviewedSolution = null;
    const shutdown = "/api/shutdown?token=" + encodeURIComponent(config.token);
    document.getElementById("environment").textContent =
      config.environmentUrl ? config.environmentName + " | " + config.environmentUrl : config.environmentName;
    globalScope.DataverseToolsTemplateUi.registerBeforeUnloadShutdown(shutdown);
    document.getElementById("close").addEventListener("click", () =>
      globalScope.DataverseToolsTemplateUi.shutdownAndClose(shutdown));

    function element(tag, text, className) {
      const node = document.createElement(tag);
      if (text !== undefined) node.textContent = text;
      if (className) node.className = className;
      return node;
    }

    async function request(path, method, body) {
      const response = await globalScope.fetch(path, {
        method,
        headers: { "Content-Type": "application/json", "X-DVT-Token": config.token },
        body: body === undefined ? undefined : JSON.stringify(body)
      });
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || "Request failed: " + response.status);
      return data;
    }

    function setBusy(busy) {
      solutionSelect.disabled = busy;
      refresh.disabled = busy || !solutionSelect.value;
      deploymentSettings.disabled = busy || !solutionSelect.value;
      items.querySelectorAll("button").forEach(button => { button.disabled = busy; });
    }

    function dependencyLink(dependency) {
      if (!dependency.recordTable || !dependency.objectId) return null;
      const environmentId = config.environmentId;
      if (dependency.isCloudFlow && environmentId && environmentId !== "00000000-0000-0000-0000-000000000000") {
        return "https://make.powerautomate.com/environments/" + encodeURIComponent(environmentId)
          + "/flows/" + encodeURIComponent(dependency.objectId) + "/details";
      }

      if (!/^https?:\/\//i.test(config.environmentUrl || "")) return null;
      return config.environmentUrl.replace(/\/+$/, "") + "/main.aspx?etn=" + encodeURIComponent(dependency.recordTable)
        + "&pagetype=entityrecord&id=" + encodeURIComponent(dependency.objectId);
    }

    function javaScriptResourceLink(reference) {
      if (!/^https?:\/\//i.test(config.environmentUrl || "") || !reference.name || reference.name === reference.id) return null;
      const segments = reference.name.split("/");
      if (segments.some(segment => !segment || segment === "." || segment === "..")) return null;
      return config.environmentUrl.replace(/\/+$/, "") + "/WebResources/" + segments.map(encodeURIComponent).join("/");
    }

    function objectLabel(name, url) {
      const label = element(url ? "a" : "span", name);
      if (url) {
        label.href = url;
        label.target = "_blank";
        label.rel = "noopener noreferrer";
      }
      return label;
    }

    async function loadSolutions() {
      status.textContent = "Loading solutions...";
      try {
        const solutions = await request("/api/solutions", "GET");
        for (const solution of solutions) {
          const option = element("option", solution.friendlyName
            ? solution.friendlyName + " (" + solution.uniqueName + ")" : solution.uniqueName);
          option.value = solution.uniqueName;
          solutionSelect.append(option);
        }
        solutionSelect.disabled = !solutions.length;
        status.textContent = solutions.length ? "Select a solution to review." : "No visible solutions found.";
      } catch (error) {
        status.textContent = "Could not load solutions: " + error.message;
      }
    }

    async function load(solutionUniqueName) {
      const openPanels = reviewedSolution === solutionUniqueName
        ? new Set([...panels].filter(([, panel]) => panel.open).map(([type]) => type))
        : new Set();
      panels.clear();
      reviewedSolution = null;
      items.replaceChildren();
      if (!solutionUniqueName) {
        refresh.disabled = true;
        deploymentSettings.disabled = true;
        status.textContent = "Select a solution to review.";
        return;
      }

      setBusy(true);
      status.textContent = "Loading dependencies...";
      try {
        const report = await request("/api/review?solution=" + encodeURIComponent(solutionUniqueName), "GET");
        render(report, solutionUniqueName, openPanels);
        reviewedSolution = solutionUniqueName;
        status.textContent = "Review complete. Expand a list, then a dependency count to see objects and statuses.";
      } catch (error) {
        status.textContent = "Review failed: " + error.message;
      } finally {
        setBusy(false);
      }
    }

    async function downloadDeploymentSettings() {
      const solutionUniqueName = solutionSelect.value;
      if (!solutionUniqueName) {
        status.textContent = "Select a solution to generate deployment settings.";
        return;
      }

      setBusy(true);
      status.textContent = "Generating deployment settings template...";
      try {
        const settings = await request("/api/deployment-settings?solution=" + encodeURIComponent(solutionUniqueName), "GET");
        const blob = new globalScope.Blob([JSON.stringify(settings, null, 2)], { type: "application/json" });
        const url = globalScope.URL.createObjectURL(blob);
        try {
          const link = element("a");
          link.href = url;
          link.download = solutionUniqueName.replace(/[^a-zA-Z0-9_-]/g, "_") + ".deployment-settings.json";
          link.click();
        } finally {
          globalScope.setTimeout(() => globalScope.URL.revokeObjectURL(url), 5000);
        }
        status.textContent = "Deployment settings template downloaded. Fill in target-environment values and connection IDs before deployment.";
      } catch (error) {
        status.textContent = "Deployment settings template failed: " + error.message;
      } finally {
        setBusy(false);
      }
    }

    async function deleteItem(item, solutionUniqueName) {
      if (!globalScope.confirm("Permanently delete " + (item.displayName || item.schemaName) + " (" + item.id
        + ") from " + config.environmentName + " (" + (config.environmentUrl || "") + ")?\n"
        + "Selected solution: " + solutionUniqueName + ".\n"
        + "This affects ALL solutions. Dataverse dependencies will be checked again. The JavaScript scan only checks literal matches in this solution.")) return;
      setBusy(true);
      status.textContent = "Rechecking dependencies and deleting...";
      try {
        await request("/api/delete", "POST", { solutionUniqueName, id: item.id, componentType: item.componentType, confirmed: true });
        await load(solutionUniqueName);
        status.textContent = "Deleted " + item.id + ". " + status.textContent;
      } catch (error) {
        status.textContent = "Delete failed: " + error.message + ". Refresh the review before retrying.";
      } finally {
        setBusy(false);
      }
    }

    function render(report, solutionUniqueName, openPanels) {
      items.replaceChildren();
      for (const [type, title] of [[380, "Environment variables"], [10000, "Connection references"]]) {
        const section = element("details", undefined, "panel cleanup-section");
        section.open = openPanels.has(type);
        panels.set(type, section);
        const rows = report.items.filter(item => item.componentType === type);
        section.append(element("summary", title + " (" + rows.length + ")", "cleanup-section-title"));
        if (report.isManaged) section.append(element("p", "Managed solution: read-only.", "cleanup-warning"));
        const table = element("table");
        const head = element("tr");
        const thead = element("thead");
        thead.append(head);
        table.append(thead);
        const tbody = element("tbody");
        const renderedRows = [];
        const sortHeaders = new Map();
        let sort = tableSort.get(type) || { key: "component", direction: 1 };
        function applySort() {
          for (const [key, header] of sortHeaders) {
            if (key === sort.key) header.setAttribute("aria-sort", sort.direction === 1 ? "ascending" : "descending");
            else header.removeAttribute("aria-sort");
          }
          tbody.replaceChildren(...sortRows(renderedRows, sort.key, sort.direction).map(entry => entry.row));
        }

        for (const [label, key] of [
          ["Component", "component"], ["Type", "type"],
          ["Dependencies (environment-wide)", "dependencies"], ["Action"]
        ]) {
          const header = element("th", key ? undefined : label);
          header.scope = "col";
          if (key) {
            const button = element("button", label, "cleanup-sort");
            button.type = "button";
            button.addEventListener("click", () => {
              sort = { key, direction: sort.key === key ? -sort.direction : 1 };
              tableSort.set(type, sort);
              applySort();
            });
            header.append(button);
            sortHeaders.set(key, header);
          }
          head.append(header);
        }
        for (const item of rows) {
          const row = element("tr");
          const identity = element("td");
          identity.append(element("strong", componentName(item)),
            element("div", item.schemaName), element("code", item.id));
          if (item.isDuplicate) identity.append(element("div", "Possible duplicate display name", "cleanup-warning"));
          if (item.isManaged) identity.append(element("div", "Managed (read-only)"));
          const dependencies = element("td");
          if (item.dependencyError || !Array.isArray(item.dependencies)) {
            dependencies.append(element("span", "Unknown: " + (item.dependencyError || "Dependency information unavailable"), "cleanup-error"));
          } else if (item.dependencies.length === 0) {
            dependencies.append(element("span", "0"));
          } else {
            const details = element("details");
            details.append(element("summary", String(item.dependencies.length)));
            const list = element("ul");
            for (const dependency of item.dependencies) {
              const entry = element("li");
              const name = dependency.name || dependency.componentTypeName + " (" + dependency.objectId + ")";
              const url = dependencyLink(dependency);
              entry.append(objectLabel(name, url), element("span", " - " + [dependency.status, dependency.dependencyType].filter(Boolean).join(" / ")));
              if (dependency.detailsError) {
                const unavailable = element("span", " (object details unavailable)", "cleanup-warning");
                unavailable.title = dependency.detailsError;
                entry.append(unavailable);
              }
              list.append(entry);
            }
            details.append(list);
            dependencies.append(details);
          }
          if (type === 380) {
            const references = item.javaScriptReferences;
            if (item.javaScriptScanError || !Array.isArray(references)) {
              dependencies.append(element("div", "JavaScript scan unavailable: "
                + (item.javaScriptScanError || "No scan result was returned."), "cleanup-error"));
            } else if (references.length === 0) {
              dependencies.append(element("div", "JavaScript matches: 0", "muted"));
            } else {
              const details = element("details");
              details.append(element("summary", "Possible JavaScript references: " + references.length));
              const list = element("ul");
              for (const reference of references) {
                const entry = element("li");
                entry.append(objectLabel(reference.name, javaScriptResourceLink(reference)));
                list.append(entry);
              }
              details.append(list);
              dependencies.append(details);
            }
          }
          const action = element("td");
          if (!report.isManaged && canDelete(item)) {
            const button = element("button", "Delete", "cleanup-delete");
            button.type = "button";
            button.addEventListener("click", () => deleteItem(item, solutionUniqueName));
            action.append(button);
          } else {
            action.textContent = "Deletion blocked";
          }
          row.append(identity, element("td", item.typeLabel || "Unknown"), dependencies, action);
          renderedRows.push({ item, row });
        }
        applySort();
        table.append(tbody);
        section.append(table);
        if (!rows.length) section.append(element("p", "No components of this type in the selected solution."));
        items.append(section);
      }
    }

    solutionSelect.addEventListener("change", () => load(solutionSelect.value));
    refresh.addEventListener("click", () => load(solutionSelect.value));
    deploymentSettings.addEventListener("click", downloadDeploymentSettings);
    loadSolutions();
  }

  if (typeof module !== "undefined" && module.exports) module.exports = { canDelete, initialize };
  if (globalScope.document) initialize();
})(typeof globalThis !== "undefined" ? globalThis : window);
