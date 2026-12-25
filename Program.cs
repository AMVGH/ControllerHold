using System.Windows;

static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new Application();
        app.Resources.MergedDictionaries.Add(
            new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });
        app.Run(new MainWindow());
    }
}
