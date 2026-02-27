const test = require("node:test");
const assert = require("node:assert/strict");
const helpers = require("../../DataverseTools.Core/Commands/Templates/TemplateJsHelpers.js");

test("SecurityRoleMatrix: tokens normalizes and splits search input", () => {
  const tokens = helpers.tokens("  sales   manager ");
  assert.deepEqual(tokens, ["sales", "manager"]);
});

test("SecurityRoleMatrix: includesAll requires all query tokens", () => {
  assert.equal(helpers.includesAll("sales manager role", ["sales", "manager"]), true);
  assert.equal(helpers.includesAll("sales role", ["sales", "manager"]), false);
});
