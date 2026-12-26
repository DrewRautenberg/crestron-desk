# Join map

Defined in `src/Desk/Joins.cs` and `ui/src/joins.js`. Change both together.

| Type    | Join  | Direction        | Meaning                                    |
|---------|-------|------------------|--------------------------------------------|
| Digital | 1–4   | panel → program  | Press: select input N                      |
| Digital | 1–4   | program → panel  | Input N is selected                        |
| Digital | 9     | panel → program  | Press: disconnect all inputs (`0!`)        |
| Digital | 10    | panel → program  | Press: refresh (query input and firmware)  |
| Digital | 20    | program → panel  | Switcher is responding on RS-232           |
| Analog  | 1     | program → panel  | Current input (0 = none)                   |
| Analog  | 2     | program → panel  | Number of inputs (2 or 4)                  |
| Serial  | 1     | program → panel  | Status text                                |
| Serial  | 2     | program → panel  | Switcher firmware version                  |
| Serial  | 11–14 | program → panel  | Input N name                               |
