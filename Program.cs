using System.Windows;

static class Program
{
    [STAThread]
    private static void Main()
    {
        // A second copy would read the first copy's virtual controller as a real one.
        using var single = new Mutex(true, "ControllerHold", out bool first);
        if (!first)
        {
            MessageBox.Show("Controller Hold is already open.", "Controller Hold");
            return;
        }

        var app = new Application();
        app.Resources.MergedDictionaries.Add(
            new ResourceDictionary { Source = new Uri("pack://application:,,,/Windows/Theme.xaml") });
        app.Run(new MainWindow());
    }
}
