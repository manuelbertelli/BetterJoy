using System;

namespace BetterJoy.Controller;

/// <summary>
/// Port for the physical controller transport (ADR-005). The domain depends on
/// this contract, not on hidapi: the HID read path is the only thing
/// <see cref="Joycon"/> needs from a transport, so it can be swapped or faked
/// for tests without touching the input pipeline.
/// </summary>
public interface IControllerDevice : IDisposable
{
    /// <summary>
    /// Win32 ERROR_DEVICE_NOT_CONNECTED (0x48F): what hidapi reports through
    /// <see cref="GetErrorCode"/> when a read/write targets a controller that
    /// has since gone away. Kept here so the domain does not reference HIDApi.
    /// </summary>
    const int DeviceNotConnectedErrorCode = 0x0000048F;

    /// <summary>Whether the underlying handle is open/valid.</summary>
    bool IsValid { get; }

    /// <summary>Read up to <paramref name="length"/> bytes with a timeout; 0 on timeout, &lt; 0 on error.</summary>
    int ReadTimeout(Span<byte> buffer, int length, int milliseconds);

    /// <summary>Write up to <paramref name="length"/> bytes; the number written, or &lt;= 0 on error.</summary>
    int Write(ReadOnlySpan<byte> data, int length);

    /// <summary>Interrupt (or clear the interrupt of) an in-flight blocking read.</summary>
    void InterruptRead(bool enable);

    /// <summary>Human-readable last-error message for the device.</summary>
    string GetError();

    /// <summary>Native error code for the device.</summary>
    int GetErrorCode();
}
