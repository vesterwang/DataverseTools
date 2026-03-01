const test = require("node:test");
const assert = require("node:assert/strict");
const helpers = require("../../DataverseTools.Core/Commands/Templates/TemplateJsHelpers.js");

test("TemplateJsHelpers: escapeHtml escapes special characters", () => {
  const escaped = helpers.escapeHtml(`<tag attr="x">Tom & 'Jerry'</tag>`);
  assert.equal(escaped, "&lt;tag attr=&quot;x&quot;&gt;Tom &amp; &#39;Jerry&#39;&lt;/tag&gt;");
});

test("TemplateJsHelpers: matchesQuery supports negated clauses", () => {
  const compiled = helpers.compileSearchQuery("account !archive");
  assert.equal(helpers.matchesQuery(["active account"], compiled), true);
  assert.equal(helpers.matchesQuery(["archived account"], compiled), false);
});

test("TemplateJsHelpers: compileSearchQuery supports starts/ends/equals modes", () => {
  const compiled = helpers.compileSearchQuery("^acc %ing =exact");
  assert.equal(compiled.clauses.length, 3);
  assert.equal(compiled.clauses[0].alternatives[0].mode, "startsWith");
  assert.equal(compiled.clauses[1].alternatives[0].mode, "endsWith");
  assert.equal(compiled.clauses[2].alternatives[0].mode, "equals");
});

test("TemplateJsHelpers: compileSearchQuery ignores empty tokens", () => {
  const compiled = helpers.compileSearchQuery("   !   ,   ");
  assert.equal(compiled.clauses.length, 0);
});

test("TemplateJsHelpers: getPositivePatterns returns only positive alternatives", () => {
  const compiled = helpers.compileSearchQuery("abc !def ghi,jkl");
  const patterns = helpers.getPositivePatterns(compiled);
  assert.deepEqual(
    patterns.map(p => p.text),
    ["abc", "ghi", "jkl"]);
});

test("TemplateJsHelpers: highlightText handles startsWith/endsWith/equals", () => {
  assert.equal(
    helpers.highlightText("Account", [{ mode: "startsWith", text: "acc" }]),
    "<mark class=\"match\">Acc</mark>ount");
  assert.equal(
    helpers.highlightText("Testing", [{ mode: "endsWith", text: "ing" }]),
    "Test<mark class=\"match\">ing</mark>");
  assert.equal(
    helpers.highlightText("Exact", [{ mode: "equals", text: "exact" }]),
    "<mark class=\"match\">Exact</mark>");
});

test("TemplateJsHelpers: getActiveSources supports fallback FROM in SELECT-first query", () => {
  const query = "SELECT name FROM account";
  const sources = helpers.getActiveSources(query);
  assert.deepEqual(sources, [{ table: "account", name: "account" }]);
});

test("TemplateJsHelpers: detectSourceQualifier returns null when no qualifier", () => {
  assert.equal(helpers.detectSourceQualifier("SELECT accountid"), null);
});

test("TemplateJsHelpers: detectCompletionContext handles join/on/group/order/general", () => {
  assert.equal(helpers.detectCompletionContext("INNER JOIN acc"), "join");
  assert.equal(helpers.detectCompletionContext("ON a.accountid = b."), "on");
  assert.equal(helpers.detectCompletionContext("GROUP BY a.name"), "group");
  assert.equal(helpers.detectCompletionContext("ORDER BY a.name"), "order");
  assert.equal(helpers.detectCompletionContext("random text"), "general");
});

test("TemplateJsHelpers: truncateText returns original when below max", () => {
  assert.equal(helpers.truncateText("abc", 4), "abc");
  assert.equal(helpers.truncateText("", 4), "");
});

test("TemplateJsHelpers: normalizeFieldTypeName trims Type suffix", () => {
  assert.equal(helpers.normalizeFieldTypeName("LookupType"), "Lookup");
  assert.equal(helpers.normalizeFieldTypeName("Boolean"), "Boolean");
});

test("TemplateJsHelpers: tokens and includesAll are case insensitive across whitespace", () => {
  const result = helpers.tokens("  Sales   Manager  ");
  assert.deepEqual(result, ["sales", "manager"]);
  assert.equal(helpers.includesAll("sales manager role", result), true);
});
