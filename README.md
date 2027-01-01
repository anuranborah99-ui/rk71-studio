<img src="docs/icon.svg" width="96" alt="">

# RK71 Studio

An open-source Windows app for the Royal Kludge RK71 keyboard with the SONiX controller (USB ID `0C45:8008`): lighting, key remapping, macros, profiles, and QMK-style functions such as layers, tap-hold and combos.

![Per-key lighting](docs/per-key.png)

## Status

Version 0.1.2. **Reading all settings, and writing lighting and keys, is tested on a real RK71 (firmware 1.02). Writing macros and options is not tested yet.** Those commands come from related keyboards with the same controller.

| Tested on a real RK71 | Not tested on a real RK71 yet |
| --- | --- |
| Finding the keyboard and reading all its settings, with checksums | How each effect and remapped key behaves in use |
| Writing and restoring the lighting and key tables, read back byte for byte | Writing macros and options |
| Showing its current effect, brightness, speed and direction | Which table position belongs to which key (**Learn keys** finds out) |
| | What the sleep and response options do |

The PC functions don't depend on the keyboard model. Tap-hold, layers, combos and texts were tested on Windows 11 with simulated keys; the rest is covered by automated tests only.

## Which RK71?

Royal Kludge has sold the RK71 with different controllers. This app only talks to `0C45:8008`. To check yours, connect it by cable and run this in PowerShell:

```powershell
Get-PnpDevice -PresentOnly | Where-Object InstanceId -match 'VID_0C45&PID_8008'
```

If it prints nothing, the app can't change settings on your keyboard, but the PC functions still work.

## Start

Download `RK71Studio.exe` from the Releases page, or [build it](#build) to get `bin\RK71Studio.exe`, and run it. To look around without touching a keyboard, run `bin\RK71Studio.exe --demo`.

Connect the keyboard by **USB cable** to change its settings. Bluetooth and the 2.4 GHz receiver can't do that.

1. Start with something small on the Lighting page, such as brightness, and press **Apply to keyboard**. The app asks for confirmation before its first write.
2. On the Keys page, run **Learn keys** before you remap anything.

## Stored in the keyboard

These keep working without the app and on other computers.

- **Lighting:** 19 effects, plus per-key colors and off. Color, rainbow, brightness, speed and direction.
- **Keys:** remap any key except Fn to a key, a shortcut, a media or launcher key, a mouse button or wheel, a macro, up to three keys together, or nothing.
- **Macros:** record keys with their timing, type a text, add mouse clicks. Play once, several times, until pressed again, or while held.
- **Options (experimental):** sleep time and key response level.

Profiles save all of this to a file, together with your PC functions. You can export and import them.

## Run on the PC

![Layers](docs/functions.png)

The RK71's firmware isn't QMK, and it has no layers, tap-hold or combos. RK71 Studio does these on the PC, in QMK's notation, **while the app is running**. It can stay in the notification area and start with Windows.

| Function | Notation |
| --- | --- |
| Keys and shortcuts | `KC_A`, `LCTL(KC_C)`, `C(S(KC_T))` |
| 8 layers | `MO(1)`, `TG(1)`, `TO(1)`, `OSL(1)`, `LT(1,KC_SPC)` |
| Tap for a key, hold for a modifier | `MT(MOD_LCTL,KC_ESC)`, `LSFT_T(KC_A)` |
| One-shot modifiers | `OSM(MOD_LSFT)` |
| Tap dance | `TD(0)` |
| Caps Word, repeat key, leader key, Grave Escape | `CW_TOGG`, `QK_REP`, `QK_LEAD`, `QK_GESC` |
| Mouse keys | `MS_UP`, `MS_BTN1`, `MS_WHLU` |
| Media keys | `KC_MPLY`, `KC_VOLU`, `KC_MUTE` |
| Texts and rapid fire (not in QMK) | `TEXT(0)`, `TURBO(KC_SPC)` |

There are also combos, key overrides, auto shift, adjustable timing, and gaming locks for the Windows key, Alt+Tab and Alt+F4.

**If typing ever goes wrong, press both Shift keys and Esc.** That turns the PC functions off.

Limits:

- They act on every keyboard connected to the PC, not only the RK71.
- They don't work in windows running as administrator, or on the sign-in screen.
- Some games' anti-cheat may object to programs that change key presses.
- Fn never reaches the PC, so it can't be a layer key. Caps Lock is a good choice.

## Safety

- The app asks before its first write, and backs up the current settings before every change.
- A table is written only if it was first read correctly. Every write is compared with the keyboard's own checksum and then read back.
- Table sizes are fixed to what was measured on a real RK71. In this keyboard, firmware code starts right after the macro table, so a size copied from a related keyboard could overwrite it. See [docs/PROTOCOL.md](docs/PROTOCOL.md).
- The app never updates or replaces firmware.
- It makes no network connections. Typed keys are never logged or saved, except those you record into a macro.

A write that fails could still leave the keyboard needing a reset or, at worst, new firmware. You use it at your own risk.

Settings, profiles and backups are in `%LOCALAPPDATA%\RK71Studio`. Texts are stored there unencrypted, so don't put passwords in them.

## Build

Nothing has to be installed: the compiler is part of 64-bit Windows 10 and 11.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

This runs the tests and then creates `bin\RK71Studio.exe`. The compiler only knows C# 5.

| Path | Contents |
| --- | --- |
| `src/Hid.cs`, `src/Protocol.cs`, `src/Model.cs` | USB access, the protocol, the meaning of the tables |
| `src/Soft.cs`, `src/Engine.cs`, `src/Hook.cs` | QMK-style syntax, the engine, the connection to Windows |
| `src/MainWindow.cs`, `src/*Page*.cs`, `src/Ui.cs`, `src/Theme.xaml` | The Material-style interface |
| `tests/` | Tests, which need no keyboard |

## Credits

The protocol was worked out by the authors of the projects listed in [docs/PROTOCOL.md](docs/PROTOCOL.md). RK71 Studio uses facts they documented and contains none of their code. The navigation icons are Google's Material Icons (Apache License 2.0).

MIT license, see [LICENSE](LICENSE). Not affiliated with Royal Kludge, SONiX or the QMK project.
