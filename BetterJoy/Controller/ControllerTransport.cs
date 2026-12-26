using BetterJoy.Hardware.SubCommand;
using System;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace BetterJoy.Controller;

/// <summary>
/// Joy-Con HID protocol adapter (ADR-005, slice 3): speaks subcommands, USB
/// commands, SPI reads, rumble-only reports and raw read/write over an
/// <see cref="IControllerDevice"/>. Owns the byte-level protocol state (global
/// counter, rumble buffer and its dedupe, device lock) so <see cref="Joycon"/>
/// stops depending on the wire format. Testable against a scripted fake device.
/// </summary>
public sealed class ControllerTransport
{
    private const int ReportLength = 49;
    private const int ResponseTimeoutMs = 1000;
    private const int DeviceErroredCode = -100; // custom error

    private static readonly byte[] _stopRumbleBuf = [0x0, 0x1, 0x40, 0x40, 0x0, 0x1, 0x40, 0x40]; // Stop rumble

    private readonly IControllerDevice _device;
    private readonly bool _isUsb;
    private readonly int _commandLength;
    private readonly Func<bool> _isDeviceError;
    private readonly Func<string> _deviceUnavailableText;
    private readonly Action<string> _logComms;
    private readonly Action<string> _logError;

    private byte _globalCount;
    private readonly byte[] _rumbleBuf;
    private readonly byte[] _lastRumbleSent = new byte[8]; // dedupe: last rumble value applied
    private bool _hasRumbleSent;

    /// <summary>Shared with the send/receive threads: serializes device writes and their ACK reads.</summary>
    public Lock Lock { get; } = new();

    public bool IsValid => _device.IsValid;

    public byte[] RumbleBuffer => _rumbleBuf;

    public ControllerTransport(
        IControllerDevice device,
        bool isUsb,
        int commandLength,
        Func<bool> isDeviceError,
        Func<string> deviceUnavailableText,
        Action<string> logComms,
        Action<string> logError)
    {
        _device = device;
        _isUsb = isUsb;
        _commandLength = commandLength;
        _isDeviceError = isDeviceError;
        _deviceUnavailableText = deviceUnavailableText;
        _logComms = logComms;
        _logError = logError;

        _rumbleBuf = new byte[_stopRumbleBuf.Length];
        StopRumbleInSubcommands();
    }

    public int Read(Span<byte> response, int timeoutMilliseconds = 100)
    {
        if (response.Length < ReportLength)
        {
            throw new IndexOutOfRangeException();
        }

        if (_isDeviceError())
        {
            return DeviceErroredCode;
        }

        if (timeoutMilliseconds < 0)
        {
            timeoutMilliseconds = -1; // blocking read
        }

        return _device.ReadTimeout(response, ReportLength, timeoutMilliseconds);
    }

    public int BlockingRead(Span<byte> response) => Read(response, -1);

    public int Write(ReadOnlySpan<byte> command)
    {
        if (command.Length < _commandLength)
        {
            throw new IndexOutOfRangeException();
        }

        if (_isDeviceError())
        {
            return DeviceErroredCode;
        }

        lock (Lock)
        {
            return _device.Write(command, _commandLength);
        }
    }

    public string ErrorMessage()
    {
        if (_isDeviceError())
        {
            return _deviceUnavailableText();
        }

        if (!_device.IsValid)
        {
            return "Null handle";
        }

        return _device.GetError();
    }

    public int GetErrorCode() => _device.GetErrorCode();

    public void InterruptRead(bool enable) => _device.InterruptRead(enable);

    public void Dispose() => _device.Dispose();

    public int Subcommand(SubCommandOperation sc, ReadOnlySpan<byte> bufParameters, bool print = true)
    {
        if (!_device.IsValid)
        {
            return DeviceErroredCode;
        }

        var subCommandPacket = new SubCommandPacket(sc, _globalCount, bufParameters, _rumbleBuf, _isUsb);
        ++_globalCount;

        if (print)
        {
            _logComms(subCommandPacket.ToString());
        }

        return Write(subCommandPacket);
    }

    public SubCommandReturnPacket? SubcommandWithResponse(
        SubCommandOperation operation,
        ReadOnlySpan<byte> bufParameters,
        bool print = true)
    {
        lock (Lock)
        {
            Span<byte> responseBuf = stackalloc byte[ReportLength];
            SubCommandReturnPacket? response = null;
            int length = Subcommand(operation, bufParameters, print);

            if (length <= 0)
            {
                _logComms($"Subcommand write error: {(length == 0 ? "No data written." : ErrorMessage())}");

                return null;
            }

            long writeTs = Stopwatch.GetTimestamp();
            do
            {
                length = Read(responseBuf); //Returns < 1 on error, 0 on timeout

                if (length < 0)
                {
                    _logComms($"Subcommand read error: {ErrorMessage()}");

                    return null;
                }

                if (SubCommandReturnPacket.TryConstruct(operation, responseBuf[..length], out response))
                {
                    if (print)
                    {
                        _logComms(response.ToString());
                    }

                    return response;
                }
            } while (Stopwatch.GetElapsedTime(writeTs).TotalMilliseconds < ResponseTimeoutMs);

            _logComms("No response.");

            return response;
        }
    }

