using BetterJoy.Controller;
using BetterJoy.Hardware.SubCommand;
using BetterJoy.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Orchestration tests for the Home LED path: the real <see cref="Joycon"/>
/// send loop is driven against the fake HID device, so the 0x38 write rate and
/// the transition-only behavior are checked without a physical controller.
/// </summary>
public class HomeLightOrchestrationTests
{
    private sealed class CaptureLogger : ILogger
    {
        private readonly List<string> _messages = [];
        private readonly object _lock = new();

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_lock)
                {
                    return _messages.ToArray();
                }
            }
        }

        public event Action<string, LogLevel, Exception?>? OnMessageLogged;

        public void Log(string message, LogLevel level = LogLevel.Info)
        {
            lock (_lock)
            {
                _messages.Add(message);
            }

            OnMessageLogged?.Invoke(message, level, null);
        }

        public void Log(string message, Exception exception, LogLevel level = LogLevel.Error)
        {
            lock (_lock)
            {
                _messages.Add(message);
            }

            OnMessageLogged?.Invoke(message, level, exception);
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeView : IControllerView
    {
        public bool AllowCalibration => false;

        public short[]? ActiveCalibrationMotionData(string serialOrMac) => null;

        public ushort[]? ActiveCaliSticksData(string serialOrMac) => null;

        public void Tooltip(string message) { }

        public void SetBatteryColor(Joycon controller, BatteryLevel batteryLevel) { }

        public void SetCharging(Joycon controller, bool charging) { }

        public void AddController(Joycon controller) { }

        public void RemoveController(Joycon controller) { }

        public void JoinJoycon(Joycon controller, Joycon other) { }

        public void SplitJoycon(Joycon controller, Joycon other) { }

        public bool TryGetPrimaryScreenSize(out int width, out int height)
        {
            width = 1920;
            height = 1080;
            return true;
        }
    }

    [Fact]
    public void SetHomeLight_ProController_WritesTheEncodedPatternAsSubcommand0x38()
    {
        var device = new FakeControllerDevice();
        var joycon = CreateJoycon(ControllerType.Pro, device);

        Assert.True(joycon.SetHomeLight(new HomeLightState(HomeLightPattern.BlinkSlow, 100)));

        var write = Assert.Single(device.Writes);
        Assert.Equal(0x01, write.Data[0]);
        Assert.Equal((byte)SubCommandOperation.SetHomeLight, write.Data[10]);
        Assert.Equal(new byte[] { 0x2F, 0xF0, 0xF0, 0x08, 0x02 }, Arguments(write.Data, 5));
    }

    [Theory]
    [InlineData(ControllerType.Pro, true)]
    [InlineData(ControllerType.JoyconRight, true)]
    [InlineData(ControllerType.JoyconLeft, false)]
    [InlineData(ControllerType.SNES, false)]
    public void SetHomeLight_OnlyControllersWithAHomeRingAreWritten(ControllerType type, bool supported)
    {
        var device = new FakeControllerDevice();
        var joycon = CreateJoycon(type, device);

        joycon.SetHomeLight(new HomeLightState(HomeLightPattern.Steady, 100));

        Assert.Equal(supported ? 1 : 0, device.Writes.Count);
    }

    [Fact]
    public async Task SendCommands_WritesOncePerTransition_AndDoesNotFlood()
    {
        var device = new FakeControllerDevice();
        var logger = new CaptureLogger();
        var joycon = CreateJoycon(ControllerType.Pro, device, logger);
        joycon.Config.DebugType = Joycon.DebugType.Comms;

        SetReady(joycon);
        joycon.Battery = BatteryLevel.Full;
        joycon.Charging = false;
        MarkBatteryReported(joycon);

        using var cts = new CancellationTokenSource();
        var sendTask = Task.Run(() =>
        {
            try
            {
                SendCommands(joycon, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }
        });

        // Ready event: exactly one steady-100% write (the default config).
        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[] { 0x0F, 0xF0, 0xF0, 0x11 }, Arguments(HomeLightWrites(device)[0], 4));

        // A battery change wakes the loop: one slow-blink write.
        joycon.Battery = BatteryLevel.Low;
        Invoke(joycon, "BatteryChanged");

        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 2, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[] { 0x2F, 0xF0, 0xF0, 0x08, 0x02 }, Arguments(HomeLightWrites(device)[1], 5));

        // Waking without a state change must not write again.
        Invoke(joycon, "BatteryChanged");
        Thread.Sleep(200);
        Assert.Equal(2, HomeLightWrites(device).Length);

        // Charging takes precedence over the low-battery blink: breathe.
        joycon.Charging = true;
        Invoke(joycon, "ChargingChanged");

        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 3, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[]
        {
            0xA8, 0x00, 0x14, 0x20, 0x30, 0xBE, 0x40, 0x30, 0xFE, 0x21,
            0x40, 0xA4, 0x60, 0x60, 0x10, 0x50, 0x32,
        }, Arguments(HomeLightWrites(device)[2], 17));

        // The loop keeps waking while idle, but an unchanged pattern is not re-sent.
        Thread.Sleep(200);
        Assert.Equal(3, HomeLightWrites(device).Length);

        // A config change applies without a restart (ApplyConfig wakes the loop).
        joycon.Config.HomeLEDIntensity = 40;
        joycon.ApplyConfig(showErrors: false);

        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 4, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[]
        {
            0xA8, 0x00, 0x02, 0x20, 0x30, 0x46, 0x40, 0x30, 0x66, 0x21,
            0x40, 0x42, 0x60, 0x60, 0x00, 0x50, 0x32,
        }, Arguments(HomeLightWrites(device)[3], 17));

        Thread.Sleep(200);
        Assert.Equal(4, HomeLightWrites(device).Length);

        // The controller reports level "Full" while charging on USB (raw 0x09 =
        // Full + charging), but the charging bit is still set, so the breathe
        // must continue — no new write.
        joycon.Battery = BatteryLevel.Full;
        Invoke(joycon, "BatteryChanged");
        Thread.Sleep(200);
        Assert.Equal(4, HomeLightWrites(device).Length);

        // Charging ends when the firmware clears the charging bit: back to steady.
        joycon.Charging = false;
        Invoke(joycon, "ChargingChanged");

        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 5, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[] { 0x0F, 0x60, 0x60, 0x11 }, Arguments(HomeLightWrites(device)[4], 4));

        Thread.Sleep(200);
        Assert.Equal(5, HomeLightWrites(device).Length);

        // A soft reconnect can drop the controller's Home LED pattern: the app
        // must re-apply the current state even though it did not change.
        Invoke(joycon, "ResetHomeLight");

        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 6, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[] { 0x0F, 0x60, 0x60, 0x11 }, Arguments(HomeLightWrites(device)[5], 4));

        Thread.Sleep(200);
        Assert.Equal(6, HomeLightWrites(device).Length);

        // Comms log: exactly one 0x38 line per transition (reconnect included), no flood.
        Assert.Equal(6, logger.Messages.Count(m => m.Contains("Subcommand 38 sent", StringComparison.Ordinal)));

        cts.Cancel();
        await sendTask;
    }

    [Fact]
    public async Task SendCommands_WaitsForTheFirstBatteryReport_ThenWritesTheRealPatternOnce()
    {
        var device = new FakeControllerDevice();
        var joycon = CreateJoycon(ControllerType.Pro, device);

        SetReady(joycon);

        using var cts = new CancellationTokenSource();
        var sendTask = Task.Run(() =>
        {
            try
            {
                SendCommands(joycon, cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }
        });

        // No battery report yet: the loop must wait instead of writing steady.
        Thread.Sleep(200);
        Assert.Empty(HomeLightWrites(device));

        // First report parsed: the send loop wakes and writes the real pattern
        // exactly once (no steady default before it).
        joycon.Battery = BatteryLevel.Critical;
        MarkBatteryReported(joycon);
        Invoke(joycon, "BatteryChanged");

        Assert.True(SpinWait.SpinUntil(() => HomeLightWrites(device).Length == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal(new byte[] { 0x28, 0xF0, 0xF0, 0x02, 0x02 }, Arguments(HomeLightWrites(device)[0], 5));

        Thread.Sleep(200);
        Assert.Single(HomeLightWrites(device));

        cts.Cancel();
        await sendTask;
    }

    private static Joycon CreateJoycon(ControllerType type, FakeControllerDevice device, ILogger? logger = null)
    {
        return new Joycon(
            logger: logger,
            view: new FakeView(),
            device: device,
            path: "test-path",
            serialNum: "test-serial",
            isUSB: false,
            id: 0,
            type: type);
    }

    private static byte[] Arguments(byte[] packet, int count) => packet.AsSpan(11, count).ToArray();

    private static byte[][] HomeLightWrites(FakeControllerDevice device)
    {
        return device.Writes
            .Where(w => w.Data.Length > 10 && w.Data[10] == (byte)SubCommandOperation.SetHomeLight)
            .Select(w => w.Data)
            .ToArray();
    }

    private static void SetReady(Joycon joycon)
    {
        var field = typeof(Joycon).GetField("_state", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var state = (ControllerStateMachine)field.GetValue(joycon)!;
        state.TryTransition(ControllerStatus.Attached);
    }

    private static void Invoke(Joycon joycon, string methodName)
    {
        var method = typeof(Joycon).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance)!;
        method.Invoke(joycon, null);
    }

    private static void MarkBatteryReported(Joycon joycon)
    {
        var field = typeof(Joycon).GetField("_batteryReported", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((ManualResetEventSlim)field.GetValue(joycon)!).Set();
    }

    private static void SendCommands(Joycon joycon, CancellationToken token)
    {
        var method = typeof(Joycon).GetMethod("SendCommands", BindingFlags.NonPublic | BindingFlags.Instance)!;

        try
        {
            method.Invoke(joycon, [token]);
        }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
        }
    }
}
