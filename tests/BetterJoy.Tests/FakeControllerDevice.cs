using BetterJoy.Controller;
using System;
using System.Collections.Generic;

namespace BetterJoy.Tests;

/// <summary>
/// Scripted <see cref="IControllerDevice"/> test double (ADR-005, slice 3): feeds
/// a canned read sequence and records writes, so the transport protocol can be
/// exercised without hidapi or hardware.
/// </summary>
public sealed class FakeControllerDevice : IControllerDevice
{
    public bool IsValid { get; set; } = true;
    public string ErrorText { get; set; } = "";
    public int ErrorCode { get; set; }

    private readonly Queue<(int Result, byte[]? Data)> _reads = new();
    private readonly List<(byte[] Data, int Length)> _writes = [];
    private readonly object _writesLock = new();

    public IReadOnlyList<(byte[] Data, int Length)> Writes
    {
        get
        {
            // The send loop may be writing while a test inspects the list.
            lock (_writesLock)
            {
                return _writes.ToArray();
            }
        }
    }

    /// <summary>Queue a report to be returned by the next read.</summary>
    public void EnqueueRead(byte[] data) => _reads.Enqueue((data.Length, data));

    /// <summary>Queue a read timeout (0 bytes).</summary>
    public void EnqueueTimeout() => _reads.Enqueue((0, null));

    /// <summary>Queue a read error (-1).</summary>
    public void EnqueueError() => _reads.Enqueue((-1, null));

    public int ReadTimeout(Span<byte> buffer, int length, int milliseconds)
    {
        if (_reads.Count == 0)
        {
            return 0; // default: timeout
        }

        var (result, data) = _reads.Dequeue();
        if (result < 0)
        {
            return result;
        }

        if (result == 0 || data == null)
        {
            return 0;
        }

        int n = Math.Min(result, length);
        data.AsSpan(0, n).CopyTo(buffer);
        buffer[n..length].Clear();
        return n;
    }

    public int Write(ReadOnlySpan<byte> data, int length)
    {
        lock (_writesLock)
        {
            _writes.Add((data[..length].ToArray(), length));
        }

        return length;
    }

    public void InterruptRead(bool enable)
    {
    }

    public string GetError() => ErrorText;

    public int GetErrorCode() => ErrorCode;

    public void Dispose()
    {
    }
}
