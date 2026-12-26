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
    inputsEl.appendChild(noneBtn);   // always last, half width
    inputsEl.style.gridTemplateColumns = `repeat(${count}, 1fr) 0.5fr`;
  }

  // None: unroute the USB and both monitors.
  const noneBtn = document.createElement("button");
  noneBtn.className = "input none";
  noneBtn.innerHTML = `<span class="num">&times;</span><span class="name">None</span>`;
  noneBtn.addEventListener("click", () => pulse(J.digital.none));
  on("b", J.digital.none, (v) => noneBtn.classList.toggle("selected", !!v));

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

  // ---- Device status, shown on the settings screen ----
  const devices = {
    usb: { el: document.getElementById("usbDev"), online: false, input: 0, fw: "" },
    left: { el: document.getElementById("leftDev"), online: false, input: 0 },
    right: { el: document.getElementById("rightDev"), online: false, input: 0 },
  };

  function draw() {
    const usb = devices.usb;
    usb.el.classList.toggle("online", usb.online);
    usb.el.querySelector(".dev-detail").textContent = !usb.online ? "Offline"
      : [usb.input ? "Input " + usb.input : "No input", usb.fw && "FW " + usb.fw].filter(Boolean).join(" · ");

    for (const m of [devices.left, devices.right]) {
      m.el.classList.toggle("online", m.online);
      m.el.querySelector(".dev-detail").textContent = !m.online ? "Offline" : m.input ? "HDMI " + m.input : "No input";
    }

    // Dim the sources without USB, and flag the gear when anything is offline.
    document.body.classList.toggle("offline", !usb.online);
    const anyOffline = !usb.online || !devices.left.online || !devices.right.online;
    document.getElementById("openSettings").classList.toggle("warn", anyOffline);
  }

  on("b", J.digital.switcherOnline, (v) => { devices.usb.online = !!v; draw(); });
  on("n", J.analog.currentUsbInput, (v) => { devices.usb.input = v; draw(); });
  on("s", J.serial.firmwareVersion, (v) => { devices.usb.fw = v || ""; draw(); });
  on("b", J.digital.leftVideoOnline, (v) => { devices.left.online = !!v; draw(); });
  on("n", J.analog.leftVideoInput, (v) => { devices.left.input = v; draw(); });
  on("b", J.digital.rightVideoOnline, (v) => { devices.right.online = !!v; draw(); });
  on("n", J.analog.rightVideoInput, (v) => { devices.right.input = v; draw(); });
  on("s", J.serial.statusText, (t) => { document.getElementById("status").textContent = t; });
  draw();

  // ---- Settings screen ----
  const settings = document.getElementById("settings");
  const IDLE_CLOSE_MS = 60000;    // back to the sources if nobody touches the screen
  let idleTimer;
  const closeSettings = () => { settings.hidden = true; clearTimeout(idleTimer); };
  const touched = () => { clearTimeout(idleTimer); idleTimer = setTimeout(closeSettings, IDLE_CLOSE_MS); };

  document.getElementById("openSettings").addEventListener("click", () => { settings.hidden = false; touched(); });
  document.getElementById("closeSettings").addEventListener("click", closeSettings);
  settings.addEventListener("click", (e) => { if (e.target === settings) closeSettings(); else touched(); });

  document.getElementById("refresh").addEventListener("click", () => pulse(J.digital.refresh));
})();
