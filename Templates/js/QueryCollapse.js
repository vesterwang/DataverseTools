(function (globalScope) {
  "use strict";

  function initialize(button, section, options) {
    if (!button || !section) {
      return null;
    }

    var settings = options || {};
    var expandedDisplay = settings.expandedDisplay || "block";
    var onExpanded = typeof settings.onExpanded === "function" ? settings.onExpanded : null;

    function setCollapsed(collapsed) {
      section.style.display = collapsed ? "none" : expandedDisplay;
      button.textContent = collapsed ? "+" : "-";
      button.setAttribute("aria-expanded", collapsed ? "false" : "true");
      button.title = collapsed ? "Expand query section" : "Collapse query section";

      if (!collapsed && onExpanded) {
        onExpanded();
      }
    }

    button.addEventListener("click", function () {
      var collapsed = section.style.display === "none";
      setCollapsed(!collapsed);
    });

    setCollapsed(false);

    return {
      setCollapsed: setCollapsed
    };
  }

  function initializeById(buttonId, sectionId, options) {
    return initialize(
      globalScope.document.getElementById(buttonId),
      globalScope.document.getElementById(sectionId),
      options);
  }

  var api = {
    initialize: initialize,
    initializeById: initializeById
  };

  if (typeof module !== "undefined" && module.exports) {
    module.exports = api;
  }

  globalScope.DataverseToolsQueryCollapse = api;
})(typeof globalThis !== "undefined" ? globalThis : window);

