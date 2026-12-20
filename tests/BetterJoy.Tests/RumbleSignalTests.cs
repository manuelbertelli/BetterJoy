using BetterJoy.Controller;
using System;
using Xunit;

namespace BetterJoy.Tests;

public class RumbleSignalTests
{
    [Fact]
    public void RumbleSignal_DoubleRelease_DoesNotThrow()
    {
        using var signal = new RumbleSignal();

        signal.Release();
        var exception = Record.Exception(signal.Release);

        Assert.Null(exception);
    }
}
