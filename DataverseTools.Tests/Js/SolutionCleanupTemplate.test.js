const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");
const { canDelete } = require("../../Templates/js/SolutionCleanupTemplate.js");

const unused = { id: "unused-id", componentType: 380, displayName: "<script>unsafe</script>",
  schemaName: "contoso_setting", isManaged: false, dependencies: [], dependencyError: null, isDuplicate: true,
  javaScriptReferences: [] };

test("delete eligibility fails closed for managed, unknown, failed, and nonzero dependency results", () => {
  assert.equal(canDelete(unused), true);
  for (const change of [
    { isManaged: true }, { isManaged: undefined }, { dependencies: null }, { dependencies: undefined },
    { dependencies: [{}] }, { dependencyError: "denied" }, { dependencyError: undefined },
    { javaScriptReferences: undefined }, { javaScriptReferences: [{}] }, { javaScriptScanError: "denied" }
  ]) assert.equal(canDelete({ ...unused, ...change }), false);
});

test("shows JavaScript web resource links and blocks rows with matches or incomplete scans", async () => {
  const { nodes } = await setup([
    unused,
    { ...unused, id: "referenced", javaScriptReferences: [
      { id: "webresource-id", name: "contoso/scripts/settings #1.js" },
      { id: "unnamed-id", name: "unnamed-id" }
    ] },
    { ...unused, id: "failed", javaScriptReferences: null, javaScriptScanError: "source unavailable" },
    { ...unused, id: "connection", componentType: 10000, javaScriptReferences: null }
  ]);
  const [variables, connections] = nodes.items.children;
  assert.equal(deleteButtons(variables).length, 1);
  assert.equal(deleteButtons(connections).length, 1);
  assert.ok(variables.querySelectorAll("summary").some(summary => summary.textContent === "Possible JavaScript references: 2"));
  const links = variables.querySelectorAll("a");
  assert.equal(links.length, 1);
  assert.equal(links[0].textContent, "contoso/scripts/settings #1.js");
  assert.equal(links[0].href, "https://org.example/WebResources/contoso/scripts/settings%20%231.js");
  assert.ok(variables.querySelectorAll("span").some(node => node.textContent === "unnamed-id"));
  assert.ok(variables.querySelectorAll("div").some(node => node.textContent === "JavaScript scan unavailable: source unavailable"));
});

class Element {
  constructor(tag) { this.tag = tag; this.children = []; this.textContent = ""; this.handlers = {}; this.attributes = {}; }
  append(...nodes) { this.children.push(...nodes); }
  replaceChildren(...nodes) { this.children = nodes; }
  addEventListener(name, handler) { this.handlers[name] = handler; }
  setAttribute(name, value) { this.attributes[name] = value; }
  removeAttribute(name) { delete this.attributes[name]; }
  click() { if (this.onClick) this.onClick(this); }
  querySelectorAll(tag) { return this.children.flatMap(child =>
    [...(child.tag === tag ? [child] : []), ...child.querySelectorAll(tag)]); }
}

const deleteButtons = root => root.querySelectorAll("button").filter(button => button.textContent === "Delete");

