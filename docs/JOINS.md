# Join map

Defined in `src/Desk/Joins.cs` and `ui/src/joins.js`. Change both together.

A source is a computer on the desk (see `Sources` in `ControlSystem.cs`). Selecting one switches
the Extron USB and both monitor switchers to it.

| Type    | Join  | Direction        | Meaning                                                  |
|---------|-------|------------------|----------------------------------------------------------|
| Digital | 1–4   | panel → program  | Press: select source N (USB and both monitors)           |
| Digital | 1–4   | program → panel  | Source N is selected (USB and every online monitor on it) |
| Digital | 9     | panel → program  | Press: None, unroute the USB (`0!`) and both monitors    |
| Digital | 9     | program → panel  | None is selected (nothing routed on USB or any online monitor) |
| Digital | 10    | panel → program  | Press: refresh the USB switcher (query input, firmware)  |
| Digital | 20    | program → panel  | Extron USB switcher is responding on RS-232              |
| Digital | 21    | program → panel  | Left monitor switcher (sw01) is online                   |
| Digital | 22    | program → panel  | Right monitor switcher (sw02) is online                  |
| Digital | 23    | program → panel  | Home Assistant answers with the saved token              |
| Digital | 31–34 | panel → program  | Press: route HDMI input N to the left monitor            |
| Digital | 35    | panel → program  | Press: route nothing to the left monitor                 |
| Digital | 41–44 | panel → program  | Press: route HDMI input N to the right monitor           |
| Digital | 45    | panel → program  | Press: route nothing to the right monitor                |
| Digital | 50    | panel → program  | Press: turn switching on docking on or off               |
| Digital | 50    | program → panel  | Switching on docking is on                               |
| Digital | 51–54 | program → panel  | Source N has a video signal (on either monitor switcher) |
| Digital | 61–68 | panel → program  | Press: turn on Home Assistant scene N                    |
| Analog  | 1     | program → panel  | Current USB input (0 = none)                             |
| Analog  | 2     | program → panel  | Number of sources                                        |
| Analog  | 3     | program → panel  | HDMI input on the left monitor (0 = none)                |
| Analog  | 4     | program → panel  | HDMI input on the right monitor (0 = none)               |
| Analog  | 5     | program → panel  | Number of scenes                                         |
| Analog  | 6     | program → panel  | Scene activated last, from anywhere (0 = none)           |
| Serial  | 1     | program → panel  | Status text                                              |
| Serial  | 2     | program → panel  | USB switcher firmware version                            |
| Serial  | 3     | program → panel  | Home Assistant status text                               |
| Serial  | 11–14 | program → panel  | Source N name                                            |
| Serial  | 21–24 | program → panel  | Source on HDMI input N (both switchers), or empty        |
| Serial  | 31–38 | program → panel  | Scene N name                                             |

The manual video buttons light from analog 3 and 4, the switchers' own route feedback.
