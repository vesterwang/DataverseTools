const test = require("node:test");
const assert = require("node:assert/strict");
const helpers = require("../../DataverseTools.Core/Commands/Templates/TemplateJsHelpers.js");

test("ErDiagram: normalizeCardinality maps ONE/MANY", () => {
  assert.equal(helpers.normalizeCardinality("one"), "1");
  assert.equal(helpers.normalizeCardinality("many"), "N");
  assert.equal(helpers.normalizeCardinality("1"), "1");
});

test("ErDiagram: normalizeFieldTypeName and truncateText keep labels readable", () => {
  assert.equal(helpers.normalizeFieldTypeName("StringType"), "String");
  assert.equal(helpers.normalizeFieldTypeName(""), "Unknown");
  assert.equal(helpers.truncateText("abcdef", 4), "abc…");
});