    public bool USBCommand(byte command, bool print = true)
    {
        if (!_device.IsValid)
        {
            return false;
        }

        Span<byte> buf = stackalloc byte[_commandLength];
        buf.Clear();

        buf[0] = 0x80;
        buf[1] = command;

        if (print)
        {
            _logComms($"USB command {command:X2} sent.");
        }

        int length = Write(buf);

        return length > 0;
    }

    public int USBCommandCheck(byte command, bool print = true)
    {
        Span<byte> response = stackalloc byte[ReportLength];

        return USBCommandCheck(command, response, print);
    }

    public int USBCommandCheck(byte command, Span<byte> response, bool print = true)
    {
        lock (Lock)
        {
            if (!USBCommand(command, print))
            {
                _logComms($"USB command write error: {ErrorMessage()}");
                return 0;
            }

            int length;
            bool responseFound;
            long writeTs = Stopwatch.GetTimestamp();

            do
            {
                length = Read(response);
                responseFound = length > 1 && response[0] == 0x81 && response[1] == command;

                if (length < 0)
                {
                    _logComms($"USB command read error: {ErrorMessage()}");
                }

            } while (Stopwatch.GetElapsedTime(writeTs).TotalMilliseconds < ResponseTimeoutMs && !responseFound && length >= 0);

            if (!responseFound)
            {
                _logComms("No USB response.");
                return 0;
            }

            if (print)
            {
                _logComms($"USB response ID {response[0]:X2}. Data: {FormatBytes(response[1..length])}");
            }

            return length;
        }
    }

    public byte[] ReadSPICheck(SPIPage page, ref bool ok, bool print = false)
    {
        var readBuf = new byte[page.PageSize];
        if (!ok)
        {
            return readBuf;
        }

        SubCommandReturnPacket? response;

        ok = false;
        for (var i = 0; i < 5; ++i)
        {
            response = SubcommandWithResponse(SubCommandOperation.SPIFlashRead, page, false); //Uses response
            if (response != null &&
                response.Length >= SubCommandReturnPacket.MinimumSubcommandReplySize + page.PageSize &&
                response.Payload[0] == page.LowAddress &&
                response.Payload[1] == page.HighAddress)
            {
                ok = true;

                if (print)
                {
                    _logComms(FormatBytes(readBuf.AsSpan(0, page.PageSize)));
                }

                response.Payload.Slice(5, page.PageSize).CopyTo(readBuf);

                return readBuf;
            }
        }

        _logError("ReadSPI error.");

        return readBuf;
    }

    public int SendRumbleOnly()
    {
        Span<byte> buf = stackalloc byte[_commandLength];
        buf.Clear();

        buf[0] = 0x10; // JC_OUTPUT_RUMBLE_ONLY
        buf[1] = (byte)(_globalCount & 0x0F);
        ++_globalCount;
        _rumbleBuf.CopyTo(buf[2..]);

        return Write(buf);
    }

    public void IgnoreRumbleInSubcommands()
    {
        Array.Clear(_rumbleBuf);
    }

    public void StopRumbleInSubcommands()
    {
        Array.Copy(_stopRumbleBuf, _rumbleBuf, _rumbleBuf.Length);
        // The next subcommand carries this stop sequence, so the controller's
        // rumble is about to be cleared: make the send thread re-apply the
        // game's value afterwards instead of swallowing it as a duplicate.
        _hasRumbleSent = false;
    }

    /// <summary>Whether the freshly-dequeued rumble differs from what is already applied.</summary>
    public bool IsRumbleChanged() => !_hasRumbleSent || !_rumbleBuf.AsSpan().SequenceEqual(_lastRumbleSent);

    /// <summary>Commit the current rumble buffer as the last-applied value.</summary>
    public void CommitRumble()
    {
        _rumbleBuf.CopyTo(_lastRumbleSent, 0);
        _hasRumbleSent = true;
    }

    private static string FormatBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        var output = new StringBuilder(bytes.Length * 3);
        foreach (var element in bytes)
        {
            output.Append($"{element:X2} ");
        }

        return output.ToString(0, output.Length - 1); // Remove trailing space
    }
}
