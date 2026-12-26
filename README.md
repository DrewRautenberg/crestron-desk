# desk

A SIMPL# Pro program for a Crestron RMC4 and a CH5 (HTML5) TSW-1070 touchpanel that control an
Extron SW USB series switcher (SW2 USB / SW4 USB) over RS-232.

```
src/Desk/        SIMPL# Pro program  -> Desk.cpz
  ControlSystem.cs         site settings, panel wiring
  ExtronSwUsb.cs           COM port driver: select, poll, online tracking
  ExtronSisParser.cs       parses switcher replies (no Crestron deps)
  Joins.cs                 join numbers
tests/Desk.Tests/  parser unit tests
ui/                        CH5 touchpanel      -> desk-panel.ch5z
docs/JOINS.md              join map
```

## Configure

Edit the constants at the top of `src/Desk/ControlSystem.cs`:

- `SwitcherComPort`: processor COM port the Extron is wired to (the RMC4 has one: COM 1)
- `UsbInputCount`: 2 for SW2 USB, 4 for SW4 USB
- `PanelIpId`: the panel's IP-ID (default 03)
- `XpanelIpId`: the web XPanel's IP-ID (default 04)
- `InputNames`: labels shown on the buttons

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

Test the RS-232 link from the processor console: `usbselect 2`.

## Extron SIS commands used

| Command | Reply             | Meaning                       |
|---------|-------------------|-------------------------------|
| `X!`    | `ChnX`            | Select input X (0 = none)     |
| `I`     | `ChnX InACT ...`  | Query current input (polled every 15 s) |
| `Q`     | `n.nn`            | Firmware version              |
| -       | `E01` `E10` `E13` | Bad input / command / value   |

The switcher is shown offline if it sends nothing for 40 s.
