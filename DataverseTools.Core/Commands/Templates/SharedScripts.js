(function () {
  window.DataverseToolsTemplate = window.DataverseToolsTemplate || {};

  if (window.DataverseToolsTemplate.requestShutdown) {
    return;
  }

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

  window.DataverseToolsTemplate.requestShutdown = requestShutdown;
})();
