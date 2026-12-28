enum HoldMode
{
    /// <summary>The output follows the real button.</summary>
    Normal,

    /// <summary>Every press lasts exactly the configured time.</summary>
    Fixed,

    /// <summary>One press holds the button, the next press releases it.</summary>
    Toggle,

    /// <summary>Every press lasts until the bar on screen is full, or the time set for the bar if none shows up.</summary>
    Variable,

    /// <summary>The button is pressed again and again for as long as the real one is down.</summary>
    Rapid,

    /// <summary>One press plays a list of buttons or keys.</summary>
    Macro,
}
