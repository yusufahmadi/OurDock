using System.Windows.Threading;

namespace OurDock.Services;

public static class FocusTimerService
{
    private static readonly DispatcherTimer Timer;
    private static TimeSpan _duration = TimeSpan.FromMinutes(25);
    private static TimeSpan _remaining = TimeSpan.FromMinutes(25);
    private static bool _isRunning;
    private static string _label = "Focus";

    public static event Action? StateChanged;
    public static event Action? Completed;

    static FocusTimerService()
    {
        Timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        Timer.Tick += (_, _) =>
        {
            if (!_isRunning) return;
            if (_remaining.TotalSeconds > 1)
            {
                _remaining = _remaining.Subtract(TimeSpan.FromSeconds(1));
                StateChanged?.Invoke();
            }
            else
            {
                _remaining = TimeSpan.Zero;
                _isRunning = false;
                Timer.Stop();
                StateChanged?.Invoke();
                try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                Completed?.Invoke();
            }
        };
    }

    public static bool IsRunning => _isRunning;
    public static TimeSpan Duration => _duration;
    public static TimeSpan Remaining => _remaining;
    public static string Label => _label;

    public static string FormattedRemaining
        => _remaining.TotalHours >= 1
            ? $"{(int)_remaining.TotalHours}:{_remaining.Minutes:D2}:{_remaining.Seconds:D2}"
            : $"{_remaining.Minutes:D2}:{_remaining.Seconds:D2}";

    public static void SetPreset(int minutes, string label)
    {
        _isRunning = false;
        Timer.Stop();
        _duration = TimeSpan.FromMinutes(Math.Max(1, minutes));
        _remaining = _duration;
        _label = label;
        StateChanged?.Invoke();
    }

    public static void AdjustMinutes(int delta)
    {
        int totalMins = Math.Clamp((int)Math.Ceiling(_remaining.TotalMinutes) + delta, 1, 180);
        _remaining = TimeSpan.FromMinutes(totalMins);
        if (!_isRunning)
            _duration = _remaining;
        StateChanged?.Invoke();
    }

    public static void ToggleStartPause()
    {
        if (_remaining <= TimeSpan.Zero)
            _remaining = _duration;

        _isRunning = !_isRunning;
        if (_isRunning) Timer.Start();
        else Timer.Stop();
        StateChanged?.Invoke();
    }

    public static void Reset()
    {
        _isRunning = false;
        Timer.Stop();
        _remaining = _duration;
        StateChanged?.Invoke();
    }
}
