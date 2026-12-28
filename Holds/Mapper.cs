/// <summary>What the virtual controller shows.</summary>
sealed record XboxState(IReadOnlySet<XboxButton> Buttons, byte LeftTrigger, byte RightTrigger, PadState Sticks)
{
    public static readonly XboxState Neutral = new(new HashSet<XboxButton>(), 0, 0, PadState.Neutral);
}

/// <summary>Applies the mappings, including their hold timing, to controller reports.</summary>
sealed class Mapper(BarWatcher? watcher = null)
{
    private IReadOnlyList<Mapping> _mappings = [];
    private readonly Dictionary<PadButton, (Mapping Mapping, HoldButton Hold, MacroPlayer<XboxButton> Macro)> _rows = [];

    /// <summary>How the sticks and triggers react.</summary>
    public PadTuning Tuning { get; set; } = PadTuning.Plain;

    /// <summary>The real buttons whose output is currently held.</summary>
    public PadButton Active { get; private set; }

    public void SetMappings(IReadOnlyList<Mapping> mappings)
    {
        if (ReferenceEquals(mappings, _mappings)) return;
        _mappings = mappings;

        // Rows that did not change keep their running holds.
        foreach (var m in mappings)
        {
            if (!_rows.TryGetValue(m.Source, out var row) || row.Mapping != m)
            {
                string name = m.Source.Label(PadKind.Xbox);
                _rows[m.Source] = (m, new HoldButton(m.Mode, m.DurationMs, watcher, name, m.RapidMs), new MacroPlayer<XboxButton>(m.Macro ?? [], name));
            }
        }
    }

    public void Reset()
    {
        _rows.Clear();
        _mappings = [];
        Active = PadButton.None;
    }

    public XboxState Apply(PadState state, long nowMs)
    {
        var buttons = new HashSet<XboxButton>();
        byte left = 0, right = 0;
        Active = PadButton.None;
        var tuned = Tuning.Apply(state);

        foreach (var (mapping, hold, macro) in _rows.Values)
        {
            bool pressed = state.Buttons.HasFlag(mapping.Source);
            var played = mapping.Mode == HoldMode.Macro ? macro.Update(pressed, nowMs) : null;
            bool held = mapping.Mode == HoldMode.Macro ? played is not null : hold.Update(pressed, nowMs);
            if (held || macro.IsRunning) Active |= mapping.Source;

            var output = played ?? mapping.Output;
            if (output == XboxButton.LT) left = Math.Max(left, Pull(mapping, tuned, held));
            else if (output == XboxButton.RT) right = Math.Max(right, Pull(mapping, tuned, held));
            else if (held && output != XboxButton.None) buttons.Add(output);
        }

        return new XboxState(buttons, left, right, tuned);
    }

    /// <summary>A normal trigger keeps its analog value; everything else is all or nothing.</summary>
    private static byte Pull(Mapping mapping, PadState state, bool held)
    {
        if (mapping.Mode == HoldMode.Normal)
        {
            if (mapping.Source == PadButton.L2) return state.L2;
            if (mapping.Source == PadButton.R2) return state.R2;
        }

        return held ? (byte)255 : (byte)0;
    }
}
