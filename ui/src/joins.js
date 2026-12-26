// Join numbers. Keep in step with src/Desk/Joins.cs and docs/JOINS.md.
window.JOINS = {
  digital: {
    sourceSelectBase: 1,  // press: select source N = base + N - 1; feedback: source N selected
    none: 9,              // press: unroute USB and both monitors; feedback: nothing routed
    refresh: 10,
    switcherOnline: 20,   // Extron USB switcher
    leftVideoOnline: 21,
    rightVideoOnline: 22,
  },
  analog: {
    currentUsbInput: 1,
    sourceCount: 2,
    leftVideoInput: 3,
    rightVideoInput: 4,
  },
  serial: {
    statusText: 1,
    firmwareVersion: 2,
    sourceNameBase: 11,
  },
};
