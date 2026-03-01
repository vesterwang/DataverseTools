(function () {
  window.DataverseToolsTemplate = window.DataverseToolsTemplate || {};
  const version = __DVT_VERSION_JSON__;

  let shutdownRequested = false;

  async function requestShutdown(endpoint, preferBeacon) {
    if (shutdownRequested) {
      return;
    }

    shutdownRequested = true;
    if (preferBeacon && navigator.sendBeacon) {
      const payload = new Blob(["{}"], { type: "application/json" });
      navigator.sendBeacon(endpoint, payload);
      return;
    }

    try {
      await fetch(endpoint, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: "{}",
        keepalive: true
      });
    } catch {
    }
  }

  function ensureFooter() {
    if (!document || !document.body) {
      return;
    }

    const existingFooter = document.querySelector('.dvt-footer');
    if (existingFooter) {
      existingFooter.textContent = `DataverseTools (DVT) - ${version}`;
      return;
    }

    const footer = document.createElement('div');
    footer.className = 'dvt-footer';
    footer.textContent = `DataverseTools (DVT) - ${version}`;
    document.body.appendChild(footer);
  }

  if (!window.DataverseToolsTemplate.requestShutdown) {
    window.DataverseToolsTemplate.requestShutdown = requestShutdown;
  }

  window.DataverseToolsTemplate.version = version;
  window.DataverseToolsTemplate.ensureFooter = ensureFooter;
  ensureFooter();
})();
