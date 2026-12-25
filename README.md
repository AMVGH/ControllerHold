# ControllerHold

Holds PS4 controller buttons for a set time, no matter how long you really hold them.

Open `ControllerHold.exe` and select a button on the picture. Its window sets:

- **Hold**: `Normal` follows your finger, `Fixed time` makes every press last the
  same time, and `Toggle` holds on one press and releases on the next.
- **Time**: the length of a `Fixed time` press, in milliseconds.
- **Xbox output**: the button it presses on the virtual Xbox 360 controller.

An orange dot marks buttons with a hold. A button turns orange while it is being held
and light gray while you press it. Mappings are saved to `mappings.json` next to the
program. Sticks are passed through.

**Disable** releases everything and unplugs the virtual controller, so other programs
see only the real one. Closing the program does the same.

## Requirements

Windows x64, the .NET 8 Desktop Runtime and the ViGEmBus driver
(https://github.com/nefarius/ViGEmBus/releases). Without the driver, the window still
shows presses and holds, but nothing is sent to other programs.

## Hiding the real controller

Games can see the real controller as well as the virtual one, and may react to the real
press instead of the hold. HidHide (https://github.com/nefarius/HidHide/releases) fixes
this. In its configuration client:

1. On the Applications tab, add `ControllerHold.exe`.
2. On the Devices tab, tick the PS4 controller and turn on device hiding.

While hiding is on, games see no controller unless ControllerHold is open and enabled.
Another USB port or Bluetooth can count as a different device that needs ticking too.

If the virtual controller fails to connect, the reason is written to `errors.log`.

## Build

Close the program, then run `build.bat`.

The picture is drawn by `Assets\draw-controller.ps1`.
