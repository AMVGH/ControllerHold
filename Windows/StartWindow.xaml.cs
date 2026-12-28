using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

/// <summary>Shows what is being loaded until the main window is ready.</summary>
internal partial class StartWindow : Window
{
    private static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(250);

    public StartWindow()
    {
        InitializeComponent();
        var grow = new DoubleAnimation(0.8, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
        LogoSize.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        LogoSize.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    /// <summary>Names a step and does it away from the window's thread. Every step stays readable for a moment.</summary>
    /// <param name="done">How much is loaded after it, from 0 to 1.</param>
    public async Task<T> Run<T>(string step, double done, Func<T> work)
    {
        const int shortestMs = 250;
        Step.Text = step;
        var shown = Task.Delay(shortestMs);
        var result = await Task.Run(work);
        Progress.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(done, Glide));
        await shown;
        return result;
    }
}