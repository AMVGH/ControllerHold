using System.Windows;

static class Program
{
    private const string Name = "Inputsmith";

    [STAThread]
    private static void Main()
    {
        // A second copy would read the first copy's virtual controller as a real one. So would one from before the new name.
        using var single = new Mutex(true, Name, out bool first);
        using var older = new Mutex(true, "ControllerHold", out bool noOlder);
        if (!first || !noOlder)
        {
            MessageBox.Show(first ? "Close Controller Hold first. Inputsmith is its new version." : "Inputsmith is already open.", Name);
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(
            new ResourceDictionary { Source = new Uri("pack://application:,,,/Windows/Theme.xaml") });

        Workspace? workspace = null;
        app.Startup += async (_, _) => workspace = await Start(app);
        app.Run();
        workspace?.Dispose();
        SessionLog.Clear();
    }

    private static async Task<Workspace> Start(Application app)
    {
        var start = new StartWindow();
        start.Show();

        await start.Run("Clearing the last log", 0.2, () => { SessionLog.Clear(); return true; });
        var book = await start.Run("Loading profiles", 0.45, ProfileStore.Load);
        var ready = new TaskCompletionSource();
        var workspace = await start.Run("Starting keyboard and controllers", 0.8, () => new Workspace(book, ready.Task));
        await start.Run("Opening", 1, () => true);

        var main = new MainWindow(workspace, ready.SetResult);
        main.Closed += (_, _) => app.Shutdown();
        app.MainWindow = main;
        main.Show();
        start.Close();
        return workspace;
    }
}