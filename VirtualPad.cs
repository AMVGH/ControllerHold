using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

/// <summary>A virtual Xbox 360 controller.</summary>
sealed class VirtualPad : IDisposable
{
    private const int FindTries = 200;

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
        Slot = FindSlot();
    }

    /// <summary>The controller slot Windows gave this pad, or null if it could not be found.</summary>
    public int? Slot { get; }

    /// <summary>
    /// Finds our slot by sending a stick pattern and seeing where it shows up. The driver also
    /// reports a slot, but that is wrong when other kinds of Xbox controller are connected.
    /// The pattern is random so it is unique, and too small for games to notice.
    /// </summary>
    private int? FindSlot()
    {
        short Tiny() => (short)Random.Shared.Next(1, 400);
        var pattern = PadState.Neutral with { LeftX = Tiny(), LeftY = Tiny(), RightX = Tiny(), RightY = Tiny() };
        int? found = null;

        for (int tries = 0; tries < FindTries && found is null; tries++)
        {
            Send(XboxState.Neutral with { Sticks = pattern });
            Thread.Sleep(5);
            found = XboxPad.FindSlot(pattern);
        }

        Send(XboxState.Neutral);
        return found;
    }

    public void Send(XboxState s)
    {
        foreach (var (from, to) in Map) _pad.SetButtonState(to, s.Buttons.Contains(from));

        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, s.LeftTrigger);
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, s.RightTrigger);

        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, s.Sticks.LeftX);
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, s.Sticks.LeftY);
        _pad.SetAxisValue(Xbox360Axis.RightThumbX, s.Sticks.RightX);
        _pad.SetAxisValue(Xbox360Axis.RightThumbY, s.Sticks.RightY);

        _pad.SubmitReport();
    }

    // Closing the client also unplugs the virtual controller.
    public void Dispose() => _client.Dispose();
}
