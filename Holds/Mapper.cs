/// <summary>The output controller's buttons. Sticks are passed through unchanged.</summary>
sealed record XboxState(IReadOnlySet<XboxButton> Buttons, byte LeftTrigger, byte RightTrigger, PadState Sticks)
{
    public static readonly XboxState Neutral = new(new HashSet<XboxButton>(), 0, 0, PadState.Neutral);
}

/// <summary>Applies the mappings, including their hold timing, to controller reports.</summary>
sealed class Mapper(BarWatcher? watcher = null)
{
    private IReadOnlyList<Mapping> _mappings = [];
    private readonly Dictionary<PadButton, (Mapping Mapping, HoldButton Hold)> _rows = [];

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
                _rows[m.Source] = (m, new HoldButton(m.Mode, m.DurationMs, watcher, m.Source.Label(PadKind.Xbox)));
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

        foreach (var (mapping, hold) in _rows.Values)
        {
            bool held = hold.Update(state.Buttons.HasFlag(mapping.Source), nowMs);
            if (held) Active |= mapping.Source;

            if (mapping.Output == XboxButton.LT) left = Math.Max(left, Pull(mapping, state, held));
            else if (mapping.Output == XboxButton.RT) right = Math.Max(right, Pull(mapping, state, held));
            else if (held && mapping.Output != XboxButton.None) buttons.Add(mapping.Output);
        }

        return new XboxState(buttons, left, right, state);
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
