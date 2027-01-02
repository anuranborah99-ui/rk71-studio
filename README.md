<p><img src="docs/images/hero.webp" width="100%" alt="RK71 Studio, with a colour set for each key"></p>

<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/anuranborah99-ui/rk71-studio?style=flat-square&label=version&color=5b6ee1" alt="Latest version"></a>
  <img src="https://img.shields.io/badge/Windows-10_and_11-30363d?style=flat-square" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/keyboard-0C45:8008-30363d?style=flat-square" alt="Keyboard 0C45:8008">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-MIT-30363d?style=flat-square" alt="MIT licence"></a>
</p>

<p align="center">
  <b><a href="../../releases/latest/download/RK71Studio.exe">Download for Windows</a></b>
  &nbsp;·&nbsp; <a href="#check-your-keyboard">Check your keyboard</a>
  &nbsp;·&nbsp; <a href="#start">Start</a>
  &nbsp;·&nbsp; <a href="#safety">Safety</a>
  &nbsp;·&nbsp; <a href="docs/PROTOCOL.md">Protocol</a>
</p>

RK71 Studio changes the lighting, keys and macros stored in a Royal Kludge RK71. It can also add layers, tap-hold and combos, which run on the PC and use the same notation as QMK.

It works with the RK71 that has the SONiX controller, USB ID `0C45:8008`.

## Status

**Tested on a real RK71 with firmware 1.02:** reading all settings, and writing lighting and keys. Every write was read back and compared.

**Not tested on a real RK71:** writing macros, writing the sleep and response options, and how each effect and remapped key behaves in daily use. The commands come from related keyboards with the same controller.

Tap-hold, layers, combos and texts were tested on Windows 11 with simulated keys. The other PC functions have automated tests only.

## Lighting

There are 19 effects, a colour for each key, and off. You can set colour, rainbow, brightness, speed and direction. Lighting is stored in the keyboard, so it stays on other computers too.

## Keys and macros

<p><img src="docs/images/keys.webp" width="100%" alt="The Keys page and the macro editor"></p>

Any key except Fn can become another key, a shortcut, a media key, a mouse button, a macro, or up to three keys together.

Macros can be recorded with their timing or typed in as text. They play once, a set number of times, until you press the key again, or while you hold it. Keys and macros are stored in the keyboard.

Profiles save everything to a file that you can export and import.

## PC functions

<p><img src="docs/images/functions.webp" width="100%" alt="Layers, with Caps Lock set to open layer 1 when held"></p>

The firmware of the RK71 has no layers, tap-hold or combos. RK71 Studio adds them on the PC while it is running. It can stay in the tray and start with Windows.

| Function | Notation |
| --- | --- |
| Keys and shortcuts | `KC_A`, `LCTL(KC_C)`, `C(S(KC_T))` |
| 8 layers | `MO(1)`, `TG(1)`, `TO(1)`, `OSL(1)`, `LT(1,KC_SPC)` |
| Tap for a key, hold for a modifier | `MT(MOD_LCTL,KC_ESC)`, `LSFT_T(KC_A)` |
| One-shot modifiers | `OSM(MOD_LSFT)` |
| Tap dance | `TD(0)` |
| Caps Word, repeat, leader, Grave Escape | `CW_TOGG`, `QK_REP`, `QK_LEAD`, `QK_GESC` |
| Mouse keys | `MS_UP`, `MS_BTN1`, `MS_WHLU` |
| Media keys | `KC_MPLY`, `KC_VOLU`, `KC_MUTE` |
| Texts and rapid fire (not in QMK) | `TEXT(0)`, `TURBO(KC_SPC)` |

It also has combos, key overrides, auto shift, adjustable timing, and locks for the Windows key, Alt+Tab and Alt+F4.

**If typing goes wrong, press both Shift keys and Esc.** That turns the PC functions off.

- They act on every keyboard connected to the PC.
- They do not work in apps that run as administrator, or on the sign-in screen.
- Anti-cheat software in some games may object to programs that change key presses.
- Fn never reaches the PC, so it cannot switch layers. Caps Lock works well instead.

## Check your keyboard

The RK71 has been sold with different controllers. Connect it by cable and run this in PowerShell:

```powershell
Get-PnpDevice -PresentOnly |
  Where-Object InstanceId -match 'VID_0C45&PID_8008'
```

If nothing is printed, the app cannot change your keyboard, but the PC functions still work.

## Start

1. [Download RK71Studio.exe](../../releases/latest/download/RK71Studio.exe) and run it. There is nothing to install.
2. Connect the keyboard by USB cable. Settings cannot be changed over Bluetooth or the 2.4 GHz receiver.
3. Change something small first, such as the brightness, and press **Apply to keyboard**.
4. Run **Learn keys** on the Keys page before you remap anything.

To look around without a keyboard, run `RK71Studio.exe --demo`.

## Safety

- The app asks before its first write and backs up the settings before every change.
- It writes a table only if it could read that table correctly first. It then checks the result with the keyboard's checksum and reads it back.
- Table sizes are fixed to those measured on a real RK71. The firmware starts right after the macro table, so a wrong size could overwrite it. [PROTOCOL.md](docs/PROTOCOL.md) has the details.
- It never updates or replaces firmware.
- It does not connect to the internet. Typed keys are not saved, except those you record into a macro.

A failed write could still leave the keyboard needing a reset or, at worst, new firmware. You use the app at your own risk.

Settings, profiles and backups are in `%LOCALAPPDATA%\RK71Studio`. Texts are saved there unencrypted, so do not put passwords in them.

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

This runs the tests and creates `bin\RK71Studio.exe`. It uses the C# 5 compiler in 64-bit Windows 10 and 11, so nothing has to be installed. The tests need no keyboard.

## Credits and licence

The protocol was worked out by the authors of the projects listed in [PROTOCOL.md](docs/PROTOCOL.md). RK71 Studio uses facts they documented and none of their code. The navigation icons are Google's Material Icons, Apache License 2.0 ([licence text](THIRD-PARTY-NOTICES.txt)).

[MIT](LICENSE). Not connected to Royal Kludge, SONiX or the QMK project. The pictures are of the real app in demo mode.
