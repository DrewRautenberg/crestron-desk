(function () {
  "use strict";
  const J = window.JOINS;
  const Cr = window.CrComLib;
  const MAX_INPUTS = 4;

  const inputsEl = document.getElementById("inputs");
  const buttons = [];

  // Joins are passed to CrComLib as strings.
  const pulse = (join) => {
    Cr.publishEvent("b", String(join), true);
    Cr.publishEvent("b", String(join), false);
  };
  const on = (type, join, fn) => Cr.subscribeState(type, String(join), fn);

  function buildButtons(count) {
    inputsEl.innerHTML = "";
    buttons.length = 0;
    for (let n = 1; n <= count; n++) {
      const btn = document.createElement("button");
      btn.className = "input";
      btn.innerHTML = `<span class="num">${n}</span><span class="name">Input ${n}</span>`;
      btn.addEventListener("click", () => pulse(J.digital.inputSelectBase + n - 1));
      inputsEl.appendChild(btn);
      buttons.push(btn);
    }
  }

  buildButtons(2); // until the processor says otherwise

  on("n", J.analog.inputCount, (count) => {
    if (count >= 1 && count <= MAX_INPUTS && count !== buttons.length) buildButtons(count);
  });

  // Feedback and names are subscribed for every possible input; subscriptions
  // look buttons up at call time, so they keep working after a rebuild.
  for (let n = 1; n <= MAX_INPUTS; n++) {
    on("b", J.digital.inputSelectBase + n - 1, (selected) => {
      const btn = buttons[n - 1];
      if (btn) btn.classList.toggle("selected", !!selected);
    });
    on("s", J.serial.inputNameBase + n - 1, (name) => {
      const btn = buttons[n - 1];
      if (btn && name) btn.querySelector(".name").textContent = name;
    });
  }

  on("b", J.digital.switcherOnline, (online) => {
    document.getElementById("conn").classList.toggle("online", !!online);
    document.getElementById("connText").textContent = online ? "Online" : "Offline";
    document.body.classList.toggle("offline", !online);
  });
  on("s", J.serial.statusText, (t) => { document.getElementById("status").textContent = t; });
  on("s", J.serial.firmwareVersion, (v) => { document.getElementById("fw").textContent = v ? "FW " + v : ""; });

  document.getElementById("refresh").addEventListener("click", () => pulse(J.digital.refresh));
  document.getElementById("disconnect").addEventListener("click", () => pulse(J.digital.disconnect));
})();
