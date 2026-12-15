const test = require("node:test");
const assert = require("node:assert/strict");
const { compareSchema, filterComparison, formatProperties, summarizeComparison, toCsv } = require("../../Templates/js/SchemaCompareTemplate.js");

const column = (name, properties) => ({ category: "Column", name, properties });

test("groups every changed property of a matching field in one row", () => {
  const left = [column("Revenue", { type: "Money", requiredLevel: "None", maxLength: null })];
  const right = [column("revenue", { type: "Decimal", requiredLevel: "None", maxLength: 0 })];

  const rows = compareSchema(left, right);
  assert.equal(rows.length, 1);
  assert.equal(rows[0].result, "changed");
  assert.equal(formatProperties(rows[0], "left"), "Type: Money\nMax Length: Not set");
  assert.equal(formatProperties(rows[0], "right"), "Type: Decimal\nMax Length: 0");
});

test("reports one-sided items once and does not pair relationships with columns", () => {
  const properties = { type: "Lookup", displayName: "Parent", schemaName: "ParentColumn" };
  const left = [column("parent", properties)];
  const relationshipProperties = { type: "One-to-many" };
  const right = [{ category: "Relationship", name: "parent", properties: relationshipProperties }];

  const rows = compareSchema(left, right);
  assert.deepEqual(rows.map(({ category, schemaName, result }) => ({ category, schemaName, result })), [
    { category: "Column", schemaName: "ParentColumn", result: "left-only" },
    { category: "Relationship", schemaName: "parent", result: "right-only" }
  ]);
  assert.equal(formatProperties(rows[0], "left"), "Type: Lookup\nDisplay Name: Parent\nSchema Name: ParentColumn");
  assert.equal(formatProperties(rows[0], "right"), "Not present");
  assert.equal(formatProperties(rows[1], "left"), "Not present");
  assert.equal(formatProperties(rows[1], "right"), "Type: One-to-many");
});

test("keeps the original Env1 display name and shows both labels in the change details", () => {
  const left = [column("reference", { displayName: "Old label", schemaName: "Reference" })];
  const right = [column("reference", { displayName: "New label", schemaName: "reference" })];

  const [row] = compareSchema(left, right);
  assert.equal(row.displayName, "Old label");
  assert.equal(row.schemaName, "Reference -> reference");
  assert.match(formatProperties(row, "left"), /Display Name: Old label/);
  assert.match(formatProperties(row, "right"), /Display Name: New label/);
});

test("uses Env2's display name for Env2-only rows but does not replace a blank Env1 label", () => {
  const left = [column("paired", { displayName: null, schemaName: "Paired" })];
  const right = [
    column("paired", { displayName: "New label", schemaName: "Paired" }),
    column("right_only", { displayName: "Env2 only", schemaName: "Right_Only" })
  ];

  assert.deepEqual(compareSchema(left, right).map(row => [row.schemaName, row.displayName]),
    [["Paired", ""], ["Right_Only", "Env2 only"]]);
});

test("combines selected summary statuses with item types and shows none when all tabs are off", () => {
  const leftColumn = { category: "Column", result: "left-only" };
  const leftRelationship = { category: "Relationship", result: "left-only" };
  const rightRelationship = { category: "Relationship", result: "right-only" };
  const leftTable = { category: "Table", result: "left-only" };
  const changedColumn = { category: "Column", result: "changed" };
  const unchangedColumn = { category: "Column", result: "unchanged" };
  const rows = [leftColumn, leftRelationship, rightRelationship, leftTable, changedColumn, unchangedColumn];
  const types = new Set(["Column", "Relationship"]);

  assert.deepEqual(filterComparison(rows, types, new Set(["left-only", "right-only"])),
    [leftColumn, leftRelationship, rightRelationship]);
  assert.deepEqual(filterComparison(rows, types, new Set(["left-only", "right-only", "changed"])),
    [leftColumn, leftRelationship, rightRelationship, changedColumn]);
  assert.deepEqual(filterComparison(rows, new Set(["Column"]), new Set(["left-only", "unchanged"])),
    [leftColumn, unchangedColumn]);
  assert.deepEqual(filterComparison(rows, types, new Set()), []);
});

test("searches either side of display and schema names and combines both searches with status", () => {
  const left = [column("reference", { displayName: "Legacy Ref", schemaName: "Legacy_Reference" })];
  const right = [
    column("reference", { displayName: "Current Ref", schemaName: "Current_Reference" }),
    column("other", { displayName: "Current Ref Archive", schemaName: "Archive" })
  ];
  const rows = compareSchema(left, right);
  const types = new Set(["Column"]);
  const names = { displayName: "  CURRENT REF ", schemaName: "legacy_ref" };
  const found = filterComparison(rows, types, new Set(["changed", "right-only"]), names);

  assert.deepEqual(found.map(row => row.schemaName), ["Legacy_Reference -> Current_Reference"]);
  assert.deepEqual(filterComparison(rows, types, new Set(["right-only"]), names), []);
});

