// Join numbers. Keep in step with src/Desk/Joins.cs and docs/JOINS.md.
window.JOINS = {
  digital: {
    inputSelectBase: 1,   // press: select input N = base + N - 1; feedback: input N selected
    disconnect: 9,
    refresh: 10,
    switcherOnline: 20,
  },
  analog: {
    currentInput: 1,
    inputCount: 2,
  },
  serial: {
    statusText: 1,
    firmwareVersion: 2,
    inputNameBase: 11,
  },
};
