// Connects to the processor when this page runs in a browser (web XPanel).
// On a touchpanel isActive is false and the panel's own connection is used instead.
// Must load before CrComLib. The IP-ID must match XpanelIpId in src/Desk/ControlSystem.cs.
(function () {
  "use strict";
  const XPANEL_IP_ID = "0x04";

  const lib = window.WebXPanel;
  if (!lib) return;
  const { WebXPanel, isActive, WebXPanelEvents } = lib.getWebXPanel(!lib.runsInContainerApp());
  if (!isActive) return;

  // When the processor has authentication on and this browser isn't signed in (or its sign-in
  // expired), the library can't get a connection token and reports NOT_AUTHORIZED.
  WebXPanel.addEventListener((WebXPanelEvents && WebXPanelEvents.NOT_AUTHORIZED) || "NOT_AUTHORIZED",
    ({ detail }) => showSignIn(detail && detail.redirectTo));

  // host defaults to the server the page came from: the processor.
  WebXPanel.initialize({ ipId: XPANEL_IP_ID });

  // The processor's login page always lands on its own device page afterwards, so it opens in a
  // new tab and this page reloads (and connects) when you come back to it.
  function showSignIn(redirectTo) {
    if (document.getElementById("signIn")) return;
    let loginUrl = "/userlogin.html";
    try {
      const u = new URL(redirectTo, location.href);
      if (u.origin === location.origin) loginUrl = u.href;   // only ever the processor's own page
    } catch (e) { /* keep the default */ }

    const el = document.createElement("div");
    el.id = "signIn";
    el.className = "signin";
    el.innerHTML =
      '<div class="panel">' +
      "<h1>Sign in to the processor</h1>" +
      '<p class="status">This panel can\'t connect until this browser is signed in to the processor. ' +
      "Sign in on the tab that opens, then come back here.</p>" +
      '<button class="small">Sign in</button>' +
      "</div>";
    document.body.appendChild(el);

    let left = false;
    const back = () => { if (left && document.visibilityState === "visible") location.reload(); };
    window.addEventListener("blur", () => { left = true; });
    document.addEventListener("visibilitychange", () => { if (document.visibilityState === "hidden") left = true; else back(); });
    window.addEventListener("focus", back);

    el.querySelector("button").addEventListener("click", () => window.open(loginUrl, "_blank"));
  }
})();
