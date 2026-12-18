using System;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Owns the countdown used by a timed round phase.
/// </summary>
internal sealed class RoundTimer : IDisposable
{
    private readonly Timer _timer;

    public double RemainingSeconds => _timer.TimeLeft;

    public event Action? TimedOut;

    public RoundTimer(Timer timer)
    {
        _timer = timer ?? throw new ArgumentNullException(nameof(timer));
        _timer.Timeout += OnTimerTimeout;
    }

    public bool Start(double durationSeconds, double elapsedSeconds)
    {
        Stop();

        double duration = Math.Max(0.1, durationSeconds);
        double elapsed = Math.Max(0.0, elapsedSeconds);
        double remaining = duration - elapsed;
        if (remaining <= 0.0)
        {
            return false;
        }

        _timer.WaitTime = remaining;
        _timer.Start();
        return true;
    }

    public void Stop()
    {
        _timer.Stop();
    }

    public void Dispose()
    {
        _timer.Timeout -= OnTimerTimeout;
        _timer.Stop();
    }

    private void OnTimerTimeout()
    {
        TimedOut?.Invoke();
    }
}
