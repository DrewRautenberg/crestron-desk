# desk

A SIMPL# Pro program for a Crestron RMC4 and a CH5 (HTML5) TSW-1070 touchpanel that switch a
desk between computers: an Extron SW USB series switcher (SW2 USB / SW4 USB) over RS-232 for the
keyboard and mouse, and two Crestron HD-MD4X1-4K-E HDMI switchers over the network, one per monitor.
One button sends the USB and both monitors to the same computer. A lighting page turns on
Home Assistant scenes.

```
src/Desk/        SIMPL# Pro program  -> Desk.cpz
  ControlSystem.cs         site settings, panel wiring
  DeskRouter.cs            what to switch: sources, None, monitors following the USB, docking (no Crestron deps)
  SignalWatcher.cs         debounces HDMI signal detection into dock / undock (no Crestron deps)
  ExtronSwUsb.cs           COM port driver: select, poll, online tracking
  ExtronSisParser.cs       parses switcher replies (no Crestron deps)
  HdmiSwitcher.cs          HD-MD4X1-4K-E driver: route, feedback, online tracking
  HomeAssistant.cs         turns on Home Assistant scenes over its REST API (no Crestron deps)
  Joins.cs                 join numbers, and decoding button presses
tests/Desk.Tests/  unit tests: parser, router, signal watcher, Home Assistant, joins (run on any machine)
ui/                        CH5 touchpanel      -> desk-panel.ch5z
docs/JOINS.md              join map
```

## Configure

Edit the constants at the top of `src/Desk/ControlSystem.cs`:

- `SwitcherComPort`: processor COM port the Extron is wired to (the RMC4 has one: COM 1)
- `UsbInputCount`: 2 for SW2 USB, 4 for SW4 USB
- `PanelIpId`: the panel's IP-ID (default 03)
- `XpanelIpId`: the web XPanel's IP-ID (default 04)
- `LeftVideoIpId` / `LeftVideoAddress`, `RightVideoIpId` / `RightVideoAddress`: the two
  HD-MD4X1-4K-E switchers (defaults: sw01 at 10.3.3.8 on IP-ID 05, sw02 at 10.3.3.9 on IP-ID 06).
  Set the same IP-ID on each switcher.
- `Sources`: the computers, with the Extron USB input and the HDMI input (the same on both
  switchers) each one uses, and the name shown on its button. `autoSelect: true` (set on the
  laptop dock) switches the desk to that source when its video signal appears.
- `HomeAssistantUrl`: Home Assistant's local address (default `http://10.3.1.10:8123`)
- `Scenes`: the scenes on the lighting page, at most 8: the name shown and the scene's entity ID.

**Lighting.** The bulb in the panel's top right opens a page with one button per scene. The lit
button is the listed scene turned on most recently, from anywhere: the program checks Home
Assistant every 30 s and right after a press. It needs a long-lived access token (in Home
Assistant: your profile, Security, Long-lived access tokens). The token is not in this repo; set
it on the processor console with `hatoken <token>`, which saves it in the processor's `user`
folder. Or upload it by SFTP as `user/desk-slot1-hatoken.txt` (for program slot 1): the
program picks it up within 30 s. `hatest` on the console checks the connection: a plain TCP connect to
Home Assistant, then a real request. If TCP gets no answer, something on the network or on the
Home Assistant host (a firewall such as `ufw`) is dropping the processor's traffic to port 8123. `hatoken` alone says
whether one is set, and `hatoken clear` removes it.

The gear in the panel's top right opens a settings page with each device's status and manual
video routing: any HDMI input, or none, on either monitor. A manual route stays until the next
source is selected or the USB changes.

**Switching on docking.** When the laptop dock's HDMI input gets a signal that holds for 3 s, the
desk switches to the laptop. When it has been gone for 10 s and the desk is still on the laptop,
the desk goes back to the desktop (whether or not the desktop shows a signal, since a sleeping
desktop has none). The signals a switcher reports as it comes online are taken as the starting
state, so restarting the program with the laptop docked doesn't count as docking. Turn it on or
off on the settings page; the choice is saved in the processor's `user` folder. Each source button
shows a dot when that computer has a video signal.

The panel's **None** button unroutes the USB and both monitors. The monitors follow the USB
switcher: selecting an input, or none, on the Extron's front panel switches the monitors too
(once the Extron has reported its input after startup). The program turns off each HD-MD's auto-switching so it can't change inputs by itself.
A video switcher that is offline is caught up when it comes back.

The panel class is `Tsw1070`. For another model change it in `InitializeSystem()` (for example
`Tsw770`, `Ts1070`).

## Wiring

RS-232, 9600 8-N-1, no flow control. Connect processor COM TX → Extron RX, RX → TX, and
ground → ground. Check the pinout of the switcher's captive-screw connector in its manual.

## Build

```sh
dotnet build src/Desk -c Release        # -> src/Desk/bin/Release/net10.0/Desk.cpz
dotnet test tests/Desk.Tests
cd ui && npm install && npm run archive         # -> ui/dist/desk-panel.ch5z
```

## Load

- Program: load `Desk.cpz` to a program slot with Crestron Toolbox, or use
  `progload` from the processor console.
- Panel: `PANEL_HOST=<panel ip> npm run deploy` (in `ui/`), or load the .ch5z with Toolbox.
  Set the panel's control system to the processor's IP address, IP-ID 03.
- In the processor's IP table, add IP-ID 03 for the panel.
- Web XPanel: `PROCESSOR_HOST=<processor ip> npm run deploy:xpanel` (in `ui/`) loads the same
  .ch5z onto the processor, which serves it to browsers. It connects as IP-ID 04
  (`XpanelIpId` in `ControlSystem.cs`, `XPANEL_IP_ID` in `ui/src/xpanel.js`).
  If the processor has authentication on, the browser must be signed in to it. When it isn't, or
  its sign-in has expired, the XPanel shows a sign-in prompt that opens the processor's login page
  in a new tab, and reconnects when you come back to it.

Test from the processor console: `usbselect 2` selects an Extron USB input (the monitors
follow), and `desksource 2` switches everything to source 2 (`desksource 0` for none).

## Extron SIS commands used

| Command | Reply             | Meaning                       |
|---------|-------------------|-------------------------------|
| `X!`    | `ChnX`            | Select input X (0 = none)     |
| `I`     | `ChnX InACT ...`  | Query current input (polled every 15 s) |
| `Q`     | `n.nn`            | Firmware version              |
| -       | `E01` `E10` `E13` | Bad input / command / value   |

The switcher is shown offline if it sends nothing for 40 s.
