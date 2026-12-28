using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

/// <summary>Picks, names and deletes profiles, and ties them to programs.</summary>
internal partial class ProfilesPage : UserControl, IPage
{
    private readonly Workspace _workspace;
    private bool _showing;

    public ProfilesPage(Workspace workspace)
    {
        InitializeComponent();
        _workspace = workspace;
        ProfileName.MaxLength = Profile.MaxNameLength;
        workspace.Changed += ShowProfiles;
        Loaded += (_, _) => ShowPrograms();
        ShowProfiles();
    }

    public void Refresh()
    {
        // Everything here only changes with the profiles.
    }

    private void ShowProfiles()
    {
        _showing = true;
        List.Children.Clear();
        foreach (var profile in _workspace.Book.Profiles)
        {
            var row = new RadioButton
            {
                Content = profile.Program is null ? profile.Name : $"{profile.Name}  ({profile.Program})",
                GroupName = "Profiles",
                IsChecked = profile.Name == _workspace.Current.Name,
                Style = (Style)FindResource("Nav"),
            };
            row.Checked += (_, _) => { if (!_showing) _workspace.Pick(profile.Name); };
            List.Children.Add(row);
        }

        var current = _workspace.Current;
        ProfileName.Text = current.Name;
        ProgramText.Text = current.Program ?? "Any program without its own profile, while this one is selected";
        NoProgram.IsEnabled = current.Program is not null;
        Delete.IsEnabled = _workspace.Book.Profiles.Count > 1;
        ByItself.IsChecked = _workspace.Book.SwitchesByItself;
        Problem.Visibility = Visibility.Collapsed;
        _showing = false;
    }

    private void ShowPrograms()
    {
        OpenPrograms.Children.Clear();
        foreach (string program in Programs.Open())
        {
            var button = new Button { Content = program, Margin = new Thickness(3), Style = (Style)FindResource("Quiet.Button") };
            button.Click += (_, _) => Use(program);
            OpenPrograms.Children.Add(button);
        }
    }

    private void Use(string program)
    {
        var other = _workspace.Book.Profiles.FirstOrDefault(p => p != _workspace.Current && string.Equals(p.Program, program, StringComparison.OrdinalIgnoreCase));
        if (other is not null) ShowProblem($"{program} already uses the profile {other.Name}.");
        else _workspace.Change(p => p with { Program = program });
    }

    private void OnNoProgram(object sender, RoutedEventArgs e) => _workspace.Change(p => p with { Program = null });

    private void OnLookAgain(object sender, RoutedEventArgs e) => ShowPrograms();

    private void OnNew(object sender, RoutedEventArgs e) => _workspace.Add(Profile.Plain(FreeName("New profile")));

    private void OnCopy(object sender, RoutedEventArgs e) =>
        _workspace.Add(_workspace.Current with { Name = FreeName(_workspace.Current.Name), Program = null });

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        string question = $"Delete the profile {_workspace.Current.Name}? This cannot be undone.";
        if (MessageBox.Show(Window.GetWindow(this)!, question, "Inputsmith", MessageBoxButton.OKCancel) == MessageBoxResult.OK) _workspace.RemoveCurrent();
    }

    private void OnByItself(object sender, RoutedEventArgs e) => _workspace.SetSwitchesByItself(ByItself.IsChecked == true);

    private void OnNameKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Rename();
    }

    private void OnNameDone(object sender, RoutedEventArgs e) => Rename();

    private void Rename()
    {
        string name = ProfileName.Text.Trim();
        if (name == _workspace.Current.Name) Problem.Visibility = Visibility.Collapsed;
        else if (name == "") ShowProblem("Enter a name.");
        else if (_workspace.Book.Profiles.Any(p => p.Name == name)) ShowProblem("Another profile already has this name.");
        else _workspace.Change(p => p with { Name = name });
    }

    private void ShowProblem(string text)
    {
        Problem.Text = text;
        Problem.Visibility = Visibility.Visible;
    }

    private string FreeName(string wanted)
    {
        string name = wanted;
        for (int i = 2; _workspace.Book.Profiles.Any(p => p.Name == name); i++)
        {
            string end = $" {i}";
            name = wanted[..Math.Min(wanted.Length, Profile.MaxNameLength - end.Length)] + end;
        }
        return name;
    }
}