# desk

A SIMPL# Pro program for a Crestron RMC4 and a CH5 (HTML5) TSW-1070 touchpanel that switch a
desk between computers: an Extron SW USB series switcher (SW2 USB / SW4 USB) over RS-232 for the
keyboard and mouse, and two Crestron HD-MD4X1-4K-E HDMI switchers over the network, one per monitor.
One button sends the USB and both monitors to the same computer.

```
src/Desk/        SIMPL# Pro program  -> Desk.cpz
  ControlSystem.cs         site settings, panel wiring
  DeskRouter.cs            what to switch: sources, None, monitors following the USB, docking (no Crestron deps)
  SignalWatcher.cs         debounces HDMI signal detection into dock / undock (no Crestron deps)
  ExtronSwUsb.cs           COM port driver: select, poll, online tracking
  ExtronSisParser.cs       parses switcher replies (no Crestron deps)
  HdmiSwitcher.cs          HD-MD4X1-4K-E driver: route, feedback, online tracking
  Joins.cs                 join numbers, and decoding button presses
tests/Desk.Tests/  unit tests: parser, router, signal watcher, joins (run on any machine)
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
dotnet build src/Desk -c Release        # -> src/Desk/bin/Release/net8.0/Desk.cpz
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
