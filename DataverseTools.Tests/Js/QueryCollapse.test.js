const test = require("node:test");
const assert = require("node:assert/strict");
const queryCollapse = require("../../DataverseTools.Core/Commands/Templates/QueryCollapse.js");

function createButton() {
  const handlers = {};
  const button = {
    textContent: "",
    title: "",
    attrs: {},
    addEventListener: (name, handler) => { handlers[name] = handler; },
    setAttribute: (name, value) => { button.attrs[name] = value; },
    click: () => handlers.click()
  };
  return button;
}

test("QueryCollapse: initialize toggles section visibility", () => {
  const button = createButton();
  const section = { style: { display: "" } };
  queryCollapse.initialize(button, section, { expandedDisplay: "grid" });

  assert.equal(section.style.display, "grid");
  button.click();
  assert.equal(section.style.display, "none");
  button.click();
  assert.equal(section.style.display, "grid");
});

test("QueryCollapse: initialize returns null when elements are missing", () => {
  assert.equal(queryCollapse.initialize(null, null, {}), null);
});

test("QueryCollapse: initializeById resolves elements from document", () => {
  const button = createButton();
  const section = { style: { display: "" } };
  const originalDocument = global.document;
  try {
    global.document = {
      getElementById: (id) => {
        if (id === "btn") {
          return button;
        }
        if (id === "panel") {
          return section;
        }
        return null;
      }
    };

    const api = queryCollapse.initializeById("btn", "panel", { expandedDisplay: "block" });
    assert.ok(api);
    assert.equal(section.style.display, "block");
    button.click();
    assert.equal(button.attrs["aria-expanded"], "false");
    assert.equal(button.title, "Expand query section");
    button.click();
    assert.equal(button.attrs["aria-expanded"], "true");
    assert.equal(button.title, "Collapse query section");
  } finally {
    global.document = originalDocument;
  }
});
