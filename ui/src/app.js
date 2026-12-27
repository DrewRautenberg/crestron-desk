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
      btn.innerHTML = `<span class="sig" title="Video signal"></span><span class="num">${n}</span><span class="name">Source ${n}</span>`;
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
    on("b", J.digital.sourceSignalBase + n - 1, (signal) => {
      const btn = buttons[n - 1];
      if (btn) btn.classList.toggle("signal", !!signal);
    });
    on("s", J.serial.sourceNameBase + n - 1, (name) => {
      const btn = buttons[n - 1];
      if (btn && name) btn.querySelector(".name").textContent = name;
    });
  }

  // ---- Lights page: Home Assistant scenes ----
  const MAX_SCENES = 8;
  const scenesEl = document.getElementById("scenes");
  const sceneButtons = [];
  let activeScene = 0;
  const PENDING_MS = 4000;   // how long a pressed scene shows as pending without a reply

  function buildScenes(count) {
    scenesEl.innerHTML = "";
    sceneButtons.length = 0;
    for (let n = 1; n <= count; n++) {
      const btn = document.createElement("button");
      btn.className = "scene";
      btn.textContent = "Scene " + n;
      btn.addEventListener("click", () => {
        btn.classList.add("pending");
        clearTimeout(btn.pendingTimer);
        btn.pendingTimer = setTimeout(() => btn.classList.remove("pending"), PENDING_MS);
        pulse(J.digital.sceneSelectBase + n - 1);
      });
      scenesEl.appendChild(btn);
      sceneButtons.push(btn);
    }
    scenesEl.style.gridTemplateColumns = `repeat(${Math.min(count, count > 4 ? 3 : 4)}, 1fr)`;
    drawScenes();
  }

  function drawScenes() {
    sceneButtons.forEach((btn, i) => {
      const lit = i + 1 === activeScene;
      btn.classList.toggle("selected", lit);
      if (lit) { btn.classList.remove("pending"); clearTimeout(btn.pendingTimer); }
    });
  }

  on("n", J.analog.sceneCount, (count) => {
    if (count >= 0 && count <= MAX_SCENES && count !== sceneButtons.length) buildScenes(count);
  });
  on("n", J.analog.activeScene, (n) => { activeScene = n; drawScenes(); });
  for (let n = 1; n <= MAX_SCENES; n++) {
    on("s", J.serial.sceneNameBase + n - 1, (name) => {
      const btn = sceneButtons[n - 1];
      if (btn && name) btn.textContent = name;
    });
  }

  // ---- Settings page: device status and manual video routing ----
  const VIDEO_INPUTS = 4;   // HD-MD4X1-4K-E
  const usb = { el: document.getElementById("usbDev"), online: false, input: 0, fw: "" };
  const monitors = [
    { el: document.getElementById("leftDev"), online: false, input: 0,
      joins: { online: J.digital.leftVideoOnline, input: J.analog.leftVideoInput,
               selectBase: J.digital.leftVideoSelectBase, none: J.digital.leftVideoNone } },
    { el: document.getElementById("rightDev"), online: false, input: 0,
      joins: { online: J.digital.rightVideoOnline, input: J.analog.rightVideoInput,
               selectBase: J.digital.rightVideoSelectBase, none: J.digital.rightVideoNone } },
  ];

  // One button per HDMI input, then None. Each knows the input it routes (0 = none).
  for (const m of monitors) {
    const routes = m.el.querySelector(".routes");
    m.routeButtons = [];
    for (let n = 0; n <= VIDEO_INPUTS; n++) {
      const input = n === VIDEO_INPUTS ? 0 : n + 1;
      const btn = document.createElement("button");
      btn.className = "route" + (input === 0 ? " none" : "");
      btn.innerHTML = input === 0
        ? `<span class="num">&times;</span><span class="name">None</span>`
        : `<span class="num">${input}</span><span class="name"></span>`;
      btn.addEventListener("click", () => pulse(input === 0 ? m.joins.none : m.joins.selectBase + input - 1));
      btn.dataset.input = input;
      routes.appendChild(btn);
      m.routeButtons.push(btn);
    }
  }

  // Label each HDMI input with the computer plugged into it (same on both switchers).
  for (let n = 1; n <= VIDEO_INPUTS; n++) {
    on("s", J.serial.hdmiInputNameBase + n - 1, (name) => {
      for (const m of monitors) m.routeButtons[n - 1].querySelector(".name").textContent = name || "HDMI " + n;
    });
  }

  const ha = { el: document.getElementById("haDev"), online: false };

  function draw() {
    usb.el.classList.toggle("online", usb.online);
    usb.el.querySelector(".dev-detail").textContent = !usb.online ? "Offline"
      : [usb.input ? "Input " + usb.input : "No input", usb.fw && "FW " + usb.fw].filter(Boolean).join(" · ");

    for (const m of monitors) {
      m.el.classList.toggle("online", m.online);
      m.el.querySelector(".dev-detail").textContent = !m.online ? "Offline" : m.input ? "HDMI " + m.input : "No input";
      for (const btn of m.routeButtons) {
        btn.classList.toggle("selected", m.online && Number(btn.dataset.input) === m.input);
        btn.disabled = !m.online;
      }
    }

    ha.el.classList.toggle("online", ha.online);
    ha.el.querySelector(".dev-detail").textContent = ha.online ? "Connected" : "Offline";
    scenesEl.classList.toggle("offline", !ha.online);

    // Dim the sources without USB, and flag the gear when anything is offline.
    document.body.classList.toggle("offline", !usb.online);
    const anyOffline = !usb.online || !ha.online || monitors.some((m) => !m.online);
    document.getElementById("openSettings").classList.toggle("warn", anyOffline);
  }

  on("b", J.digital.switcherOnline, (v) => { usb.online = !!v; draw(); });
  on("n", J.analog.currentUsbInput, (v) => { usb.input = v; draw(); });
  on("s", J.serial.firmwareVersion, (v) => { usb.fw = v || ""; draw(); });
  for (const m of monitors) {
    on("b", m.joins.online, (v) => { m.online = !!v; draw(); });
    on("n", m.joins.input, (v) => { m.input = v; draw(); });
  }
  on("s", J.serial.statusText, (t) => { document.getElementById("status").textContent = t; });
  on("b", J.digital.homeAssistantOnline, (v) => { ha.online = !!v; draw(); });
  on("s", J.serial.homeAssistantStatus, (t) => { document.getElementById("haStatus").textContent = t || ""; });
  draw();

  // ---- Opening and closing the lights and settings pages ----
  const pages = [document.getElementById("lights"), document.getElementById("settings")];
  const IDLE_CLOSE_MS = 60000;    // back to the sources if nobody touches the screen
  let idleTimer;
  const closePages = () => { for (const p of pages) p.hidden = true; clearTimeout(idleTimer); };
  const touched = () => { clearTimeout(idleTimer); idleTimer = setTimeout(closePages, IDLE_CLOSE_MS); };
  const openPage = (page) => { closePages(); page.hidden = false; touched(); };

  document.getElementById("openLights").addEventListener("click", () => openPage(pages[0]));
  document.getElementById("openSettings").addEventListener("click", () => openPage(pages[1]));
  for (const p of pages) {
    p.querySelector(".back").addEventListener("click", closePages);
    p.addEventListener("click", touched);
  }

  document.getElementById("refresh").addEventListener("click", () => pulse(J.digital.refresh));

  // Switching on docking: the processor keeps the setting and reports it back.
  const autoSwitch = document.getElementById("autoSwitch");
  autoSwitch.addEventListener("click", () => pulse(J.digital.autoSwitch));
  on("b", J.digital.autoSwitch, (v) => {
    autoSwitch.classList.toggle("on", !!v);
    autoSwitch.setAttribute("aria-checked", v ? "true" : "false");
  });
})();
