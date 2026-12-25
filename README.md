# ControllerHold

Holds PS4 or Xbox controller buttons for a set time, no matter how long you really hold them.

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

## Controllers

The picture and button names change to match the controller in use. Both kinds share one
set of mappings by position, so a hold on PS4 Cross is also a hold on Xbox A. If both are
connected, pressing a button on one switches to it. The touchpad is PS4 only, and Windows
does not report the share button on Xbox Series X|S controllers to this program.

Any controller that Windows treats as an Xbox controller works.

## Requirements

Windows x64, the .NET 8 Desktop Runtime and the ViGEmBus driver
(https://github.com/nefarius/ViGEmBus/releases). Without the driver, the window still
shows presses and holds, but nothing is sent to other programs.

## Hiding the real controller

Games can see the real controller as well as the virtual one, and may react to the real
press instead of the hold. HidHide (https://github.com/nefarius/HidHide/releases) fixes
this. In its configuration client:

1. On the Applications tab, add `ControllerHold.exe`.
2. On the Devices tab, tick each real controller and turn on device hiding. Do not tick
   "XBOX 360 For Windows" if it is only there while ControllerHold is open: that is the
   virtual controller.

While hiding is on, games see no controller unless ControllerHold is open and enabled.
Another USB port or Bluetooth can count as a different device that needs ticking too.

If a game only listens to player 1 and ignores the virtual controller, unplug the real Xbox
controller, open ControllerHold, then plug it back in. The virtual one then connects first.

If the virtual controller fails to connect, the reason is written to `errors.log`.

## Xbox One and Series controllers: use the WinUSB driver

HidHide cannot fully hide these controllers. Their Windows driver lets programs that use
Windows.Gaming.Input, which may include Roblox, read the real presses anyway. To stop that, give the
controller Windows' plain WinUSB driver. ControllerHold then reads it directly over USB,
and no other program can use it.

While this driver is on, the controller only works through ControllerHold on this PC. Its
headphone jack, rumble and maker's app do not work. Xbox consoles are not affected. This
has been written for wired controllers that use the Xbox One protocol.

ControllerHold checks for this when it opens. If a connected controller still uses the Xbox
driver, Windows asks for permission to change it: choose **Yes**. Close games first, and plug
the controller in before opening ControllerHold.

To do it yourself, open PowerShell as administrator in this folder:

    powershell -ExecutionPolicy Bypass -File .\switch-driver.ps1

Then unplug the controller and plug it back in. To go back to the Xbox driver, run the same
command with `-Undo` at the end. ControllerHold then leaves the driver alone, until you run the
command without `-Undo` or delete the `keep-xbox-driver` file. `-Check` shows what it would do without changing anything.
Device Manager cannot make this switch, because it only offers drivers from the controller's
current category.
## Build

Close the program, then run `build.bat`.

The pictures are drawn by `Assets\draw-controllers.ps1`.