async function setup(items, options = {}) {
  const nodes = Object.fromEntries(["status", "items", "refresh", "deployment-settings", "close", "environment", "solution"].map(id => [id, new Element("div")]));
  nodes.solution.value = "";
  nodes.solution.disabled = true;
  nodes.refresh.disabled = true;
  nodes["deployment-settings"].disabled = true;
  const calls = [];
  const downloads = [];
  const blobs = [];
  const revoked = [];
  let reviewCount = 0;
  const report = { isManaged: options.managed || false, items };
  const sandbox = {
    document: { getElementById: id => nodes[id], createElement: tag => {
      const node = new Element(tag);
      if (tag === "a") node.onClick = link => downloads.push({ href: link.href, name: link.download });
      return node;
    } },
    Blob,
    URL: {
      createObjectURL(blob) { blobs.push(blob); return "blob:settings"; },
      revokeObjectURL(url) { revoked.push(url); }
    },
    setTimeout(callback) { callback(); },
    DataverseToolsTemplateConfig: { environmentName: "dev", environmentUrl: "https://org.example", environmentId: "env-id", token: "session-token" },
    DataverseToolsTemplateUi: { registerBeforeUnloadShutdown() {}, shutdownAndClose() {} },
    confirm: () => options.confirm !== false,
    fetch: async (url, init) => {
      calls.push({ url, init });
      if (url === "/api/solutions") {
        return options.failList ? { ok: false, json: async () => ({ error: "list denied" }) }
          : { ok: true, json: async () => [
            { uniqueName: "core", friendlyName: "Core" }, { uniqueName: "other", friendlyName: "Other" }
          ] };
      }
      if (url.startsWith("/api/review?")) {
        if (++reviewCount > 1 && options.failRefresh) return { ok: false, json: async () => ({ error: "refresh denied" }) };
        if (url.endsWith("=other")) return { ok: true, json: async () => ({ isManaged: false, items: [] }) };
      }
      if (options.failDelete && url === "/api/delete") return { ok: false, json: async () => ({ error: "new dependency" }) };
      if (url.startsWith("/api/deployment-settings?")) {
        return options.failSettings ? { ok: false, json: async () => ({ error: "settings denied" }) }
          : { ok: true, json: async () => options.settings };
      }
      return { ok: true, json: async () => url === "/api/delete" ? { success: true } : report };
    }
  };
  vm.runInNewContext(fs.readFileSync(path.join(__dirname, "../../Templates/js/SolutionCleanupTemplate.js"), "utf8"), sandbox);
  await new Promise(resolve => setImmediate(resolve));
  async function select(value) {
    nodes.solution.value = value;
    await nodes.solution.handlers.change();
  }
  if (!options.noSelection && !options.failList) await select("core");
  return { nodes, calls, select, downloads, blobs, revoked };
}

test("downloads deployment settings for the selected solution with exact JSON casing and session token", async () => {
  const settings = { EnvironmentVariables: [{ SchemaName: "contoso_setting", Value: "" }],
    ConnectionReferences: [{ LogicalName: "contoso_ref", ConnectionId: "", ConnectorId: "/providers/apis/shared_sql" }] };
  const { nodes, calls, downloads, blobs, revoked } = await setup([], { settings });
  assert.equal(nodes["deployment-settings"].disabled, false);
  const pending = nodes["deployment-settings"].handlers.click();
  assert.equal(nodes["deployment-settings"].disabled, true);
  assert.equal(nodes.solution.disabled, true);
  await pending;
  assert.equal(calls.at(-1).url, "/api/deployment-settings?solution=core");
  assert.equal(calls.at(-1).init.headers["X-DVT-Token"], "session-token");
  assert.deepEqual(downloads, [{ href: "blob:settings", name: "core.deployment-settings.json" }]);
  assert.deepEqual(JSON.parse(await blobs[0].text()), settings);
  assert.equal(blobs[0].type, "application/json");
  assert.deepEqual(revoked, ["blob:settings"]);
  assert.equal(nodes["deployment-settings"].disabled, false);
  assert.match(nodes.status.textContent, /template downloaded/);
});

test("deployment settings stays unavailable without a solution and never sends an empty selection", async () => {
  const { nodes, calls, select, downloads } = await setup([], { noSelection: true });
  assert.equal(nodes["deployment-settings"].disabled, true);
  await nodes["deployment-settings"].handlers.click();
  assert.deepEqual(calls.map(call => call.url), ["/api/solutions"]);
  assert.match(nodes.status.textContent, /Select a solution/);
  await select("core");
  await select("");
  assert.equal(nodes["deployment-settings"].disabled, true);
  assert.equal(downloads.length, 0);
});

test("deployment settings failure is visible, downloads nothing, and restores controls", async () => {
  const { nodes, downloads, blobs } = await setup([], { failSettings: true });
  await nodes["deployment-settings"].handlers.click();
  assert.match(nodes.status.textContent, /Deployment settings template failed: settings denied/);
  assert.equal(downloads.length, 0);
  assert.equal(blobs.length, 0);
  assert.equal(nodes["deployment-settings"].disabled, false);
  assert.equal(nodes.solution.disabled, false);
});

