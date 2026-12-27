// Join numbers. Keep in step with src/Desk/Joins.cs and docs/JOINS.md.
window.JOINS = {
  digital: {
    sourceSelectBase: 1,  // press: select source N = base + N - 1; feedback: source N selected
    none: 9,              // press: unroute USB and both monitors; feedback: nothing routed
    refresh: 10,
    switcherOnline: 20,   // Extron USB switcher
    leftVideoOnline: 21,
    rightVideoOnline: 22,
    homeAssistantOnline: 23,
    leftVideoSelectBase: 31,  // press: route HDMI input N to the left monitor = base + N - 1
    leftVideoNone: 35,
    rightVideoSelectBase: 41,
    rightVideoNone: 45,
    autoSwitch: 50,           // press: toggle switching on docking; feedback: it's on
    sourceSignalBase: 51,     // feedback: source N has a video signal
    sceneSelectBase: 61,      // press: turn on Home Assistant scene N = base + N - 1
  },
  analog: {
    currentUsbInput: 1,
    sourceCount: 2,
    leftVideoInput: 3,
    rightVideoInput: 4,
    sceneCount: 5,
    activeScene: 6,           // scene used last, from anywhere (0 = none)
  },
  serial: {
    statusText: 1,
    firmwareVersion: 2,
    homeAssistantStatus: 3,
    sourceNameBase: 11,
    hdmiInputNameBase: 21,    // what HDMI input N is plugged into, or ""
    sceneNameBase: 31,
  },
};
