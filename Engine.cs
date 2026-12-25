using System.Diagnostics;
using System.IO;
using HidSharp;

/// <summary>What the window shows. Replaced as a whole, never edited.</summary>
sealed record EngineStatus(bool ControllerConnected, bool OutputReady, Ds4Button Pressed, Ds4Button Active);

/// <summary>Reads the PS4 controller on its own thread and drives the virtual one.</summary>
sealed class Engine : IDisposable
{
    private const int OutputRetryMs = 3000;

    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Mapper _mapper = new();
    private readonly Thread _thread;

    private volatile IReadOnlyList<Mapping> _mappings;
    private volatile EngineStatus _status = new(false, false, Ds4Button.None, Ds4Button.None);
    private volatile bool _enabled = true;
    private VirtualPad? _pad;
    private long _nextOutputTry;
    private string? _lastError;

    public Engine(IReadOnlyList<Mapping> mappings)
    {
        _mappings = mappings;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Controller" };
        _thread.Start();
    }

    public EngineStatus Status => _status;

    /// <summary>While off, holds are cleared and the virtual controller is unplugged.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public void SetMappings(IReadOnlyList<Mapping> mappings) => _mappings = mappings;

    public void Dispose()
    {
        _stop.Cancel();
        _thread.Join();
        _stop.Dispose();
    }

    private void Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            using var stream = Ds4.TryOpen();
            if (stream is not null) ReadUntilDisconnected(stream);

            // Never leave a button stuck down after a disconnect.
            _mapper.Reset();
            if (_enabled) Send(XboxState.Neutral);
            else Unplug();
            _status = new(false, _pad is not null, Ds4Button.None, Ds4Button.None);
            _stop.Token.WaitHandle.WaitOne(500);
        }

        _pad?.Dispose();
    }

    private void ReadUntilDisconnected(HidStream stream)
    {
        var buffer = new byte[stream.Device.GetMaxInputReportLength()];
        var state = Ds4State.Neutral;

        while (!_stop.IsCancellationRequested)
        {
            try
            {
                int length = stream.Read(buffer);
                if (Ds4.TryParse(buffer.AsSpan(0, length), out var latest)) state = latest;
            }
            catch (TimeoutException)
            {
                // No new report: keep the last state and let the timers advance.
            }
            catch (IOException)
            {
                return;
            }

            if (_enabled)
            {
                _mapper.SetMappings(_mappings);
                Send(_mapper.Apply(state, _clock.ElapsedMilliseconds));
            }
            else
            {
                _mapper.Reset();
                Unplug();
            }
            _status = new(true, _pad is not null, state.Buttons, _mapper.Active);
        }
    }

    private void Unplug()
    {
        _pad?.Dispose();
        _pad = null;
        _nextOutputTry = 0;
    }

    /// <summary>Sends to the virtual controller, connecting it first if needed.</summary>
    private void Send(XboxState state)
    {
        if (_pad is null && _clock.ElapsedMilliseconds < _nextOutputTry) return;

        try
        {
            _pad ??= new VirtualPad();
            _pad.Send(state);
        }
        catch (Exception e)
        {
            // The driver is missing or went away. The window reports it, and this retries.
            Log(e);
            _pad?.Dispose();
            _pad = null;
            _nextOutputTry = _clock.ElapsedMilliseconds + OutputRetryMs;
        }
    }

    /// <summary>Records each new kind of failure once, in errors.log next to the program.</summary>
    private void Log(Exception e)
    {
        if (e.Message == _lastError) return;
        _lastError = e.Message;

        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "errors.log"), $"{DateTime.Now:u} {e}\n\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            // Logging must never stop the controller.
        }
    }
}