test("loads options first, then reviews only the chosen solution and clears rows when switching", async () => {
  const { nodes, calls, select } = await setup([unused], { noSelection: true });
  assert.deepEqual(calls.map(call => call.url), ["/api/solutions"]);
  assert.deepEqual(nodes.solution.children.map(option => [option.value, option.textContent]), [
    ["core", "Core (core)"], ["other", "Other (other)"]
  ]);
  assert.equal(nodes.refresh.disabled, true);

  await select("core");
  assert.equal(deleteButtons(nodes.items).length, 1);
  const switching = select("other");
  assert.equal(deleteButtons(nodes.items).length, 0);
  assert.equal(nodes.solution.disabled, true);
  await switching;
  assert.equal(nodes.solution.disabled, false);
  assert.equal(deleteButtons(nodes.items).length, 0);
  await select("");
  assert.equal(nodes.refresh.disabled, true);
  assert.deepEqual(calls.map(call => call.url), ["/api/solutions", "/api/review?solution=core", "/api/review?solution=other"]);
});

test("solution list errors leave review unavailable and show the failure", async () => {
  const { nodes, calls } = await setup([], { failList: true });
  assert.equal(nodes.solution.disabled, true);
  assert.equal(nodes.refresh.disabled, true);
  assert.match(nodes.status.textContent, /Could not load solutions: list denied/);
  assert.deepEqual(calls.map(call => call.url), ["/api/solutions"]);
});

test("both lists start collapsed, preserve their state on refresh, and reset when switching solutions", async () => {
  const { nodes, select } = await setup([unused]);
  const [variables, references] = nodes.items.children;
  assert.equal(variables.tag, "details");
  assert.equal(references.tag, "details");
  assert.equal(variables.children[0].tag, "summary");
  assert.equal(references.children[0].tag, "summary");
  assert.equal(variables.children[0].textContent, "Environment variables (1)");
  assert.equal(references.children[0].textContent, "Connection references (0)");
  assert.deepEqual(nodes.items.children.map(panel => panel.open), [false, false]);

  variables.open = true;
  await nodes.refresh.handlers.click();
  assert.deepEqual(nodes.items.children.map(panel => panel.open), [true, false]);

  await select("other");
  assert.deepEqual(nodes.items.children.map(panel => panel.open), [false, false]);
});

test("UI shows duplicate and dependency details, with delete only for eligible rows", async () => {
  const { nodes } = await setup([
    unused,
    { ...unused, id: "used", isDuplicate: false, dependencies: [
      { objectId: "flow-id", componentType: 29, componentTypeName: "Cloud flow", dependencyType: "Published",
        name: "Send notification", status: "On", recordTable: "workflow", isCloudFlow: true },
      { objectId: "form-id", componentType: 60, componentTypeName: "System form", dependencyType: "Published",
        name: "Account form", recordTable: "systemform" },
      { objectId: "unresolved-id", componentTypeName: "Component type 123", dependencyType: "Unpublished", detailsError: "Denied" }
    ] },
    { ...unused, id: "error", dependencyError: "denied", dependencies: null },
    { ...unused, id: "managed", isManaged: true }
  ]);
  const buttons = deleteButtons(nodes.items);
  assert.equal(buttons.length, 1);
  assert.equal(buttons[0].textContent, "Delete");
  assert.ok(nodes.items.querySelectorAll("div").some(node => node.textContent === "Possible duplicate display name"));
  assert.ok(nodes.items.querySelectorAll("strong").some(node => node.textContent === unused.displayName));
  const [flow, form] = nodes.items.querySelectorAll("a");
  assert.equal(flow.textContent, "Send notification");
  assert.equal(flow.href, "https://make.powerautomate.com/environments/env-id/flows/flow-id/details");
  assert.equal(flow.target, "_blank");
  assert.equal(flow.rel, "noopener noreferrer");
  assert.equal(form.href, "https://org.example/main.aspx?etn=systemform&pagetype=entityrecord&id=form-id");
  const [flowEntry, , unresolvedEntry] = nodes.items.querySelectorAll("li");
  assert.equal(flowEntry.children[1].textContent, " - On / Published");
  assert.equal(unresolvedEntry.children[0].tag, "span");
  assert.match(unresolvedEntry.children[0].textContent, /unresolved-id/);
  assert.match(unresolvedEntry.children[1].textContent, /Unpublished/);
  assert.ok(nodes.items.querySelectorAll("th").every(node => node.textContent !== "Review"));
  assert.ok(nodes.items.querySelectorAll("span").some(node => node.textContent.includes("denied")));
});

