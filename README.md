# ControllerHold

Holds PS4 or Xbox controller buttons for a set time, no matter how long you really hold them.

Open `ControllerHold.exe` and select a button on the picture. Its window sets:

- **Hold**: `Normal` follows your finger, `Fixed time` makes every press last the
  same time, `Toggle` holds on one press and releases on the next, and `Variable` lets go
  when a bar on your screen is full.
- **Time**: the length of a `Fixed time` press, in milliseconds.
- **Xbox output**: the button it presses on the virtual Xbox 360 controller.

An orange dot marks buttons with a hold. A button turns orange while it is being held
and light gray while you press it. Mappings are saved to `mappings.json` next to the
program. Sticks are passed through.

**Disable** releases everything and unplugs the virtual controller, so other programs
see only the real one. Closing the program does the same.

## Variable holds

A `Variable` hold watches a bar and lets go when it is full, even if the bar fills faster or slower than last time. All Variable buttons share one bar, which
you set up once:

1. Choose **Variable bar** in the main window, then **Set up bar**.
2. Click into the game, hold the button that fills the bar until it is full, and let go.
3. Move the slider to a moment when the bar is full or nearly full and draw a box around all
   of it, including any empty part. The box is trimmed to the bar, and the window says whether it could follow the bar in that press.
4. Choose **Use this bar**, then **Save**.

Two kinds of bar work: one that fills upward, and one that fills with white from left to right
up to a green end. The second is read more reliably, because its end is visible from the start. It also works when the
game leaves the green out.

After that, select any button on the picture, choose **Variable** and save.

If you release late, raise **Let go early by**; if you release early, lower it. How long
you press makes no difference: a tap and a long press give the same result.
Pressing another Variable button before a bar shows up lets go of the first one.
Pressing the same button again after a second without a bar starts over.

**Hold when no bar shows up** is how long the button is held then. Keep it longer than
the bar ever takes to appear.

The bar is saved in `bar.json`. It may move with
your character, up to 500 pixels from where it was. If it has a dark outline, its size is
measured again on every press, so it may also get larger or smaller. Set it up again after
changing the resolution or the window's position. A bar that changes color as a whole while it fills cannot be followed.

The screen is only read during a Variable hold and while setting up the bar, and pictures
are not saved. The exception is for finding out why presses are misread: while a folder named
`shot-pictures` exists next to the program, it keeps the game's verdict on up to 200 presses there, and what the reader saw in up to 15
presses without a bar.
Delete the folder to stop that. `shots.log` holds numbers about each hold since the program was opened: how
long it lasted, the bar's height over time and where the bar stopped. Some games forbid tools that time presses for you and may ban accounts
that use them, so check the rules of yours.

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
