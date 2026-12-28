# Inputsmith

Makes your controller and keyboard do what you want in every game and program: timed holds, rapid fire, macros, deadzones and a profile for each game. It was called Controller Hold before version 2.

![Inputsmith](docs/window.png)

## Install

1. Download [Inputsmith.exe](https://github.com/AMVGH/Inputsmith/releases/latest/download/Inputsmith.exe). It needs 64-bit Windows 10 or 11 and nothing else.
2. Coming from Controller Hold? Close it first. If its settings were next to the program, put `Inputsmith.exe` in the same folder.
3. Open it. Windows may say that it protected your PC, because the program is not signed. Choose **More info**, then **Run anyway**.

**Keyboard:** ready right away.

**Controller:** plug it in or pair it. The first time, a red bar in the window offers what is still missing. Choose its button and follow the installer:

- **ViGEmBus**, a free driver that lets games see the held buttons.
- **HidHide**, a free driver that hides your real presses from games. It needs a restart of Windows. Open Inputsmith again afterwards and choose **Hide**.
- For wired Xbox One and Series controllers, a question about changing the driver instead of HidHide. See [below](#xbox-one-and-series-controllers).

Both drivers are downloaded from their maker, Nefarius, and checked before they run.

## Use

The pictures under **Controller** and **Keyboard** move with your real input. Select a button or key and choose how it is held:

| Hold | What a press does |
| --- | --- |
| Normal | Follows your finger |
| Fixed time | Lasts the same time, every time |
| Toggle | Holds on one press and lets go on the next |
| Variable | Lets go when a bar on your screen is full |
| Rapid fire | Presses again and again while you hold it, at the speed you set |
| Macro | Plays a list of buttons or keys in order, each with its own hold and pause |

Controller buttons press a button on a virtual Xbox 360 controller, which you can choose under **Xbox output**. Keys press the same key, or another one that you choose under **Presses**.

**Sticks** has a deadzone, an end point and a curve for both sticks, and the first two for both triggers. The gray dot is your real stick, the red dot is what games get.

**Profiles** keep separate buttons, keys, deadzones and bars. Tie one to a program, and it is used whenever that program is in front. Otherwise the profile you selected is used.

**Shot log** lists every hold with how long you pressed, how long the input was held, where the bar stopped and whether it was let go in time. A hit is about the timing, not about whether the ball went in.

A red dot marks everything you changed. A button turns red while it is being held. **Disable** makes everything work as usual again, and so does closing the program.

Holds work in every program, so a held key also applies while you type in a chat. Choose **Disable** first. Keys typed into Inputsmith itself are left alone.

## Controllers

| Controller | Connection |
| --- | --- |
| PS4, PS5 | USB or Bluetooth |
| Xbox, and any controller Windows treats as one | USB, Bluetooth or wireless adapter |
| Other gamepads | USB or Bluetooth. Press a button to connect |

All controllers share one set of holds by position, so a hold on PS4 Cross is also a hold on Xbox A. If more than one is connected, pressing a button switches to it. The share button of Xbox Series controllers and the mute and back buttons of PS5 controllers are not read.

Other gamepads do not say which button is which, so the most common order is used. If a different button lights up than the one you pressed, set up the one that lights up.

## Variable holds

A **Variable** hold watches a bar and lets go when it is full, even if the bar fills faster or slower than last time. All Variable buttons and keys of a profile share one bar, which you set up once:

1. Under **Settings**, choose **Set up** next to **Variable bar**, then **Set up bar**.
2. Click into the game, hold the button or key that fills the bar until it is full, and let go.
3. Move the slider to a moment when the bar is full or nearly full and draw a box around all of it, including any empty part. The box is trimmed to the bar, and the window says whether it could follow the bar in that press.
4. Choose **Use this bar**, then **Save**.

Two kinds of bar work: one that fills upward, and one that fills with white from left to right up to a green end. The second is read more reliably, because its end is visible from the start. It also works when the game leaves the green out.

If you release late, raise **Let go early by**; if you release early, lower it. How long you press makes no difference: a tap and a long press give the same result. Pressing another Variable button before a bar shows up lets go of the first one. Pressing the same button again before a bar shows up starts over, so every press of a rebound counts.

**Hold when no bar shows up** is how long the button is held then. Keep it longer than the bar ever takes to appear.

The bar may move with your character, up to 500 pixels from where it was. If it has a dark outline, its size is measured again on every press, so it may also get larger or smaller. Set it up again after changing the resolution or the window's position. A bar that changes color as a whole while it fills cannot be followed.

Some games forbid tools that time presses for you and may ban accounts that use them, so check the rules of yours.

## What is saved

Settings are kept on your PC in `%LOCALAPPDATA%\Inputsmith`, or next to the program if `profiles.json` or `mappings.json` is there. Settings from Controller Hold are taken over the first time, and its files stay as they are. None of it is sent anywhere.

The screen is only read during a Variable hold and while setting up the bar. Pictures of it are never saved.

`session.log` holds the latest presses as numbers, 1000 at most. It is cleared every time the program opens or closes.

## Updates

Inputsmith asks GitHub for the newest version when it opens and twice a day, and shows a bar when there is one. The request holds nothing about you or your settings. To update, download the new file, close Inputsmith and replace the old file. **Settings** has a button to check at any time. Versions before 2.1 do not check.

## If something does not work

- **The game ignores holds, or a key works as usual:** if the game runs as administrator, run Inputsmith as administrator too.
- **The game reacts to your real presses:** restart the game after hiding the controller. Another USB port or Bluetooth can count as a different device, so check for the red bar again. If you move `Inputsmith.exe`, it has to be allowed to see the controller again, which the red bar offers.
- **The game only listens to player 1:** unplug the controller, choose **Disable** and **Enable**, then plug it back in. The virtual controller then connects first.
- **The virtual controller is unavailable:** the reason is in `errors.log`, next to the settings.
- **To see the real controller in games again** without Inputsmith, open HidHide Configuration Client and untick it on the Devices tab.

### Xbox One and Series controllers

HidHide cannot fully hide these when wired. Their Windows driver lets some games read the real presses anyway. Inputsmith can give them Windows' plain WinUSB driver instead and then read them directly over USB, so no other program can use them. It asks first when it opens.

While this driver is on, the controller only works through Inputsmith on this PC. Its headphone jack, rumble and maker's app do not work. Consoles are not affected. Choose **Use Xbox driver** under **Settings** to change it back, then plug the controller in again. Inputsmith then leaves the driver alone. To be asked again, delete `keep-xbox-driver` next to the settings.

## Build

Install the .NET 8 SDK, close the program, then run `build.bat`. The result needs the .NET 8 Desktop Runtime.

To find out why Variable holds are mistimed, build with a file named `local.props` next to `Inputsmith.csproj` that adds `DEBUG_MODE` to `DefineConstants`. **Settings** then has a debug mode. While it is on, numbers about each hold, the game's verdicts on the last 200 and recordings of the last 10 that were misread go to a `debug` folder next to the settings, about 1 GB at most. Git ignores both, and the download never has debug mode. A second switch also keeps screen pictures from just before you jump on defense.

Pushing a version tag such as `v1.0.0` builds the download, which needs nothing installed. The pictures and the icon are drawn by `Assets\draw-pictures.ps1`.

| Folder | What is in it |
|---|---|
| `Bars` | Finding the bar on screen and predicting when it is full |
| `Logs` | The shot log, debug mode and what it records |
| `Profiles` | Keeping the profiles, and switching by the program in front |
| `Holds` | What a press turns into: the hold modes, the mappings, stick tuning, macros and the loop that applies them |
| `Controllers` | Reading real controllers and driving the virtual one |
| `Keyboard` | Reading and holding keys |
| `Drivers` | Installing and switching drivers |
| `Updates` | Asking GitHub for a newer version |
| `Windows` | The windows and the pictures in them |
