const test = require("node:test");
const assert = require("node:assert/strict");
const helpers = require("../../DataverseTools.Core/Commands/Templates/TemplateJsHelpers.js");

test("MetadataExplorer: compileSearchQuery parses positive and negated clauses", () => {
  const compiled = helpers.compileSearchQuery("account !inactive ^cont");
  assert.equal(compiled.clauses.length, 3);
  assert.equal(compiled.clauses[0].negated, false);
  assert.equal(compiled.clauses[1].negated, true);
  assert.equal(compiled.clauses[2].alternatives[0].mode, "startsWith");
});

test("MetadataExplorer: matchesQuery and highlightText work for search UX", () => {
  const compiled = helpers.compileSearchQuery("cont");
  assert.equal(helpers.matchesQuery(["Contoso Account"], compiled), true);
  assert.equal(helpers.matchesQuery(["Fabrikam"], compiled), false);

  const patterns = helpers.getPositivePatterns(compiled);
  const highlighted = helpers.highlightText("Contoso", patterns);
  assert.equal(highlighted, "<mark class=\"match\">Cont</mark>oso");
});
