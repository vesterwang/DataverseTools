const test = require("node:test");
const assert = require("node:assert/strict");
const runtime = require("../../DataverseTools.Core/Commands/Templates/TemplateUiRuntime.js");

test("TemplateUiRuntime: registerBeforeUnloadShutdown delegates to shared shutdown helper", async () => {
  let beforeUnloadHandler = null;
  let shutdownCalled = false;

  const originalAddEventListener = global.addEventListener;
  const originalTemplate = global.DataverseToolsTemplate;
  try {
    global.addEventListener = (name, handler) => {
      if (name === "beforeunload") {
        beforeUnloadHandler = handler;
      }
    };
    global.DataverseToolsTemplate = {
      requestShutdown: async () => { shutdownCalled = true; }
    };

    runtime.registerBeforeUnloadShutdown("/api/shutdown");
    assert.ok(beforeUnloadHandler);
    await beforeUnloadHandler();
    assert.equal(shutdownCalled, true);
  } finally {
    global.addEventListener = originalAddEventListener;
    global.DataverseToolsTemplate = originalTemplate;
  }
});

test("TemplateUiRuntime: shutdownAndClose requests shutdown then closes window", async () => {
  let shutdownEndpoint = null;
  let closeCalled = false;

  const originalTemplate = global.DataverseToolsTemplate;
  const originalClose = global.close;
  try {
    global.DataverseToolsTemplate = {
      requestShutdown: async (endpoint) => { shutdownEndpoint = endpoint; }
    };
    global.close = () => { closeCalled = true; };

    await runtime.shutdownAndClose("/api/shutdown");
    assert.equal(shutdownEndpoint, "/api/shutdown");
    assert.equal(closeCalled, true);
  } finally {
    global.DataverseToolsTemplate = originalTemplate;
    global.close = originalClose;
  }
});

test("TemplateUiRuntime: shutdownAndClose still closes when shutdown helper is unavailable", async () => {
  let closeCalled = false;
  const originalTemplate = global.DataverseToolsTemplate;
  const originalClose = global.close;
  try {
    global.DataverseToolsTemplate = null;
    global.close = () => { closeCalled = true; };

    await runtime.shutdownAndClose("/api/shutdown");
    assert.equal(closeCalled, true);
  } finally {
    global.DataverseToolsTemplate = originalTemplate;
    global.close = originalClose;
  }
});
