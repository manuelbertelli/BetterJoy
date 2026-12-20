using System;

namespace BetterJoy.Forms;

/// <summary>Seam over a WinForms timer so the calibration countdown is testable.
/// The <see cref="Tick"/> event's sender is the ICalibrationTimer instance itself
/// (not the underlying System.Windows.Forms.Timer), so the countdown's identity
/// check works identically in production and in tests.</summary>
public interface ICalibrationTimer : IDisposable
{
    event EventHandler Tick;
    void Start();
    void Stop();
}

public sealed class WinFormsCalibrationTimer : ICalibrationTimer
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    public event EventHandler? Tick;

    public WinFormsCalibrationTimer()
    {
        // Forward the WinForms tick with THIS wrapper as the sender, so the
        // countdown's identity check (IsCurrent) sees the wrapper, not the
        // underlying System.Windows.Forms.Timer.
        _timer.Tick += (_, e) => Tick?.Invoke(this, e);
    }

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    public void Dispose() => _timer.Dispose();
}

/// <summary>
/// One countdown step of the calibration flow. Owns its timer and remaining
/// seconds (no shared state). Fires <see cref="Ticked"/> on each countdown
/// frame and <see cref="Completed"/> once the count reaches zero.
/// <see cref="Cancel"/> stops+disposes the timer, so a stale tick can never
/// drive a later step.
/// </summary>
public sealed class CalibrationCountdown : IDisposable
{
    private readonly ICalibrationTimer _timer;
    private int _remaining;

    public CalibrationCountdown(ICalibrationTimer timer, int count)
    {
        _timer = timer;
        _remaining = count;
        _timer.Tick += OnTimerTick;
    }

    public int Remaining => _remaining;

    public event EventHandler? Ticked;

    public event EventHandler? Completed;

    /// <summary>Identity check: a tick belongs to this countdown only if it
    /// comes from its own timer (a stale timer's tick is ignored).</summary>
    public bool IsCurrent(object? sender) => ReferenceEquals(sender, _timer);

    public void Start() => _timer.Start();

    /// <summary>One manual tick, used to show the first countdown frame before
    /// the timer starts.</summary>
    public void Pulse() => OnTimerTick(_timer, EventArgs.Empty);

    public void Cancel()
    {
        _timer.Stop();
        _timer.Dispose();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (!IsCurrent(sender))
        {
            return;
        }

        if (_remaining <= 0)
        {
            Cancel();
            Completed?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            Ticked?.Invoke(this, EventArgs.Empty);
            _remaining--;
        }
    }

    public void Dispose() => Cancel();
}
