using System.IO;

/// <summary>The profiles and the engine that runs one of them. Everything in the window goes through this.</summary>
sealed class Workspace : IDisposable
{
    private string _current;

    /// <param name="ready">Controllers are left alone until this completes.</param>
    public Workspace(ProfileBook book, Task ready)
    {
        Book = book;
        _current = book.Picked;
        Engine = new Engine(Current, ready);
    }

    public Engine Engine { get; }

    public ProfileBook Book { get; private set; }

    /// <summary>The profile in use. Changes made in the window go to this one.</summary>
    public Profile Current => Book.Profiles.First(p => p.Name == _current);

    /// <summary>Raised when anything about the profiles changed, or another one is in use.</summary>
    public event Action? Changed;

    /// <summary>Raised with the reason when a change works now but was not saved.</summary>
    public event Action<string>? NotSaved;

    /// <summary>Changes the profile in use.</summary>
    public void Change(Func<Profile, Profile> change)
    {
        var old = Current;
        var changed = change(old);
        _current = changed.Name;
        Save(Book with
        {
            Picked = Book.Picked == old.Name ? changed.Name : Book.Picked,
            Profiles = Book.Profiles.Select(p => p == old ? changed : p).ToList(),
        });
    }

    public void Pick(string name)
    {
        if (Book.Picked == name && _current == name) return;
        _current = name;
        Save(Book with { Picked = name });
    }

    public void Add(Profile profile)
    {
        _current = profile.Name;
        Save(Book with { Picked = profile.Name, Profiles = [.. Book.Profiles, profile] });
    }

    /// <summary>Removes the profile in use. The last one always stays.</summary>
    public void RemoveCurrent()
    {
        if (Book.Profiles.Count == 1) return;
        var left = Book.Profiles.Where(p => p.Name != _current).ToList();
        _current = left.Any(p => p.Name == Book.Picked) ? Book.Picked : left[0].Name;
        Save(Book with { Picked = _current, Profiles = left });
    }

    public void SetSwitchesByItself(bool on) => Save(Book with { SwitchesByItself = on });

    /// <summary>Uses the profile of the program in front, or the picked one if it has none.</summary>
    public void Follow(string? program)
    {
        if (!Book.SwitchesByItself || program is null) return;
        string wanted = Book.Profiles.FirstOrDefault(p => string.Equals(p.Program, program, StringComparison.OrdinalIgnoreCase))?.Name ?? Book.Picked;
        if (wanted == _current) return;
        _current = wanted;
        Engine.Use(Current);
        Changed?.Invoke();
    }

    public void Dispose() => Engine.Dispose();

    private void Save(ProfileBook book)
    {
        Book = book;
        Engine.Use(Current);
        Changed?.Invoke();
        try
        {
            ProfileStore.Save(book);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            NotSaved?.Invoke(e.Message);
        }
    }
}