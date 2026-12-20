using BetterJoy.Logging;
using BetterJoy.Threading;
using System;
using System.Collections.Generic;
using System.Threading.Channels;
using System.Threading.Tasks;
using Xunit;

namespace BetterJoy.Tests;

public class ThreadBoundaryTests
{
    private sealed class RecordingLogger : ILogger
    {
        public List<string> Messages { get; } = [];

        public event Action<string, LogLevel, Exception?>? OnMessageLogged
        {
            add { }
            remove { }
        }

        public void Log(string message, LogLevel level = LogLevel.Info) => Messages.Add(message);

        public void Log(string message, Exception exception, LogLevel level = LogLevel.Error) => Messages.Add(message);

        public void Dispose() { }
    }

    [Fact]
    public void SafeRun_ThrowingAction_DoesNotRethrow()
    {
        var logger = new RecordingLogger();

        var exception = Record.Exception(() =>
            ThreadBoundary.SafeRun(() => throw new InvalidOperationException("boom"), logger));

        Assert.Null(exception);
        Assert.NotEmpty(logger.Messages);
    }

    [Fact]
    public async Task NotificationLoop_ThrowingHandler_ContinuesToNext()
    {
        var channel = Channel.CreateUnbounded<int>();
        channel.Writer.TryWrite(1);
        channel.Writer.TryWrite(2);
        channel.Writer.TryWrite(3);
        channel.Writer.Complete();
        var processed = new List<int>();
        var logger = new RecordingLogger();

        await NotificationLoop.ProcessAsync(channel.Reader, item =>
        {
            processed.Add(item);
            if (item == 1)
            {
                throw new InvalidOperationException("handler failed");
            }
        }, logger);

        Assert.Equal([1, 2, 3], processed);
        Assert.NotEmpty(logger.Messages);
    }
}
