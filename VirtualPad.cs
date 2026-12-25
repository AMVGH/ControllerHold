using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

/// <summary>A virtual Xbox 360 controller.</summary>
sealed class VirtualPad : IDisposable
{
    private static readonly (XboxButton From, Xbox360Button To)[] Map =
    [
        (XboxButton.A, Xbox360Button.A),
        (XboxButton.B, Xbox360Button.B),
        (XboxButton.X, Xbox360Button.X),
        (XboxButton.Y, Xbox360Button.Y),
        (XboxButton.LB, Xbox360Button.LeftShoulder),
        (XboxButton.RB, Xbox360Button.RightShoulder),
        (XboxButton.LS, Xbox360Button.LeftThumb),
        (XboxButton.RS, Xbox360Button.RightThumb),
        (XboxButton.Back, Xbox360Button.Back),
        (XboxButton.Start, Xbox360Button.Start),
        (XboxButton.Guide, Xbox360Button.Guide),
        (XboxButton.Up, Xbox360Button.Up),
        (XboxButton.Right, Xbox360Button.Right),
        (XboxButton.Down, Xbox360Button.Down),
        (XboxButton.Left, Xbox360Button.Left),
    ];

    private readonly ViGEmClient _client = new();
    private readonly IXbox360Controller _pad;

    public VirtualPad()
    {
        _pad = _client.CreateXbox360Controller();
        _pad.AutoSubmitReport = false;
        _pad.Connect();
    }

    public void Send(XboxState s)
    {
        foreach (var (from, to) in Map) _pad.SetButtonState(to, s.Buttons.Contains(from));

        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, s.LeftTrigger);
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, s.RightTrigger);

        // The DualShock 4 counts down the Y axis; Xbox counts up.
        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, Axis(s.Sticks.LeftX));
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, Axis((byte)(255 - s.Sticks.LeftY)));
        _pad.SetAxisValue(Xbox360Axis.RightThumbX, Axis(s.Sticks.RightX));
        _pad.SetAxisValue(Xbox360Axis.RightThumbY, Axis((byte)(255 - s.Sticks.RightY)));

        _pad.SubmitReport();
    }

    // Closing the client also unplugs the virtual controller.
    public void Dispose() => _client.Dispose();

    private static short Axis(byte value) => (short)(value * 257 - 32768);
}