test("finds both cross-environment name mismatch patterns without merging different logical names", () => {
  const named = (logicalName, displayName, schemaName) => column(logicalName, { displayName, schemaName });
  const left = [
    named("dev_reference", "Reference", "Dev_Reference"),
    named("dev_amount", "Amount", "Dev_Amount"),
    named("title", "Old title", "Title"),
    named("unchanged", "Unchanged", "Unchanged"),
    named("no_label", null, "MissingLabel"),
    named("local_one", "Local duplicate", "Local_One"),
    named("local_two", "Local duplicate", "Local_Two")
  ];
  const right = [
    named("test_reference", "Reference", "Test_Reference"),
    named("test_amount", "Amount", "Test_Amount"),
    named("title", "New title", "Title"),
    named("unchanged", "Unchanged", "Unchanged"),
    named("right_label", "Has a label", "MissingLabel")
  ];
  const rows = compareSchema(left, right);
  const types = new Set(["Column"]);
  const statuses = new Set(["left-only", "right-only", "changed", "unchanged"]);

  assert.deepEqual(filterComparison(rows, types, statuses, { sharedName: "displayName" })
    .map(row => [row.schemaName, row.result]), [
    ["Dev_Amount", "left-only"], ["Test_Amount", "right-only"],
    ["Dev_Reference", "left-only"], ["Test_Reference", "right-only"]
  ]);
  assert.deepEqual(filterComparison(rows, types, statuses, { sharedName: "schemaName" })
    .map(row => [row.displayName, row.result]), [["Old title", "changed"]]);
});

test("classifies changed rows by their own names, not another field's matching label", () => {
  const named = (logicalName, displayName, schemaName) => column(logicalName, { displayName, schemaName });
  const left = [
    named("description", "Description", "Description"),
    named("need", "Need", "Need"),
    named("budget", "Budget", "Budget")
  ];
  const right = [
    named("description", "Need", "Description"),
    named("need", "Need Code", "Need"),
    named("budget", "Budget", "budget")
  ];
  const rows = compareSchema(left, right);
  const types = new Set(["Column"]);
  const statuses = new Set(["changed"]);

  assert.deepEqual(filterComparison(rows, types, statuses, { sharedName: "displayName" })
    .map(row => row.schemaName), ["Budget -> budget"]);
  assert.deepEqual(filterComparison(rows, types, statuses, { sharedName: "schemaName" })
    .map(row => row.schemaName), ["Description", "Need"]);
});

test("shows full property details for items in the Unchanged tab", () => {
  const columns = [column("amount", { type: "Money", requiredLevel: "None" })];
  const [item] = compareSchema(columns, columns);

  assert.equal(item.result, "unchanged");
  assert.equal(formatProperties(item, "left"), "Type: Money\nRequired Level: None");
});

test("sorts filtered rows by either name in both directions, with unnamed values last", () => {
  const rows = compareSchema([
    column("zebra", { displayName: "Alpha", schemaName: "Zebra" }),
    column("apple", { displayName: "Beta", schemaName: "Apple" }),
    column("no_label", { displayName: null, schemaName: "Middle" }),
    column("exclude", { displayName: "Aardvark", schemaName: "Excluded" })
  ], [column("exclude", { displayName: "Aardvark", schemaName: "Excluded" })]);
  const types = new Set(["Column"]);
  const statuses = new Set(["left-only"]);
  const order = (key, direction) => filterComparison(rows, types, statuses, {}, { key, direction })
    .map(row => row.schemaName);

  assert.deepEqual(order("displayName", 1), ["Zebra", "Apple", "Middle"]);
  assert.deepEqual(order("displayName", -1), ["Apple", "Zebra", "Middle"]);
  assert.deepEqual(order("schemaName", 1), ["Apple", "Middle", "Zebra"]);
  assert.deepEqual(order("schemaName", -1), ["Zebra", "Middle", "Apple"]);
});

test("exports quoted multiline data and preserves labels as text in spreadsheets", () => {
  const csv = toCsv(["Display Name", 'Test, "QA"'], [['=1+1', 'Name: "A"\nValue: 2']]);
  assert.equal(csv, `"Display Name","Test, ""QA"""\r\n"'=1+1","Name: ""A""\nValue: 2"`);
});

test("summarizes each item once even when several of its properties changed", () => {
  const left = [column("amount", { type: "Money", requiredLevel: "None" }), column("left", {}), column("shared", {})];
  const right = [column("amount", { type: "Decimal", requiredLevel: "Required" }), column("right", {}), column("shared", {})];
  const items = compareSchema(left, right);

  assert.deepEqual(summarizeComparison(items, new Set(["Column"])), {
    changed: 1, "left-only": 1, "right-only": 1, unchanged: 1, total: 4
  });
});

test("recounts every summary tab for the selected item types", () => {
  const left = [column("amount", { type: "Money" }), { category: "Relationship", name: "parent", properties: {} }];
  const right = [column("amount", { type: "Decimal" }), column("source", {})];
  const items = compareSchema(left, right);

  assert.deepEqual(summarizeComparison(items, new Set(["Column", "Relationship"])), {
    changed: 1, "left-only": 1, "right-only": 1, unchanged: 0, total: 3
  });
  assert.deepEqual(summarizeComparison(items, new Set(["Column"])), {
    changed: 1, "left-only": 0, "right-only": 1, unchanged: 0, total: 2
  });
  assert.deepEqual(summarizeComparison(items, new Set(["Relationship"])), {
    changed: 0, "left-only": 1, "right-only": 0, unchanged: 0, total: 1
  });
  assert.deepEqual(summarizeComparison(items, new Set()), {
    changed: 0, "left-only": 0, "right-only": 0, unchanged: 0, total: 0
  });
});

test("compares choice values and labels without treating matching arrays as changes", () => {
  const choices = [{ value: 1, label: "Active" }];
  const left = [column("statecode", { choices })];
  assert.equal(compareSchema(left, [column("statecode", { choices: [{ value: 1, label: "Active" }] })])[0].result, "unchanged");
  assert.equal(compareSchema(left, [column("statecode", { choices: [{ value: 2, label: "Active" }] })])[0].result, "changed");
});
