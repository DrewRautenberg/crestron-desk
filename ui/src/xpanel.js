// Connects to the processor when this page runs in a browser (web XPanel).
// On a touchpanel isActive is false and the panel's own connection is used instead.
// Must load before CrComLib. The IP-ID must match XpanelIpId in src/Desk/ControlSystem.cs.
(function () {
  "use strict";
  const XPANEL_IP_ID = "0x04";

  const lib = window.WebXPanel;
  if (!lib) return;
  const { WebXPanel, isActive } = lib.getWebXPanel(!lib.runsInContainerApp());
  if (isActive) {
    // host defaults to the server the page came from: the processor.
    WebXPanel.initialize({ ipId: XPANEL_IP_ID });
  }
})();
