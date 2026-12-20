using BetterJoy.Forms;
using System;
using Xunit;

namespace BetterJoy.Tests;

public class CalibrationCountdownTests
{
    private sealed class FakeCalibrationTimer : ICalibrationTimer
    {
        public event EventHandler? Tick;
        public bool Started;
        public bool Stopped;
        public bool Disposed;

        public void Start() => Started = true;

        public void Stop() => Stopped = true;

        public void Dispose() => Disposed = true;

        public void FireTick() => Tick?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public void Cancel_StopsAndDisposesTimer()
    {
        var timer = new FakeCalibrationTimer();
        var countdown = new CalibrationCountdown(timer, count: 3);

        countdown.Cancel();

        Assert.True(timer.Stopped);
        Assert.True(timer.Disposed);
    }

    [Fact]
    public void IsCurrent_WithStaleSender_ReturnsFalse()
    {
        var current = new FakeCalibrationTimer();
        var stale = new FakeCalibrationTimer();
        var countdown = new CalibrationCountdown(current, count: 3);

        Assert.False(countdown.IsCurrent(stale));
        Assert.True(countdown.IsCurrent(current));
    }

    [Fact]
    public void Completed_FiresOnlyWhenCountReachesZero()
    {
        var timer = new FakeCalibrationTimer();
        var countdown = new CalibrationCountdown(timer, count: 3);
        var ticked = 0;
        var completed = 0;
        countdown.Ticked += (_, _) => ticked++;
        countdown.Completed += (_, _) => completed++;

        timer.FireTick(); // 3 -> 2
        timer.FireTick(); // 2 -> 1
        timer.FireTick(); // 1 -> 0

        Assert.Equal(3, ticked);
        Assert.Equal(0, completed);

        timer.FireTick(); // 0 -> completed + cancel

        Assert.Equal(3, ticked);
        Assert.Equal(1, completed);
        Assert.True(timer.Stopped);
        Assert.True(timer.Disposed);
    }
}
