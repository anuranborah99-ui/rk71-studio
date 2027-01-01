# RK71 configuration protocol (`0C45:8008`)

**Measured** means read from a real RK71 with firmware 1.02. **Related** means it comes from projects for other keyboards with this controller family and has not been confirmed on an RK71. Writing the base layer and lighting is measured; writing macros and options is *related*.

## Transport

Measured. The configuration channel is a 64-byte feature report without a report ID (65 bytes in the Windows API, the first one 0) on the keyboard's own HID collection, usage page 1, usage 6. Windows keeps keyboards for itself, so the device is opened with no read or write access; feature reports still work. Browsers block this collection, so a WebHID app isn't possible.

## Commands

A command is 64 bytes: `04 <op> <arg> 00 00 00 00 00 <pages> 00 …`. After about 35 ms, reading the report returns the command with byte 3 set to the result: `01` accepted, `00` not ready yet, `FF` refused.

Wait on `00` and do not repeat `02`, `F0` or a write op. On an RK71, a lighting write was stored although its `02` ended in `FF`; the likely cause is a repeat after a slow answer.

| Op | Meaning | Source |
| --- | --- | --- |
| `18` | Begin | measured |
| `02` | End; bytes 4–5 are the 16-bit sum of all data bytes, low byte first | measured |
| `19` | Begin a macro write | related |
| `F0` | Apply (base layer and lighting only) | measured |

Read: `18`, the read op, one report per page, `02`.
Write: `18` or `19`, the write op, one report per page, `02`, compare the sum, then `F0` where needed.

## Tables

| Table | Read | Write | Pages | Bytes | Write arg | Apply |
| --- | --- | --- | --- | --- | --- | --- |
| Device info | `05` | – | 2 | 128 | – | – |
| Base layer | `10` | `11` | 10 | 640 | 0 | yes |
| Lighting | `12` | `13` | 18 | 1152 | 0 | yes |
| Macros | `14` | `15` | **41** | 2624 | 0 | no |
| Options | `16` | `17` | 1 | 64 | 1 | no |
| Fn layer | `26` | `27` | refused | – | – | – |

Read ops and page counts are measured. For the base layer and lighting, so are the write op, argument and apply step: a changed table was written, read back identically in a separate read, and restored. For macros and options they are related.

> **Do not use more than 41 macro pages.** On the RK71 the macro table's `AA 55` marker ends page 40 (counting from 0), and page 41 is already firmware code. Related keyboards have 47 to 49 macro pages. The RK71 answers 47-page and 48-page *reads* without complaint, so it can't be relied on to refuse such a *write*, which could overwrite its firmware.

The base layer, macros and options tables end in `AA 55` (measured).

## Base layer

159 entries of 4 bytes, then `AA 55` at 638. All zero means the key does what is printed on it (measured: a factory keyboard is all zero). The other values are related.

| Bytes | Action |
| --- | --- |
| `01 01 bb 00` | Mouse button: 1 left, 2 right, 4 middle, 8 back, 16 forward |
| `01 03 vv 00` | Wheel: `01` up, `FF` down |
| `02 mm uu 00` | Key: HID modifier bits, HID usage |
| `03 lo hi 00` | Consumer usage |
| `05 03 00 00` | Nothing |
| `06 nn mm cc` | Macro number, mode (0 once, 1 `cc` times, 2 until pressed again, 3 while held), count |
| `07 k1 k2 k3` | Three keys together |

Which entry belongs to which key is related. **Learn keys** in the app measures it.

## Lighting

| Offset | Contents |
| --- | --- |
| 0 | 20 effect records of 16 bytes |
| 512 | 144 lights of 4 bytes: `80 RR GG BB` |
| 1088 | The active effect's record |

Effect record: 0 mode, 1–3 RGB, 8 rainbow, 9 brightness, 10 speed, 11 direction, 14–15 `AA 55`. Mode is the effect number from 1; per-key colors are `80`. The structure and the factory values (brightness 15, speed 10) are measured. The effect names, and which light belongs to which key, are related.

## Macros

Related, except for the size. The table starts with 100 entries of 4 bytes holding the offset of each macro; unused entries before the last macro are `FF FF FF FF`. A macro is an 8-byte header with its event count in bytes 0–1, then 4-byte events: `00 00 <code> <type>`.

| Type | Event |
| --- | --- |
| `B0` / `30` | Key down / up; the code is a HID usage |
| `90` / `10` | Mouse button down / up |
| `50` | Wait: bytes 0–1 are milliseconds |

## Options

Related: byte 6 is the sleep time (0 never, 1, 5 or 30 minutes as 1–3), byte 8 the response level (0–4). Byte 1 is set to 1 when writing. The app keeps all other bytes as they were read.

## Sources

Only facts about the protocol were used, no code.

- [Kalisen/argb-controller](https://github.com/Kalisen/argb-controller): same USB ID
- [BenJonesVA/Cloud9_C989M_OpenRBG](https://github.com/BenJonesVA/Cloud9_C989M_OpenRBG)
- [bortloff/c989m-linux](https://github.com/bortloff/c989m-linux): read commands, and the warning about page counts
- [donglover69/sonix-keyboard-studio](https://github.com/donglover69/sonix-keyboard-studio)
- [SpawW/ajazzctl](https://github.com/SpawW/ajazzctl)
- [nmb0725/ganss-gm108-remap](https://github.com/nmb0725/ganss-gm108-remap)
- [thibaultmiclo/aula-driver](https://github.com/thibaultmiclo/aula-driver)
- [josemanuque/keycandle](https://github.com/josemanuque/keycandle): a different RK71, with USB ID `05AC:024F`
