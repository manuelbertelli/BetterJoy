using System;
using System.Threading;

namespace BetterJoy.Controller;

public sealed class RumbleSignal : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(0, 1);

    public void Release()
    {
        try
        {
            _semaphore.Release();
        }
        catch (SemaphoreFullException)
        {
            // Multiple threads may wake the pump at the same time: a wake-up
            // that is already pending is enough, so a full signal is benign.
        }
    }

    public bool Wait(int timeoutMilliseconds, CancellationToken token)
    {
        return _semaphore.Wait(timeoutMilliseconds, token);
    }

    public void Dispose()
    {
        _semaphore.Dispose();
    }
}