test("UI never offers deletion for a managed solution", async () => {
  const { nodes } = await setup([unused], { managed: true });
  assert.equal(deleteButtons(nodes.items).length, 0);
});

test("confirmed delete sends the reviewed solution, session token, and confirmation then refreshes that solution", async () => {
  const { nodes, calls } = await setup([unused]);
  await deleteButtons(nodes.items)[0].handlers.click();
  assert.deepEqual(calls.map(call => call.url), ["/api/solutions", "/api/review?solution=core", "/api/delete", "/api/review?solution=core"]);
  const request = calls[2].init;
  assert.equal(request.headers["X-DVT-Token"], "session-token");
  assert.deepEqual(JSON.parse(request.body), { solutionUniqueName: "core", id: unused.id, componentType: 380, confirmed: true });
  assert.match(nodes.status.textContent, /Deleted unused-id/);
});

test("cancelled confirmation never sends a delete", async () => {
  const { nodes, calls } = await setup([unused], { confirm: false });
  await deleteButtons(nodes.items)[0].handlers.click();
  assert.deepEqual(calls.map(call => call.url), ["/api/solutions", "/api/review?solution=core"]);
});

test("delete failure is visible and does not report success", async () => {
  const { nodes } = await setup([unused], { failDelete: true });
  await deleteButtons(nodes.items)[0].handlers.click();
  assert.match(nodes.status.textContent, /Delete failed: new dependency/);
  assert.doesNotMatch(nodes.status.textContent, /Deleted/);
});

test("successful deletion remains distinct from subsequent refresh failure and clears stale buttons", async () => {
  const { nodes } = await setup([unused], { failRefresh: true });
  await deleteButtons(nodes.items)[0].handlers.click();
  assert.match(nodes.status.textContent, /Deleted unused-id.*Review failed: refresh denied/);
  assert.equal(deleteButtons(nodes.items).length, 0);
});

test("sorts each table independently by component, connector or variable type, and numeric dependencies", async () => {
  const makeItem = (type, name, typeLabel, count) => ({
    ...unused, id: name, componentType: type, displayName: name, typeLabel,
    dependencies: count === null ? null : Array.from({ length: count }, () => ({}))
  });
  const { nodes, calls } = await setup([
    makeItem(10000, "Bravo", "shared_keyvault", 10),
    makeItem(10000, "Charlie", "shared_sql", 0),
    makeItem(10000, "Alpha", "shared_commondataservice", 2),
    makeItem(10000, "Delta", null, null),
    makeItem(380, "Count", "Decimal", 0),
    makeItem(380, "Config", "JSON", 1)
  ]);
  const [variables, references] = nodes.items.children;
  const names = section => section.querySelectorAll("strong").map(node => node.textContent);
  const header = (section, name) => section.querySelectorAll("th").find(th => th.children[0]?.textContent.startsWith(name));
  const click = (section, name) => header(section, name).children[0].handlers.click();
  assert.deepEqual(names(references), ["Alpha", "Bravo", "Charlie", "Delta"]);
  click(references, "Component");
  assert.deepEqual(names(references), ["Delta", "Charlie", "Bravo", "Alpha"]);
  click(references, "Dependencies");
  assert.deepEqual(names(references), ["Charlie", "Alpha", "Bravo", "Delta"]);
  assert.equal(header(references, "Dependencies").attributes["aria-sort"], "ascending");
  assert.equal(header(references, "Component").attributes["aria-sort"], undefined);
  click(references, "Dependencies");
  assert.deepEqual(names(references), ["Bravo", "Alpha", "Charlie", "Delta"]);
  assert.equal(header(references, "Dependencies").attributes["aria-sort"], "descending");
  click(references, "Type");
  assert.ok(references.querySelectorAll("td").some(node => node.textContent === "shared_keyvault"));
  click(references, "Type");
  assert.deepEqual(names(references), ["Charlie", "Bravo", "Alpha", "Delta"]);
  assert.deepEqual(names(variables), ["Config", "Count"]);
  click(variables, "Type");
  assert.deepEqual(names(variables), ["Count", "Config"]);
  assert.equal(calls.length, 2, "sorting should not re-query Dataverse");
});
