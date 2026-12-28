/// <summary>Everything that can differ from one game or program to the next. Replaced as a whole, never edited.</summary>
/// <param name="Program">The name of the program it is used for, such as "notepad", or null if it is only picked by hand.</param>
sealed record Profile(
    string Name, string? Program, IReadOnlyList<Mapping> Buttons, IReadOnlyList<KeyMapping> Keys, PadTuning Tuning, Bar? Bar)
{
    public const int MaxNameLength = 32;

    public static Profile Plain(string name) => new(name, null, Mapping.Defaults, [], PadTuning.Plain, null);
}

/// <summary>All profiles.</summary>
/// <param name="Picked">The profile the user chose, used whenever no other one belongs to the program in front.</param>
sealed record ProfileBook(string Picked, bool SwitchesByItself, IReadOnlyList<Profile> Profiles);