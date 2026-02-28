const test = require("node:test");
const assert = require("node:assert/strict");
const helpers = require("../../DataverseTools.Core/Commands/Templates/TemplateJsHelpers.js");

test("FastSearch: getActiveSources extracts tables and aliases", () => {
  const query = "FROM account a INNER JOIN contact c ON c.parentcustomerid = a.accountid SELECT a.name";
  const sources = helpers.getActiveSources(query);
  assert.deepEqual(
    sources,
    [
      { table: "account", name: "a" },
      { table: "account", name: "account" },
      { table: "contact", name: "c" }
    ]);
});

test("FastSearch: detect completion qualifiers and context", () => {
  assert.equal(helpers.detectSourceQualifier("SELECT a."), "a");
  assert.equal(helpers.detectCompletionContext("FROM acc"), "from");
  assert.equal(helpers.detectCompletionContext("WHERE a."), "where");
});

test("FastSearch: getCompletionTokenPrefix tracks alias token for replacement", () => {
  assert.equal(helpers.getCompletionTokenPrefix("SELECT a."), "a.");
  assert.equal(helpers.getCompletionTokenPrefix("WHERE a.acc"), "a.acc");
  assert.equal(helpers.getCompletionTokenPrefix("SELECT "), "");
});

test("FastSearch: unqualified field suggestions are disabled when qualifier exists", () => {
  assert.equal(helpers.shouldIncludeUnqualifiedFieldSuggestions(null), true);
  assert.equal(helpers.shouldIncludeUnqualifiedFieldSuggestions(""), true);
  assert.equal(helpers.shouldIncludeUnqualifiedFieldSuggestions("a"), false);
});
