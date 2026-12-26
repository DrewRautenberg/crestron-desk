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
      btn.innerHTML = `<span class="num">${n}</span><span class="name">Source ${n}</span>`;
      btn.addEventListener("click", () => pulse(J.digital.sourceSelectBase + n - 1));
      inputsEl.appendChild(btn);
      buttons.push(btn);
    }
  }

  buildButtons(2); // until the processor says otherwise

  on("n", J.analog.sourceCount, (count) => {
    if (count >= 1 && count <= MAX_INPUTS && count !== buttons.length) buildButtons(count);
  });

  // Feedback and names are subscribed for every possible input; subscriptions
  // look buttons up at call time, so they keep working after a rebuild.
  for (let n = 1; n <= MAX_INPUTS; n++) {
    on("b", J.digital.sourceSelectBase + n - 1, (selected) => {
      const btn = buttons[n - 1];
      if (btn) btn.classList.toggle("selected", !!selected);
    });
    on("s", J.serial.sourceNameBase + n - 1, (name) => {
      const btn = buttons[n - 1];
      if (btn && name) btn.querySelector(".name").textContent = name;
    });
  }

  on("b", J.digital.switcherOnline, (online) => {
    document.getElementById("conn").classList.toggle("online", !!online);
    document.getElementById("connText").textContent = online ? "USB: online" : "USB: offline";
    document.body.classList.toggle("offline", !online);
  });
  // Monitor switchers: online state and which HDMI input each one shows.
  const monitors = [
    { el: document.getElementById("leftMon"), online: J.digital.leftVideoOnline, input: J.analog.leftVideoInput },
    { el: document.getElementById("rightMon"), online: J.digital.rightVideoOnline, input: J.analog.rightVideoInput },
  ];
  for (const m of monitors) {
    const label = m.el.dataset.label;
    let online = false, input = 0;
    const draw = () => {
      m.el.classList.toggle("online", online);
      m.el.querySelector(".text").textContent =
        `${label}: ${online ? (input ? "HDMI " + input : "no input") : "offline"}`;
    };
    on("b", m.online, (v) => { online = !!v; draw(); });
    on("n", m.input, (v) => { input = v; draw(); });
    draw();
  }

  on("s", J.serial.statusText, (t) => { document.getElementById("status").textContent = t; });
  on("s", J.serial.firmwareVersion, (v) => { document.getElementById("fw").textContent = v ? "FW " + v : ""; });

  document.getElementById("refresh").addEventListener("click", () => pulse(J.digital.refresh));
  document.getElementById("disconnect").addEventListener("click", () => pulse(J.digital.disconnect));
})();
