using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>Records one press in the game, then lets the user mark the full bar in it.</summary>
internal partial class BarWindow : Window
{
    private const int FrameMs = 30;
    private const int MaxFrames = 60;
    private const int MaxRecordingMs = 10_000;
    private const int MinPressMs = 250;

    private readonly Engine _engine;
    private readonly CancellationTokenSource _closed = new();
    private Recording? _recording;
    private Point? _dragStart;

    public BarWindow(Engine engine)
    {
        InitializeComponent();
        _engine = engine;
        Loaded += async (_, _) => await Record();
    }

    /// <summary>The bar, once the window has been accepted.</summary>
    public Bar? Result { get; private set; }

    /// <summary>Pictures of one whole monitor during a press, and where that monitor is.</summary>
    private sealed record Recording(int Left, int Top, List<Frame> Frames);

    protected override void OnClosed(EventArgs e)
    {
        _closed.Cancel();
        _engine.Passthrough = false;
        base.OnClosed(e);
    }

    private async Task Record()
    {
        _recording = null;
        Result = null;
        Topmost = false;
        Use.IsEnabled = false;
        Controls.Visibility = Visibility.Hidden;
        Box.Visibility = Visibility.Collapsed;
        Picture.Source = null;
        Message.Text = $"Click into your game, then hold the button that fills the bar until it is full and let go. Quick taps are ignored. This window comes back when it has the recording.";

        // The real length counts here, whatever hold the button has.
        _engine.Passthrough = true;
        try
        {
            _recording = await Task.Run(() => Capture(_closed.Token));
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Message.Text = "The screen could not be recorded. " + e.Message;
        }
        finally
        {
            _engine.Passthrough = false;
        }

        Controls.Visibility = Visibility.Visible;
        if (_recording is null) return;

        var last = _recording.Frames[^1];
        Shot.Width = last.Width;
        Shot.Height = last.Height;
        Moment.Maximum = _recording.Frames.Count - 1;
        Moment.Value = Moment.Maximum;
        ShowMoment();
        Message.Text = "Move the slider to a moment when the bar is full or nearly full, then draw a box around the whole bar.";
        Topmost = true;
        Activate();
    }

    private Recording Capture(CancellationToken stop)
    {
        // Triggers are often held for sprinting, so they only count if one is set to Variable.
        var counted = ~(PadButton.L2 | PadButton.R2) | _engine.VariableButtons;
        PadButton Pressed() => _engine.Status.Pressed & counted;
        void Wait(int ms)
        {
            stop.WaitHandle.WaitOne(ms);
            stop.ThrowIfCancellationRequested();
        }

        while (true)
        {
            while (Pressed() != PadButton.None) Wait(5);
            while (Pressed() == PadButton.None) Wait(5);
            if (RecordPress(Pressed(), () => Pressed(), Wait) is { } recording) return recording;
        }
    }

    /// <summary>Records until the button is let go. Null if that was too soon to be the right press.</summary>
    private static Recording? RecordPress(PadButton button, Func<PadButton> pressed, Action<int> wait)
    {
        var (left, top, width, height) = ScreenGrab.ActiveMonitor();
        using var grab = new ScreenGrab(width, height);
        var clock = Stopwatch.StartNew();
        var frames = new Queue<Frame>();
        while ((pressed() & button) != 0 && clock.ElapsedMilliseconds < MaxRecordingMs)
        {
            double started = clock.Elapsed.TotalMilliseconds;
            frames.Enqueue(grab.Grab(left, top, started));
            if (frames.Count > MaxFrames) frames.Dequeue();
            wait(Math.Max(1, FrameMs - (int)(clock.Elapsed.TotalMilliseconds - started)));
        }

        if (clock.ElapsedMilliseconds < MinPressMs) return null;

        // The screen is a little behind the controller.
        frames.Enqueue(grab.Grab(left, top, clock.Elapsed.TotalMilliseconds));
        return new Recording(left, top, [.. frames]);
    }

    private async void OnAgain(object sender, RoutedEventArgs e) => await Record();

    private void OnMomentChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ShowMoment();

    private void ShowMoment()
    {
        if (_recording is null) return;
        var frame = _recording.Frames[(int)Moment.Value];
        Picture.Source = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null, frame.Pixels, frame.Width * 4);
        Box.Visibility = Visibility.Collapsed;
        Use.IsEnabled = false;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (_recording is null) return;
        _dragStart = e.GetPosition(Shot);
        Shot.CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is { } start) ShowBox(new Rect(start, e.GetPosition(Shot)));
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStart is not { } start || _recording is null) return;
        _dragStart = null;
        Shot.ReleaseMouseCapture();
        Select(_recording, new Rect(start, e.GetPosition(Shot)));
    }

    private void ShowBox(Rect r)
    {
        Canvas.SetLeft(Box, r.X);
        Canvas.SetTop(Box, r.Y);
        Box.Width = r.Width;
        Box.Height = r.Height;
        Box.Visibility = Visibility.Visible;
    }

    private void Select(Recording recording, Rect r)
    {
        var frame = recording.Frames[(int)Moment.Value];
        Use.IsEnabled = false;
        if (Bar.Find(frame, (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height) is not { } bar)
        {
            ShowBox(r);
            Message.Text = "No filled bar was found in that box. Pick a moment when the fill is high and draw the box closely around the whole bar.";
            return;
        }

        ShowBox(new Rect(bar.Left - recording.Left - 2, bar.Top - recording.Top - 2, bar.Width + 4, bar.Height + 4));
        Result = bar;
        Use.IsEnabled = true;

        // Read the recording the way a real hold would, so a bad choice shows up here and not in the game.
        var reader = Result.CreateReader();
        foreach (var f in recording.Frames) reader.Add(Crop(f, Result, recording));
        Message.Text = reader.FullAt is { } full
            ? $"Bar found, {bar.Width} by {bar.Height} pixels. In this press it was full after about {full:0} ms."
            : "This bar was found, but its rise could not be followed in the recording. Check that the box covers the whole bar, or record again.";
    }

    private static Frame Crop(Frame frame, Bar bar, Recording recording)
    {
        int left = bar.ZoneLeft - recording.Left, top = bar.ZoneTop - recording.Top;
        var pixels = new int[bar.ZoneWidth * bar.ZoneHeight];
        for (int y = 0; y < bar.ZoneHeight; y++)
        {
            for (int x = 0; x < bar.ZoneWidth; x++)
            {
                int fx = left + x, fy = top + y;
                if (fx >= 0 && fy >= 0 && fx < frame.Width && fy < frame.Height)
                    pixels[y * bar.ZoneWidth + x] = frame.Pixels[fy * frame.Width + fx];
            }
        }
        return new Frame(bar.ZoneLeft, bar.ZoneTop, bar.ZoneWidth, bar.ZoneHeight, pixels, frame.TimeMs);
    }

    private void OnUse(object sender, RoutedEventArgs e) => DialogResult = true;
}
