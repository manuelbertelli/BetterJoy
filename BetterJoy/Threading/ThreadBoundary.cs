using BetterJoy.Logging;
using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace BetterJoy.Threading;

public static class ThreadBoundary
{
    public static void SafeRun(Action action, ILogger? logger, string context = "Unhandled exception on background thread.")
    {
        try
        {
            action();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            logger?.Log(context, e);
        }
    }

    public static async Task SafeRunAsync(Func<Task> action, ILogger? logger, string context = "Unhandled exception on background task.")
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            logger?.Log(context, e);
        }
    }
}

public static class NotificationLoop
{
    public static async Task ProcessAsync<T>(
        ChannelReader<T> reader,
        Action<T> handler,
        ILogger? logger,
        CancellationToken token = default)
    {
        while (await reader.WaitToReadAsync(token))
        {
            while (reader.TryRead(out var item))
            {
                token.ThrowIfCancellationRequested();
                ThreadBoundary.SafeRun(
                    () => handler(item),
                    logger,
                    "Notification handler failed; continuing with the next item."
                );
            }
        }
    }
}
