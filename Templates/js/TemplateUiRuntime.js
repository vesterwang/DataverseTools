(function (globalScope) {
  "use strict";

  function registerBeforeUnloadShutdown(endpoint) {
    globalScope.addEventListener("beforeunload", function () {
      if (globalScope.DataverseToolsTemplate && globalScope.DataverseToolsTemplate.requestShutdown) {
        globalScope.DataverseToolsTemplate.requestShutdown(endpoint, true);
      }
    });
  }

  async function shutdownAndClose(endpoint) {
    if (globalScope.DataverseToolsTemplate && globalScope.DataverseToolsTemplate.requestShutdown) {
      await globalScope.DataverseToolsTemplate.requestShutdown(endpoint, false);
    }

    if (globalScope.close) {
      globalScope.close();
    }
  }

  var runtime = {
    registerBeforeUnloadShutdown: registerBeforeUnloadShutdown,
    shutdownAndClose: shutdownAndClose
  };

  if (typeof module !== "undefined" && module.exports) {
    module.exports = runtime;
  }

  globalScope.DataverseToolsTemplateUi = runtime;
})(typeof globalThis !== "undefined" ? globalThis : window);

