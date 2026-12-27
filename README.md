# Controller Hold

Holds controller buttons and keyboard keys for a set time, no matter how long you really hold them.

![Controller Hold](Assets/controller-xbox.png)

## Install

1. Download [ControllerHold.exe](https://github.com/AMVGH/ControllerHold/releases/latest/download/ControllerHold.exe). It needs 64-bit Windows 10 or 11 and nothing else.
2. Open it. Windows may say that it protected your PC, because the program is not signed. Choose **More info**, then **Run anyway**.

**Keyboard:** ready right away.

**Controller:** plug it in or pair it. The first time, a red bar in the window offers what is still missing. Choose its button and follow the installer:

- **ViGEmBus**, a free driver that lets games see the held buttons.
- **HidHide**, a free driver that hides your real presses from games. It needs a restart of Windows. Open Controller Hold again afterwards and choose **Hide**.
- For wired Xbox One and Series controllers, a question about changing the driver instead of HidHide. See [below](#xbox-one-and-series-controllers).

Both drivers are downloaded from their maker, Nefarius, and checked before they run.

## Use

The window shows your controller, or a keyboard while no controller is connected. The tabs at the top switch between them. Select a button or key and choose how it is held:

| Hold | What a press does |
| --- | --- |
| Normal | Follows your finger |
| Fixed time | Lasts the same time, every time |
| Toggle | Holds on one press and lets go on the next |
| Variable | Lets go when a bar on your screen is full |

Controller buttons press a button on a virtual Xbox 360 controller, which you can choose under **Xbox output**. Sticks are passed through. Keys press the same key, or another one that you choose under **Presses**.

A red dot marks everything you changed. A button turns red while it is being held. **Disable** makes everything work as usual again, and so does closing the program.

Holds work in every program, so a held key also applies while you type in a chat. Choose **Disable** first. Keys typed into Controller Hold itself are left alone.

## Controllers

| Controller | Connection |
| --- | --- |
| PS4, PS5 | USB or Bluetooth |
| Xbox, and any controller Windows treats as one | USB, Bluetooth or wireless adapter |
| Other gamepads | USB or Bluetooth. Press a button to connect |

All controllers share one set of holds by position, so a hold on PS4 Cross is also a hold on Xbox A. If more than one is connected, pressing a button switches to it. The share button of Xbox Series controllers and the mute and back buttons of PS5 controllers are not read.

Other gamepads do not say which button is which, so the most common order is used. If a different button lights up than the one you pressed, set up the one that lights up.

## Variable holds

A **Variable** hold watches a bar and lets go when it is full, even if the bar fills faster or slower than last time. All Variable buttons and keys share one bar, which you set up once:

1. Choose **Variable bar**, then **Set up bar**.
2. Click into the game, hold the button or key that fills the bar until it is full, and let go.
3. Move the slider to a moment when the bar is full or nearly full and draw a box around all of it, including any empty part. The box is trimmed to the bar, and the window says whether it could follow the bar in that press.
4. Choose **Use this bar**, then **Save**.

Two kinds of bar work: one that fills upward, and one that fills with white from left to right up to a green end. The second is read more reliably, because its end is visible from the start. It also works when the game leaves the green out.

If you release late, raise **Let go early by**; if you release early, lower it. How long you press makes no difference: a tap and a long press give the same result. Pressing another Variable button before a bar shows up lets go of the first one. Pressing the same button again before a bar shows up starts over, so every press of a rebound counts.

**Hold when no bar shows up** is how long the button is held then. Keep it longer than the bar ever takes to appear.

The bar may move with your character, up to 500 pixels from where it was. If it has a dark outline, its size is measured again on every press, so it may also get larger or smaller. Set it up again after changing the resolution or the window's position. A bar that changes color as a whole while it fills cannot be followed.

Some games forbid tools that time presses for you and may ban accounts that use them, so check the rules of yours.

## What is saved

Settings are kept on your PC in `%LOCALAPPDATA%\ControllerHold`, or next to the program if `mappings.json` is there. Nothing is sent anywhere.

The screen is only read during a Variable hold and while setting up the bar, and pictures are not saved. The exception is for finding out why presses are misread: while a folder named `shot-pictures` exists next to the settings, it keeps the game's verdict on up to 1000 presses there, and what the reader saw in up to 40 presses whose bar was not followed to its end. Delete the folder to stop that. `shots.log` holds numbers about each Variable hold, also from before a restart. Past 1 MB it continues in a new file and the last one is kept as `shots-old.log`.

## If something does not work

- **The game ignores holds, or a key works as usual:** if the game runs as administrator, run Controller Hold as administrator too.
- **The game reacts to your real presses:** restart the game after hiding the controller. Another USB port or Bluetooth can count as a different device, so check for the red bar again. If you move `ControllerHold.exe`, it has to be allowed to see the controller again, which the red bar offers.
- **The game only listens to player 1:** unplug the controller, choose **Disable** and **Enable**, then plug it back in. The virtual controller then connects first.
- **The virtual controller is unavailable:** the reason is in `errors.log`, next to the settings.
- **To see the real controller in games again** without Controller Hold, open HidHide Configuration Client and untick it on the Devices tab.

### Xbox One and Series controllers

HidHide cannot fully hide these when wired. Their Windows driver lets some games read the real presses anyway. Controller Hold can give them Windows' plain WinUSB driver instead and then read them directly over USB, so no other program can use them. It asks first when it opens.

While this driver is on, the controller only works through Controller Hold on this PC. Its headphone jack, rumble and maker's app do not work. Consoles are not affected. Choose **Use Xbox driver** in the window to change it back, then plug the controller in again. Controller Hold then leaves the driver alone. To be asked again, delete `keep-xbox-driver` next to the settings.

## Build

Install the .NET 8 SDK, close the program, then run `build.bat`. The result needs the .NET 8 Desktop Runtime.

Pushing a version tag such as `v1.0.0` builds the download, which needs nothing installed. The pictures and the icon are drawn by `Assets\draw-pictures.ps1`.

| Folder | What is in it |
|---|---|
| `Bars` | Finding the bar on screen, predicting when it is full, and the shot log |
| `Holds` | What a press turns into: the hold modes, the mappings and the loop that applies them |
| `Controllers` | Reading real controllers and driving the virtual one |
| `Keyboard` | Reading and holding keys |
| `Drivers` | Installing and switching drivers |
| `Windows` | The windows and the pictures in them |
