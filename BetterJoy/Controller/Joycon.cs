using BetterJoy.Collections;
using BetterJoy.Config;
using BetterJoy.Controller.Mapping;
using BetterJoy.Exceptions;
using BetterJoy.Hardware;
using BetterJoy.Hardware.Calibration;
using BetterJoy.Hardware.Data;
using BetterJoy.Hardware.SubCommand;
using BetterJoy.Logging;
using BetterJoy.Network;
using BetterJoy.Network.Server;
using BetterJoy.Threading;
using Nefarius.ViGEm.Client.Targets.DualShock4;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using WindowsInput.Events;

namespace BetterJoy.Controller;

public class Joycon
{
    public enum DebugType
    {
        None,
        All,
        Comms,
        Threading,
        Motion,
        Rumble,
        Shake,
        Dev
    }

    public enum Orientation
    {
        None,
        Horizontal,
        Vertical
    }

    public enum StickShape
    {
        Circle,
        Square,
        N64
    }

    private enum ReceiveError
    {
        None,
        InvalidHandle,
        ReadError,
        InvalidPacket,
        NoData,
        Disconnected
    }

    private const int ReportLength = 49;
    private const int FirstReportTimeoutMs = 8000;

    private readonly int _CommandLength;
    private readonly int _MixedComsLength; // when the buffer is used for both read and write to hid

    public readonly ControllerConfig Config;

    private static readonly byte[] _ledById = [0b0001, 0b0011, 0b0111, 0b1111, 0b1001, 0b0101, 0b1101, 0b0110];

    private MotionCalibration _motionCalibration = new();

    private readonly MadgwickAHRS _AHRS; // for getting filtered Euler angles of rotation; 5ms sampling rate

    private readonly bool[] _buttons = new bool[20];
    private readonly bool[] _buttonsDown = new bool[20];
    private readonly long[] _buttonsDownTimestamp = new long[20];
    private readonly bool[] _buttonsUp = new bool[20];
    private readonly bool[] _buttonsPrev = new bool[20];
    private readonly bool[] _buttonsRemapped = new bool[20];

    private readonly float[] _curRotation = [0, 0, 0, 0, 0, 0]; // Filtered motion data

    private readonly Dictionary<int, bool> _mouseToggleBtn = [];

    // Values from https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/blob/master/spi_flash_notes.md#6-axis-horizontal-offsets
    private readonly ThreeAxisShort _accProHorOffset = new(-688, 0, 4038);
    private readonly ThreeAxisShort _accLeftHorOffset = new(350, 0, 4081);
    private readonly ThreeAxisShort _accRightHorOffset = new(350, 0, -4081);

    private readonly Stopwatch _shakeTimer = Stopwatch.StartNew(); //Setup a timer for measuring shake in milliseconds

    private readonly byte[] _sliderVal = [0, 0];

    private StickLimitsCalibration _stickCal = new();
    private TwoAxisUShort _stickPrecal;

    private StickLimitsCalibration _stick2Cal = new();
    private TwoAxisUShort _stick2Precal;

    private Motion _motion;
    public bool ActiveGyro;

    private bool _DumpedCalibration = false;
    private bool _motionCalibrated = false;
    private bool _SticksCalibrated = false;
    private readonly short[] _activeMotionData = new short[6];
    private StickLimitsCalibration _activeStick1 = new();
    private StickLimitsCalibration _activeStick2 = new();

    public BatteryLevel Battery = BatteryLevel.Unknown;
    public bool Charging = false;

    private StickDeadZoneCalibration _deadZone;
    private StickDeadZoneCalibration _deadZone2;
    private StickRangeCalibration _range;
    private StickRangeCalibration _range2;

    private readonly IControllerView _view;
    private readonly ILogger? _logger;

    private readonly ControllerTransport _transport;
    private bool _hasShaked;

    public readonly bool IsThirdParty;
    public readonly bool IsUSB;
    private long _lastStickDoubleClick = -1;

    public ControllerSession Controller;
    public OutputControllerDualShock4 OutDs4 => Controller.OutDs4;
    public OutputControllerXbox360 OutXbox => Controller.OutXbox;
    private readonly Lock _updateInputLock = new();
    private readonly Lock _ctsCommunicationsLock = new();

    public int PacketCounter;

    // For UdpServer
    public int PadId
    {
        get => Controller.PadId;
        set => Controller.PadId = value;
    }

    public MacAddress MacAddress
    {
        get => Controller.MacAddress;
        set => Controller.MacAddress = value;
    }
    public readonly string Path;

    private Thread? _receiveReportsThread;
    private Thread? _sendCommandsThread;

    private readonly RumbleQueue _rumbles;
    private readonly RumbleSignal _rumbleSignal = new(); // event-driven rumble pump

    // Set by the receive thread once a StandardFull battery report has been
    // parsed. SendCommands waits on it so the first Home LED write carries the
    // real battery state instead of a steady default.
    private readonly ManualResetEventSlim _batteryReported = new(false);

    // Last Home LED state applied to the device: the controller loops the
    // pattern by itself, so the send thread writes 0x38 only when this changes.
    private HomeLightState? _lastHomeLightState;

    public readonly string SerialNumber;

    public string SerialOrMac;

    private long _shakedTime;

    private int _dropAfterMs;

    private readonly ControllerStateMachine _state = new();

    public ControllerStatus State
    {
        get => _state.Current;
        private set
        {
            if (_state.TryTransition(value))
            {
                OnStateChange(new StateChangedEventArgs(value));
            }
        }
    }

    private Stick _stick;
    private Stick _stick2;
    private long _rawStickLogUntil; // temporary diagnostic: raw-stick logging window (20s)
    private readonly List<double> _pipelineLatencyMs = [];
    private long _lastLatencyLogTs;

    private CancellationTokenSource? _ctsCommunications;
    public ulong Timestamp { get; private set; }
    public readonly long TimestampCreation;

    private long _timestampActivity = Stopwatch.GetTimestamp();

    public ControllerType Type { get; private set; }

    public EventHandler<StateChangedEventArgs>? StateChanged;

    public readonly ConcurrentList<MotionShort> CalibrationMotionDatas = [];
    public readonly ConcurrentList<SticksData> CalibrationStickDatas = [];
    private bool _calibrateSticks = false;
    private bool _calibrateMotion = false;

    private readonly Stopwatch _timeSinceReceive = new();
    private readonly RollingAverage _avgReceiveDeltaMs = new(100); // delta is around 10-16ms, so rolling average over 1000-1600ms

    private long _rumbleSuppressUntil;

    // Requests to perform while reading the device: the receive thread is the
    // single reader, so it also writes these commands and reads their ACKs.
    // The queue replaces the old volatile flags + pause handshake.
    private readonly ConcurrentQueue<SendRequest> _requests = new();

    private enum SendRequestKind
    {
        SetPlayerLED,
        Shutdown,
    }

    private readonly record struct SendRequest(SendRequestKind Kind, string? Reason = null);

    public Joycon(
        ILogger? logger,
        IControllerView view,
        IControllerDevice device,
        string path,
        string serialNum,
        bool isUSB,
        int id,
        ControllerType type,
        bool isThirdParty = false
    )
    {
        _logger = logger;
        _view = view;

        Config = new(_logger);
        Config.Update();

        SerialNumber = serialNum;
        SerialOrMac = serialNum;
        _rumbles = new RumbleQueue();

        for (var i = 0; i < _buttonsDownTimestamp.Length; i++)
        {
            _buttonsDownTimestamp[i] = -1;
        }

        _AHRS = new MadgwickAHRS(0.005f, Config.AHRSBeta);

        Controller = new ControllerSession();
        Controller.OutXbox.FeedbackReceived += ReceiveRumble;
        Controller.OutDs4.FeedbackReceived += Ds4_FeedbackReceived;

        PadId = id;
        IsUSB = isUSB;
        Type = type;
        IsThirdParty = isThirdParty;
        Path = path;
        _CommandLength = isUSB ? 64 : 49;
        _dropAfterMs = IsUSB ? 1500 : 3000;
        _MixedComsLength = Math.Max(ReportLength, _CommandLength);

        _transport = new ControllerTransport(
            device,
            isUSB,
            _CommandLength,
            () => IsDeviceError,
            () => $"Device unavailable: {State}",
            msg => DebugPrint(msg, DebugType.Comms),
            msg => Log(msg, LogLevel.Error));

        TimestampCreation = new DateTimeOffset(DateTime.UtcNow).ToUnixTimeMilliseconds();
    }

    public bool IsPro => Type is ControllerType.Pro;
    public bool IsSNES => Type == ControllerType.SNES;
    public bool IsNES => Type == ControllerType.NES;
    public bool IsFamicomI => Type == ControllerType.FamicomI;
    public bool IsFamicomII => Type == ControllerType.FamicomII;
    public bool IsN64 => Type == ControllerType.N64;
    public bool IsJoycon => Type is ControllerType.JoyconRight or ControllerType.JoyconLeft;
    public bool IsLeft => Type != ControllerType.JoyconRight;

    [MemberNotNullWhen(true, nameof(Other))]
    public bool IsJoined => Other is not null && !ReferenceEquals(Other, this);

    public static bool CanEnableOutput(bool isJoined, bool isLeft) => ControllerPairing.CanEnableOutput(isJoined, isLeft);

    public static bool CanEnableOutput(Joycon controller) => CanEnableOutput(controller.IsJoined, controller.IsLeft);

    [MemberNotNullWhen(false, nameof(Other))]
    public bool IsPrimaryGyro => !IsJoined || Config.GyroLeftHanded == IsLeft;


    public bool IsDeviceReady => _state.IsDeviceReady;
    public bool IsDeviceError => _state.IsDeviceError;


    public Joycon? Other;

    public bool SetLEDByPlayerNum(int id)
    {
        if (id >= _ledById.Length)
        {
            // No support for any higher than 8 controllers
            id = _ledById.Length - 1;
        }

        byte led = _ledById[id];

        return SetPlayerLED(led);
    }

    public bool SetLEDByPadID()
    {
        int id;
        if (!IsJoined)
        {
            // Set LED to current Pad ID
            id = PadId;
        }
        else
        {
            // Set LED to current Joycon Pair
            id = Math.Min(Other.PadId, PadId);
        }

        return SetLEDByPlayerNum(id);
    }

    public void RequestSetLEDByPadID()
    {
        _requests.Enqueue(new SendRequest(SendRequestKind.SetPlayerLED));
    }

    public void GetActiveMotionData()
    {
        var activeMotionData = _view.ActiveCalibrationMotionData(SerialOrMac);

        if (activeMotionData != null)
        {
            Array.Copy(activeMotionData, _activeMotionData, 6);
            _motionCalibrated = true;
        }
        else
        {
            _motionCalibrated = false;
        }
    }

    public void GetActiveSticksData()
    {
        var activeSticksData = _view.ActiveCaliSticksData(SerialOrMac);
        if (activeSticksData != null)
        {
            _activeStick1 = new StickLimitsCalibration(activeSticksData.AsSpan(0, 6));
            _activeStick2 = new StickLimitsCalibration(activeSticksData.AsSpan(6, 6));
            _SticksCalibrated = true;
        }
        else
        {
            _SticksCalibrated = false;
        }
    }

    public void ReceiveRumble(Xbox360FeedbackReceivedEventArgs e)
    {
        if (!Config.EnableRumble)
        {
            return;
        }

        // Windows/ViGEm probes the motors right after the virtual device is
        // created ("connect burst"); suppress it so connecting stays silent
        // like on Steam. Real game rumble is unaffected after the first 2s.
        if (Stopwatch.GetTimestamp() < _rumbleSuppressUntil)
        {
            return;
        }

        DebugPrint("Rumble data Received: XInput", DebugType.Rumble);
        SetRumble(Config.LowFreq, Config.HighFreq, e.SmallMotor / 255f, e.LargeMotor / 255f);

        if (IsJoined)
        {
            Other.SetRumble(Config.LowFreq, Config.HighFreq, e.SmallMotor / 255f, e.LargeMotor / 255f);
        }
    }

    public void Ds4_FeedbackReceived(DualShock4FeedbackReceivedEventArgs e)
    {
        if (!Config.EnableRumble)
        {
            return;
        }

        if (Stopwatch.GetTimestamp() < _rumbleSuppressUntil)
        {
            return;
        }

        DebugPrint("Rumble data Received: DS4", DebugType.Rumble);
        SetRumble(Config.LowFreq, Config.HighFreq, e.SmallMotor / 255f, e.LargeMotor / 255f);

        if (IsJoined)
        {
            Other.SetRumble(Config.LowFreq, Config.HighFreq, e.SmallMotor / 255f, e.LargeMotor / 255f);
        }
    }

    private void OnStateChange(StateChangedEventArgs e)
    {
        StateChanged?.Invoke(this, e);
    }

    private bool ShouldLog(DebugType type)
    {
        if (type == DebugType.None)
        {
            return true;
        }

        if (Config.DebugType == DebugType.None)
        {
            return false;
        }

        return type == DebugType.All ||
               type == Config.DebugType ||
               Config.DebugType == DebugType.All;
    }
    private void DebugPrint<T>(T stringifyable, DebugType type)
    {
        if (!ShouldLog(type))
        {
            return;
        }

        Log(stringifyable?.ToString() ?? $"Attempted to log type ({typeof(T)}) but was null.", LogLevel.Debug, type);
    }

    public Motion GetMotion()
    {
        return _motion;
    }

    public bool Reset()
    {
        Log("Resetting connection.");
        return SetHCIState(0x01);
    }

    public void Attach()
    {
        Identify();
        FinishAttach();
    }

    // Identity-first half of the attach: transport handshake and MAC only.
    // The manager resolves the logical session/PadId between this and
    // FinishAttach so LED/logs already use the session slot.
    public void Identify()
    {
        if (IsDeviceReady)
        {
            return;
        }

        try
        {
            if (!_transport.IsValid)
            {
                throw new DeviceNullHandleException("reset hidapi");
            }

            // Connect
            if (IsUSB)
            {
                Log("Using USB.");

                // Handshake first: the controller ignores other USB commands on a
                // fresh session until the handshake (0x80 0x02) is done.
                // Reference: dekuNukem USB-HID notes ("can only be called once per session").
                USBPairing();
                GetMAC();
                //BTManualPairing();
            }
            else
            {
                Log("Using Bluetooth.");
                GetMAC();
            }
        }
        catch (DeviceComFailedException)
        {
            HandleAttachFailure();
            throw;
        }
        catch
        {
            State = ControllerStatus.AttachError;
            throw;
        }
    }

    // Second half of the attach: report mode ACK, calibration, LED,
    // features and the Attached state.
    public void FinishAttach()
    {
        if (IsDeviceReady)
        {
            return;
        }

        try
        {
            bool reportModeApplied = SetReportMode(InputReportMode.StandardFull, true);
            DebugPrint($"SetReportMode(StandardFull) ACK applied: {reportModeApplied}", DebugType.Comms);
            if (!reportModeApplied)
            {
                // USB->BT switch: the just-opened transport handle is stale until
                // the controller re-enumerates. Fail fast so the manager re-opens
                // the device with a fresh handle on its reconnect retry.
                throw new DeviceComFailedException("set report mode");
            }
            SetLowPowerState(false);

            //Make sure we're not actually a retro controller
            if (Type == ControllerType.JoyconRight)
            {
                CheckIfRightIsRetro();
            }

            WaitForFirstStandardFullReport();

            var ok = DumpCalibrationData();
            if (!ok)
            {
                throw new DeviceComFailedException("reset calibration");
            }

            SetLEDByPlayerNum(PadId);
            SetFeatures();

            State = ControllerStatus.Attached;

            DebugPrint("Done with init.", DebugType.Comms);
        }
        catch (DeviceComFailedException)
        {
            HandleAttachFailure();
            throw;
        }
        catch
        {
            State = ControllerStatus.AttachError;
            throw;
        }
    }

    private void HandleAttachFailure()
    {
        // USB: the HCI reset re-enumerates the device and the next session
        // answers. BT: never reset here — it powers the controller off and
        // Windows may not re-announce it (upstream issue #18); the manager
        // retries the attach instead.
        if (IsUSB)
        {
            bool resetSuccess = Reset();
            if (!resetSuccess)
            {
                State = ControllerStatus.AttachError;
            }
        }
        else
        {
            State = ControllerStatus.AttachError;
        }
    }

    private void SetFeatures()
    {        SetMotion(true);
        SetMotionSensitivity();

        SetRumble(true);
        SetNFCIR(false);
    }

    private void GetMAC()
    {
        MacAddress mac = default;
        Span<byte> macBytes = mac;

        if (IsUSB)
        {
            // Get MAC via the device-info subcommand (0x02), the same way the
            // hid-nintendo kernel driver does. The USB command 0x01 (connection
            // status) answers inconsistently across sessions, which used to
            // force a heavy HCI reset and device re-enumeration on first attach.
            Span<byte> macBuf = macBytes;

            for (int tries = 0; ; ++tries)
            {
                var response = _transport.SubcommandWithResponse(SubCommandOperation.RequestDeviceInfo, [], false);

                if (response != null && response.Payload.Length >= 10)
                {
                    response.Payload.Slice(4, macBuf.Length).CopyTo(macBuf);
                    macBuf.Reverse();
                    Controller.MacAddress = mac;
                    SerialOrMac = MacAddress.ToString();
                    DebugPrint($"MAC: {MacAddress}", DebugType.Comms);
                    return;
                }

                if (tries >= 3)
                {
                    // can occur when USB connection isn't closed properly
                    throw new DeviceComFailedException("reset mac");
                }

                Thread.Sleep(250);
            }
        }

        // Serial = MAC address of the controller in bluetooth
        try
        {
            for (var n = 0; n < macBytes.Length && n < SerialNumber.Length; n++)
            {
                macBytes[n] = byte.Parse(SerialNumber.AsSpan(n * 2, 2), NumberStyles.HexNumber);
            }

            // The HID serial lists the MAC bytes in the opposite order from
            // the device-info answer used on USB (0x02): reverse so both
            // transports expose the same canonical MAC (and identity).
            macBytes.Reverse();
            Controller.MacAddress = mac;
            SerialOrMac = MacAddress.ToString();
            DebugPrint($"MAC: {MacAddress}", DebugType.Comms);
        }
        // could not parse mac address, ignore
        catch (Exception e)
        {
            Log("Cannot parse MAC address.", e, LogLevel.Debug);
        }
    }

    private void USBPairing()
    {
        // Handshake: the controller ignores other USB commands on a fresh
        // session until this succeeds (dekuNukem USB-HID notes).
        if (_transport.USBCommandCheck(0x02) == 0)
        {
            throw new DeviceComFailedException("reset handshake");
        }

        // 3Mbit baud rate. Required: without the baud switch the controller
        // stops answering subcommands (SPI reads, report mode, LEDs...).
        if (_transport.USBCommandCheck(0x03) == 0)
        {
            throw new DeviceComFailedException("reset baud rate");
        }

        // Handshake at the new baud rate. On a first Windows session the
        // controller sometimes needs a moment to settle after the switch, so
        // retry with a short delay before giving up (the HCI reset then
        // re-enumerates the device and the next session answers).
        for (int tries = 0; _transport.USBCommandCheck(0x02) == 0; ++tries)
        {
            if (tries >= 3)
            {
                throw new DeviceComFailedException("reset new handshake");
            }

            Thread.Sleep(250);
        }

        // Prevent HID timeout: keep the Pro Controller on USB.
        if (!_transport.USBCommand(0x04)) // does not send a response
        {
            throw new DeviceComFailedException("reset usb only");
        }
    }

    private void BTManualPairing()
    {
        // Bluetooth manual pairing
        byte[] btmac_host = Program.BtMac.GetAddressBytes();

        // send host MAC and acquire Joycon MAC
        _transport.SubcommandWithResponse(SubCommandOperation.ManualBluetoothPairing, [0x01, btmac_host[5], btmac_host[4], btmac_host[3], btmac_host[2], btmac_host[1], btmac_host[0]]);
        _transport.SubcommandWithResponse(SubCommandOperation.ManualBluetoothPairing, [0x02]); // LTKhash
        _transport.SubcommandWithResponse(SubCommandOperation.ManualBluetoothPairing, [0x03]); // save pairing info
    }

    public bool SetPlayerLED(byte leds = 0x00)
    {
        return _transport.SubcommandWithResponse(SubCommandOperation.SetPlayerLights, [leds]) != null;
    }

    public bool SetHomeLight(HomeLightState state, bool checkResponse = false)
    {
        if (!HomeLightSupported())
        {
            return false;
        }

        // Reference: dekuNukem subcommand 0x38 notes; the byte layout per
        // pattern (steady/off/blink/breathe) lives in HomeLightPayload.
        Span<byte> buf = stackalloc byte[HomeLightPayload.MaxLength];
        int length = HomeLightPayload.Write(state, buf);
        buf = buf[..length];

        // When sequencing matters (shutdown: LED off -> player LEDs off ->
        // report mode), wait for the controller's ACK so the next command is
        // not swallowed by a fast burst (observed on close).
        if (checkResponse)
        {
            return _transport.SubcommandWithResponse(SubCommandOperation.SetHomeLight, buf) != null;
        }

        int written = _transport.Subcommand(SubCommandOperation.SetHomeLight, buf); // don't wait for response

        if (written <= 0)
        {
            Log($"SetHomeLight write error: {_transport.ErrorMessage()}", LogLevel.Debug, DebugType.Comms);
        }

        return true;
    }

    private bool SetHCIState(byte state)
    {
        _transport.StopRumbleInSubcommands();
        return _transport.SubcommandWithResponse(SubCommandOperation.SetHCIState, [state]) != null;
    }

    private void SetMotion(bool enable)
    {
        if (!MotionSupported())
        {
            return;
        }

        _transport.SubcommandWithResponse(SubCommandOperation.EnableIMU, [enable ? (byte)0x01 : (byte)0x00]);
    }

    private void SetMotionSensitivity()
    {
        if (!MotionSupported())
        {
            return;
        }

        Span<byte> buf =
        [
            0x03, // gyroscope sensitivity : 0x00 = 250dps, 0x01 = 500dps, 0x02 = 1000dps, 0x03 = 2000dps (default)
            0x00, // accelerometer sensitivity : 0x00 = 8G (default), 0x01 = 4G, 0x02 = 2G, 0x03 = 16G
            0x01, // gyroscope performance rate : 0x00 = 833hz, 0x01 = 208hz (default)
            0x01  // accelerometer anti-aliasing filter bandwidth : 0x00 = 200hz, 0x01 = 100hz (default)
        ];
        _transport.SubcommandWithResponse(SubCommandOperation.SetIMUSensitivity, buf);
    }

    private void SetRumble(bool enable, bool checkResponse = true)
    {
        if (checkResponse)
        {
            _transport.SubcommandWithResponse(SubCommandOperation.EnableVibration, [enable ? (byte)0x01 : (byte)0x00]);
            return;
        }

        _transport.Subcommand(SubCommandOperation.EnableVibration, [enable ? (byte)0x01 : (byte)0x00]);
    }

    private void SetNFCIR(bool enable)
    {
        if (Type != ControllerType.JoyconRight)
        {
            return;
        }

        _transport.SubcommandWithResponse(SubCommandOperation.SetMCUState, [enable ? (byte)0x01 : (byte)0x00]);
    }

    private bool SetReportMode(InputReportMode reportMode, bool checkResponse = true)
    {
        if (checkResponse)
        {
            return _transport.SubcommandWithResponse(SubCommandOperation.SetReportMode, [(byte)reportMode]) != null;
        }

        _transport.Subcommand(SubCommandOperation.SetReportMode, [(byte)reportMode]);
        return true;
    }

    private void CheckIfRightIsRetro()
    {
        SubCommandReturnPacket? response;

        for (var i = 0; i < 5; ++i)
        {
            response = _transport.SubcommandWithResponse(SubCommandOperation.RequestDeviceInfo, [], false); //Uses response

            if (response == null)
            {
                continue;
            }

            // The NES and Famicom controllers both share the hardware id of a normal right joycon.
            // To identify them, we need to query the hardware directly.
            // NES Left: 0x09
            // NES Right: 0x0A
            // Famicom I (Left): 0x07
            // Famicom II (Right): 0x08
            var deviceType = response.Payload[2];

            switch (deviceType)
            {
                case 0x02:
                    // Do nothing, it's the right joycon
                    break;
                case 0x09:
                case 0x0A:
                    Type = ControllerType.NES;
                    break;
                case 0x07:
                    Type = ControllerType.FamicomI;
                    break;
                case 0x08:
                    Type = ControllerType.FamicomII;
                    break;
                default:
                    Log($"Unknown device type: {deviceType:X2}", LogLevel.Warning);
                    break;
            }

            return;
        }

        throw new DeviceComFailedException("reset device info");
    }

    private void SetLowPowerState(bool enable)
    {
        _transport.SubcommandWithResponse(SubCommandOperation.EnableLowPowerMode, [enable ? (byte)0x01 : (byte)0x00]);
    }

    private void BTActivate()
    {
        if (!IsUSB)
        {
            return;
        }

        // Allow device to talk to BT again
        _transport.USBCommand(0x05);
        _transport.USBCommand(0x06);
    }

    public bool PowerOff()
    {
        if (!IsDeviceReady)
        {
            return false;
        }

        Log("Powering off.");

        if (!SetHCIState(0x00) && _transport.GetErrorCode() != IControllerDevice.DeviceNotConnectedErrorCode)
        {
            return false;
        }

        Drop(false, false);
        return true;
    }

    // The Shutdown event: something requested the controller to turn off.
    // Logs who asked, then sends the native power-off command (HCI 0x00).
    private bool Shutdown(string reason)
    {
        Log($"Shutting down: {reason}.");
        return PowerOff();
    }

    public void RequestShutdown(string reason)
    {
        _requests.Enqueue(new SendRequest(SendRequestKind.Shutdown, reason));
    }

    public void WaitShutdown(int timeoutMs)
    {
        _receiveReportsThread?.Join(timeoutMs);
    }

    private bool HasPendingShutdown()
    {
        foreach (var request in _requests)
        {
            if (request.Kind == SendRequestKind.Shutdown)
            {
                return true;
            }
        }

        return false;
    }

    // Low-battery notifications are one per episode: a Critical <-> Low flicker
    // used to re-notify on every level change (issue #761/#973 reports).
    private bool _lowBatteryNotified;

    private void BatteryChanged()
    {
        // battery changed level
        _view.SetBatteryColor(this, Battery);

        if (IsUSB || Charging || Battery > BatteryLevel.Low)
        {
            _lowBatteryNotified = false;
        }

        if (!IsUSB && !Charging && Battery <= BatteryLevel.Critical && !_lowBatteryNotified)
        {
            _lowBatteryNotified = true;
            var msg = $"Controller {PadId} ({GetControllerName()}) - low battery notification!";
            _view.Tooltip(msg);
        }

        // The send thread recomputes the Home LED pattern from the new level.
        _rumbleSignal.Release();
    }

    private void ChargingChanged()
    {
        _view.SetCharging(this, Charging);

        // Charging changes the Home LED pattern (breathe), so wake the send thread.
        _rumbleSignal.Release();
    }

    // A soft reconnect can drop the controller's Home LED pattern, but the
    // send loop only re-writes when the computed state changes. Force it to
    // re-apply the current state on the next wake.
    private void ResetHomeLight()
    {
        _lastHomeLightState = null;
        _rumbleSignal.Release();
    }

    public void Detach(bool close = true, bool keepVirtualPad = false, bool shutdown = true)
    {
        if (State == ControllerStatus.NotAttached)
        {
            return;
        }

        AbortCommunicationThreads();

        if (!keepVirtualPad)
        {
            DisconnectViGEm();
        }

        _transport.StopRumbleInSubcommands();
        _rumbles.Clear();

        if (_transport.IsValid)
        {
            if (shutdown && IsDeviceReady)
            {
                // Leave the controller in simple HID mode so it keeps
                // answering while the app is not running.
                SetReportMode(InputReportMode.SimpleHID);
            }

            if (close)
            {
                _transport.Dispose();
            }
        }

        State = ControllerStatus.NotAttached;
    }

    public void Drop(bool error = false, bool waitThreads = true)
    {
        // when waitThreads is false, doesn't dispose the cancellation token
        // so you have to call AbortCommunicationThreads again with waitThreads to true
        AbortCommunicationThreads(waitThreads);

        State = error ? ControllerStatus.Errored : ControllerStatus.Dropped;
    }

    private void AbortCommunicationThreads(bool waitThreads = true)
    {
        lock (_ctsCommunicationsLock)
        {
            if (_ctsCommunications != null && !_ctsCommunications.IsCancellationRequested)
            {
                _ctsCommunications.Cancel();
            }
        }

        // Read is blocking, interrupt it to close the ReceiveReports thread
        if (_transport.IsValid)
        {
            _transport.InterruptRead(true);
        }

        if (waitThreads)
        {
            _receiveReportsThread?.Join();
            _sendCommandsThread?.Join();
            _receiveReportsThread = null;
            _sendCommandsThread = null;

            // Allow reads on the device again
            if (_transport.IsValid)
            {
                _transport.InterruptRead(false);
            }

            lock (_ctsCommunicationsLock)
            {
                _ctsCommunications?.Dispose();
                _ctsCommunications = null;
            }
        }
    }

    public bool IsViGEmSetup()
    {
        return (!Config.ShowAsXInput || OutXbox.IsConnected()) && (!Config.ShowAsDs4 || OutDs4.IsConnected());
    }

    public void ConnectViGEm()
    {
        if (!CanEnableOutput(this))
        {
            return;
        }

        // Arm the rumble suppression before the pad is created: Windows/ViGEm
        // probes the motors right after the virtual device is plugged in.
        _rumbleSuppressUntil = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency;

        if (Config.ShowAsXInput && !OutXbox.IsConnected())
        {
            DebugPrint("Connect virtual xbox controller.", DebugType.Comms);
            OutXbox.Connect();
        }

        if (Config.ShowAsDs4 && !OutDs4.IsConnected())
        {
            DebugPrint("Connect virtual DS4 controller.", DebugType.Comms);
            OutDs4.Connect();
        }
    }

    public void DisconnectViGEm()
    {
        OutXbox.Disconnect();
        OutDs4.Disconnect();
    }

    // (Re)wire this transport as the feedback receiver of its session's pad.
    // Idempotent: removes any previous subscription first.
    public void SubscribeFeedback()
    {
        Controller.OutXbox.FeedbackReceived -= ReceiveRumble;
        Controller.OutDs4.FeedbackReceived -= Ds4_FeedbackReceived;
        Controller.OutXbox.FeedbackReceived += ReceiveRumble;
        Controller.OutDs4.FeedbackReceived += Ds4_FeedbackReceived;
    }

    public void UnsubscribeFeedback()
    {
        Controller.OutXbox.FeedbackReceived -= ReceiveRumble;
        Controller.OutDs4.FeedbackReceived -= Ds4_FeedbackReceived;
    }

    private void UpdateInput()
    {
        try
        {
            // Map only the outputs that actually exist (the connected virtual
            // device is the consumer): skip building/skipping the other map.
            if (OutDs4.IsConnected())
            {
                OutDs4.UpdateInput(MapToDualShock4Input());
            }

            if (OutXbox.IsConnected())
            {
                OutXbox.UpdateInput(MapToXbox360Input());
            }
        }
        // ignore
        catch (Exception e)
        {
            Log("Cannot update input.", e, LogLevel.Debug);
        }
    }

    // Run from poll thread
    private ReceiveError ReceiveRaw(Span<byte> buf)
    {
        if (!_transport.IsValid)
        {
            return ReceiveError.InvalidHandle;
        }

        // The controller should report back at 60hz or between 60-120hz for the Pro Controller in USB
        var length = _transport.Read(buf, _dropAfterMs);

        if (length < 0)
        {
            return ReceiveError.ReadError;
        }

        if (length == 0)
        {
            return ReceiveError.NoData;
        }

        //DebugPrint($"Received packet {buf[0]:X}", DebugType.Threading);

        byte packetType = buf[0];

        if (packetType == (byte)InputReportMode.USBHID &&
            length > 2 &&
            buf[1] == 0x01 && buf[2] == 0x03)
        {
            return ReceiveError.Disconnected;
        }

        if (packetType != (byte)InputReportMode.StandardFull/* && packetType != (byte)InputReportMode.SimpleHID*/)
        {
            return ReceiveError.InvalidPacket;
        }

        // Clear remaining of buffer just to be safe
        if (length < ReportLength)
        {
            buf[length..ReportLength].Clear();
        }

        //DebugPrint($"Bytes read: {length:D}. Elapsed: {deltaReceiveMs}ms AVG: {_avgReceiveDeltaMs.GetAverage()}ms", DebugType.Threading);

        return ReceiveError.None;
    }

    private void ProcessInputReport(ReadOnlySpan<byte> buf)
    {
        const int NbMotionPackets = 3;

        long processStartTs = Stopwatch.GetTimestamp(); // pipeline latency: after HID read, before submit

        ulong deltaPacketsMicroseconds = 0;
        byte packetType = buf[0];

        if (packetType == (byte)InputReportMode.StandardFull)
        {
            // Determine the motion timestamp with a rolling average instead of relying on the unreliable packet's timestamp
            // more detailed explanations on why : https://github.com/torvalds/linux/blob/52b1853b080a082ec3749c3a9577f6c71b1d4a90/drivers/hid/hid-nintendo.c#L1115
            if (_timeSinceReceive.IsRunning)
            {
                var deltaReceiveMs = _timeSinceReceive.ElapsedMilliseconds;
                _avgReceiveDeltaMs.AddValue((int)deltaReceiveMs);

                if (_avgReceiveDeltaMs.GetAverage() > 0 && deltaReceiveMs > 2.5 * _avgReceiveDeltaMs.GetAverage())
                {
                    DebugPrint($"Report gap: {deltaReceiveMs}ms (avg {_avgReceiveDeltaMs.GetAverage():F1}ms)", DebugType.Threading);
                }
            }
            _timeSinceReceive.Restart();

            var deltaPacketsMs = _avgReceiveDeltaMs.GetAverage() / NbMotionPackets;
            deltaPacketsMicroseconds = (ulong)(deltaPacketsMs * 1000);

            _AHRS.SamplePeriod = deltaPacketsMs / 1000;
        }

        GetMainAndOtherController(out Joycon mainController, out var _);

        try
        {
            // Only joycons support joining. Need to lock to synchronize inputs between two joycons
            if (IsJoycon)
            {
                mainController._updateInputLock.Enter();
            }

            GetBatteryInfos(buf);
            ProcessButtonsAndSticks(buf);
            CopyInputFromJoinedController();
            UpdateInputActivity();

            UdpControllerReport? controllerReport = Program.Server != null && Program.Server.HasClients
                    ? new UdpControllerReport(this, deltaPacketsMicroseconds)
                    : null;

            // Process packets as soon as they come
            for (var n = 0; n < NbMotionPackets; ++n)
            {
                if (!ExtractMotionValues(buf, n))
                {
                    Timestamp += deltaPacketsMicroseconds * NbMotionPackets;
                    PacketCounter++;

                    controllerReport?.ClearMotionAndDeltaPackets();
                    break;
                }

                Timestamp += deltaPacketsMicroseconds;
                PacketCounter++;

                controllerReport?.AddMotion(this, n);

                DoThingsWithMotion();
            }

            DoThingsWithButtons();

            mainController.UpdateInput();

            double delayMs = Stopwatch.GetElapsedTime(processStartTs).TotalMilliseconds;
            _pipelineLatencyMs.Add(delayMs);

            if (Stopwatch.GetElapsedTime(_lastLatencyLogTs).TotalSeconds >= 5)
            {
                _lastLatencyLogTs = Stopwatch.GetTimestamp();
                LogPipelineLatency();
            }

            if (controllerReport != null)
            {
                // We add the input at the end to take the controller remapping into account
                controllerReport.AddInput(this);

                Program.Server!.SendControllerReport(controllerReport);
            }
        }
        finally
        {
            if (mainController._updateInputLock.IsHeldByCurrentThread)
            {
                mainController._updateInputLock.Exit();
            }
        }
    }

    private void DetectShake()
    {
        if (!Config.ShakeInputEnabled || !IsPrimaryGyro)
        {
            _hasShaked = false;
            return;
        }

        var currentShakeTime = _shakeTimer.ElapsedMilliseconds;

        // If controller was shaked then release mapped key after a small delay to simulate a button press, then reset hasShaked
        if (_hasShaked && currentShakeTime >= _shakedTime + 10)
        {
            _hasShaked = false;

            // Mapped shake key up
            Simulate(Settings.Value("shake"), false, true);
            DebugPrint("Shake completed", DebugType.Shake);
        }

        if (!_hasShaked)
        {
            // Shake detection logic
            var isShaking = _motion.Accelerometer.LengthSquared() >= Config.ShakeSensitivity;
            if (isShaking && (currentShakeTime >= _shakedTime + Config.ShakeDelay || _shakedTime == 0))
            {
                _shakedTime = currentShakeTime;
                _hasShaked = true;

                // Mapped shake key down
                Simulate(Settings.Value("shake"), false);
                DebugPrint($"Shaked at time: {_shakedTime}", DebugType.Shake);
            }
        }
    }

    private void Simulate(string s, bool click = true, bool up = false)
    {
        if (s.StartsWith("key_"))
        {
            var key = (KeyCode)int.Parse(s.AsSpan(4));

            if (click)
            {
                WindowsInput.Simulate.Events().Click(key).Invoke();
            }
            else
            {
                if (up)
                {
                    WindowsInput.Simulate.Events().Release(key).Invoke();
                }
                else
                {
                    WindowsInput.Simulate.Events().Hold(key).Invoke();
                }
            }
        }
        else if (s.StartsWith("mse_"))
        {
            var button = (ButtonCode)int.Parse(s.AsSpan(4));

            if (click)
            {
                WindowsInput.Simulate.Events().Click(button).Invoke();
            }
            else
            {
                if (Config.DragToggle)
                {
                    if (!up)
                    {
                        _mouseToggleBtn.TryGetValue((int)button, out var release);

                        if (release)
                        {
                            WindowsInput.Simulate.Events().Release(button).Invoke();
                        }
                        else
                        {
                            WindowsInput.Simulate.Events().Hold(button).Invoke();
                        }

                        _mouseToggleBtn[(int)button] = !release;
                    }
                }
                else
                {
                    if (up)
                    {
                        WindowsInput.Simulate.Events().Release(button).Invoke();
                    }
                    else
                    {
                        WindowsInput.Simulate.Events().Hold(button).Invoke();
                    }
                }
            }
        }
    }

    // For Joystick->Joystick inputs
    private void SimulateContinous(int origin, string s)
    {
        SimulateContinous(_buttons[origin], s);
    }

    private void SimulateContinous(bool pressed, string s)
    {
        if (s.StartsWith("joy_"))
        {
            var button = int.Parse(s.AsSpan(4));
            _buttonsRemapped[button] |= pressed;
        }
    }

    private void ReleaseRemappedButtons()
    {
        // overwrite custom-mapped buttons
        if (Settings.Value("capture") != "0")
        {
            _buttonsRemapped[(int)ControllerButton.Capture] = false;
        }

        if (Settings.Value("home") != "0")
        {
            _buttonsRemapped[(int)ControllerButton.Home] = false;
        }

        // single joycon mode
        if (IsLeft)
        {
            if (Settings.Value("sl_l") != "0")
            {
                _buttonsRemapped[(int)ControllerButton.SL] = false;
            }

            if (Settings.Value("sr_l") != "0")
            {
                _buttonsRemapped[(int)ControllerButton.SR] = false;
            }
        }
        else
        {
            if (Settings.Value("sl_r") != "0")
            {
                _buttonsRemapped[(int)ControllerButton.SL] = false;
            }

            if (Settings.Value("sr_r") != "0")
            {
                _buttonsRemapped[(int)ControllerButton.SR] = false;
            }
        }
    }

    private void SimulateRemappedButtons()
    {
        if (_buttonsDown[(int)ControllerButton.Capture])
        {
            Simulate(Settings.Value("capture"), false);
        }

        if (_buttonsUp[(int)ControllerButton.Capture])
        {
            Simulate(Settings.Value("capture"), false, true);
        }

        if (_buttonsDown[(int)ControllerButton.Home])
        {
            Simulate(Settings.Value("home"), false);
        }

        if (_buttonsUp[(int)ControllerButton.Home])
        {
            Simulate(Settings.Value("home"), false, true);
        }

        SimulateContinous((int)ControllerButton.Capture, Settings.Value("capture"));
        SimulateContinous((int)ControllerButton.Home, Settings.Value("home"));

        if (IsLeft)
        {
            if (_buttonsDown[(int)ControllerButton.SL])
            {
                Simulate(Settings.Value("sl_l"), false);
            }

            if (_buttonsUp[(int)ControllerButton.SL])
            {
                Simulate(Settings.Value("sl_l"), false, true);
            }

            if (_buttonsDown[(int)ControllerButton.SR])
            {
                Simulate(Settings.Value("sr_l"), false);
            }

            if (_buttonsUp[(int)ControllerButton.SR])
            {
                Simulate(Settings.Value("sr_l"), false, true);
            }

            SimulateContinous(_buttons[(int)ControllerButton.SL], Settings.Value("sl_l"));
            SimulateContinous(_buttons[(int)ControllerButton.SR], Settings.Value("sr_l"));
        }

        if (!IsLeft || IsJoined)
        {
            var controller = !IsLeft ? this : Other!;

            if (controller._buttonsDown[(int)ControllerButton.SL])
            {
                Simulate(Settings.Value("sl_r"), false);
            }

            if (controller._buttonsUp[(int)ControllerButton.SL])
            {
                Simulate(Settings.Value("sl_r"), false, true);
            }

            if (controller._buttonsDown[(int)ControllerButton.SR])
            {
                Simulate(Settings.Value("sr_r"), false);
            }

            if (controller._buttonsUp[(int)ControllerButton.SR])
            {
                Simulate(Settings.Value("sr_r"), false, true);
            }

            SimulateContinous(controller._buttons[(int)ControllerButton.SL], Settings.Value("sl_r"));
            SimulateContinous(controller._buttons[(int)ControllerButton.SR], Settings.Value("sr_r"));
        }

        bool hasShaked = IsPrimaryGyro ? _hasShaked : Other._hasShaked;
        SimulateContinous(hasShaked, Settings.Value("shake"));
    }

    private void RemapButtons()
    {
        Array.Copy(_buttons, _buttonsRemapped, _buttons.Length);

        ReleaseRemappedButtons();
        SimulateRemappedButtons();
    }

    private static bool HandleJoyAction(string settingKey, out int button)
    {
        var resVal = Settings.Value(settingKey);
        if (resVal.StartsWith("joy_") && int.TryParse(resVal.AsSpan(4), out button))
        {
            return true;
        }

        button = 0;
        return false;
    }

    private bool IsButtonDown(int button)
    {
        return _buttonsDown[button] || (Other != null && Other._buttonsDown[button]);
    }

    private bool IsButtonUp(int button)
    {
        return _buttonsUp[button] || (Other != null && Other._buttonsUp[button]);
    }

    private bool GetMainAndOtherController(out Joycon main, [NotNullWhen(true)] out Joycon? other)
    {
        (main, other) = (IsLeft || !IsJoined) ? (this, Other) : (Other, this);

        return IsJoined;
    }

    // Must be done by the main controller (in the case they are joined)
    private void DoThingsWithButtonsMainController()
    {
        var timestampNow = Stopwatch.GetTimestamp();

        string? shutdownReason = null;

        // Auto power-off: after inactivity, send the controller the native
        // shutdown command (subcommand 0x06, HCI state 0x00) — the same one
        // the console sends. No gesture, no custom feedback: the LEDs go
        // dark naturally because the controller actually powers off.
        if (Config.PowerOffInactivityMins > 0)
        {
            var timeSinceActivityMs = TimestampToMs(timestampNow - _timestampActivity);
            if (timeSinceActivityMs > Config.PowerOffInactivityMins * 60 * 1000)
            {
                shutdownReason = "inactivity";
            }
        }

        // Holding Home long is just another trigger for the same shutdown.
        if (shutdownReason == null &&
            _buttons[(int)ControllerButton.Home] &&
            TimestampToMs(timestampNow - _buttonsDownTimestamp[(int)ControllerButton.Home]) > 1500)
        {
            shutdownReason = "Home held";
        }

        if (shutdownReason != null)
        {
            if (IsJoined)
            {
                Other.RequestShutdown(shutdownReason);
            }

            RequestShutdown(shutdownReason);
        }

        RemapButtons();
    }

    // Must be done by all controllers when any button is updated (in the case they are joined)
    private void DoThingsWithButtonsEachController()
    {
        if (Config.ChangeOrientationDoubleClick && IsJoycon && !_calibrateSticks && !_calibrateMotion)
        {
            const int MaxClickDelayMs = 300;

            if (_buttonsDown[(int)ControllerButton.Stick])
            {
                if (_lastStickDoubleClick != -1 &&
                    TimestampToMs(_buttonsDownTimestamp[(int)ControllerButton.Stick] - _lastStickDoubleClick) < MaxClickDelayMs)
                {
                    Program.Mgr.JoinOrSplitJoycon(this);
                    _lastStickDoubleClick = -1;
                }
                else
                {
                    _lastStickDoubleClick = _buttonsDownTimestamp[(int)ControllerButton.Stick];
                }
            }
        }

        if (HandleJoyAction("swap_ab", out int button) && IsButtonDown(button))
        {
            Config.SwapAB = !Config.SwapAB;
        }

        if (HandleJoyAction("swap_xy", out button) && IsButtonDown(button))
        {
            Config.SwapXY = !Config.SwapXY;
        }

        if (HandleJoyAction("active_gyro", out button))
        {
            if (Config.GyroHoldToggle)
            {
                if (IsButtonDown(button))
                {
                    ActiveGyro = true;
                }
                else if (IsButtonUp(button))
                {
                    ActiveGyro = false;
                }
            }
            else
            {
                if (IsButtonDown(button))
                {
                    ActiveGyro = !ActiveGyro;
                }
            }
        }

        if (IsPrimaryGyro && Config.ExtraGyroFeature == "mouse")
        {
            // reset mouse position to centre of primary monitor
            if (HandleJoyAction("reset_mouse", out button) &&
                IsButtonDown(button) &&
                _view.TryGetPrimaryScreenSize(out var screenWidth, out var screenHeight))
            {
                WindowsInput.Simulate.Events()
                    .MoveTo(screenWidth / 2, screenHeight / 2)
                    .Invoke();
            }
        }
    }

    // Must be done by all controllers when their motion is updated (in the case they are joined)
    private void DoThingsWithMotionEachController()
    {
        // Filtered motion data: only computed when a consumer exists
        // (gyro mouse/stick/sliders with UseFilteredMotion). DSU uses the raw
        // motion; shake uses the raw accelerometer.
        if (NeedsFilteredMotion())
        {
            _AHRS.GetEulerAngles(_curRotation);
        }

        DetectShake();

        if (UseGyroAnalogSliders())
        {
            int dy;

            if (Config.UseFilteredMotion)
            {
                dy = (int)(Config.GyroAnalogSensitivity * (_curRotation[0] - _curRotation[3]));
            }
            else
            {
                float dt = _AHRS.SamplePeriod;
                dy = (int)(Config.GyroAnalogSensitivity * (_motion.Gyroscope.Y * dt));
            }

            if (_buttons[(int)ControllerButton.Shoulder2])
            {
                _sliderVal[IsLeft ? 0 : 1] = (byte)Math.Clamp(_sliderVal[IsLeft ? 0 : 1] + dy, 0, byte.MaxValue);
            }
            else
            {
                _sliderVal[IsLeft ? 0 : 1] = 0;
            }

            if (!IsJoycon)
            {
                if (_buttons[(int)ControllerButton.Shoulder22])
                {
                    _sliderVal[1] = (byte)Math.Clamp(_sliderVal[1] + dy, 0, byte.MaxValue);
                }
                else
                {
                    _sliderVal[1] = 0;
                }
            }
            else
            {
                _sliderVal[IsLeft ? 1 : 0] = 0;
            }

            if (GetMainAndOtherController(out Joycon mainController, out Joycon? otherController))
            {
                mainController._sliderVal[1] = otherController._sliderVal[1];
            }
        }

        if (IsPrimaryGyro)
        {
            float dt = _AHRS.SamplePeriod;

            if (Config.ExtraGyroFeature.StartsWith("joy"))
            {
                if (Settings.Value("active_gyro") == "0" || ActiveGyro)
                {
                    GetMainAndOtherController(out Joycon mainController, out var _);
                    ref var controlStick = ref (Config.ExtraGyroFeature == "joy_left" ? ref mainController._stick : ref mainController._stick2);

                    float dx, dy;
                    if (Config.UseFilteredMotion)
                    {
                        dx = Config.GyroStickSensitivity[0] * (_curRotation[1] - _curRotation[4]); // yaw
                        dy = -(Config.GyroStickSensitivity[1] * (_curRotation[0] - _curRotation[3])); // pitch
                    }
                    else
                    {
                        dx = Config.GyroStickSensitivity[0] * (_motion.Gyroscope.Z * dt); // yaw
                        dy = -(Config.GyroStickSensitivity[1] * (_motion.Gyroscope.Y * dt)); // pitch
                    }

                    controlStick.X = Math.Clamp(controlStick.X / Config.GyroStickReduction + dx, -1.0f, 1.0f);
                    controlStick.Y = Math.Clamp(controlStick.Y / Config.GyroStickReduction + dy, -1.0f, 1.0f);
                }
            }
            else if (Config.ExtraGyroFeature == "mouse")
            {
                // gyro data is in degrees/s
                if (Settings.Value("active_gyro") == "0" || ActiveGyro)
                {
                    int dx, dy;

                    if (Config.UseFilteredMotion)
                    {
                        dx = (int)(Config.GyroMouseSensitivity[0] * (_curRotation[1] - _curRotation[4])); // yaw
                        dy = (int)-(Config.GyroMouseSensitivity[1] * (_curRotation[0] - _curRotation[3])); // pitch
                    }
                    else
                    {
                        dx = (int)(Config.GyroMouseSensitivity[0] * (_motion.Gyroscope.Z * dt));
                        dy = (int)-(Config.GyroMouseSensitivity[1] * (_motion.Gyroscope.Y * dt));
                    }

                    WindowsInput.Simulate.Events().MoveBy(dx, dy).Invoke();
                }
            }
        }
    }

    private void DoThingsWithButtons()
    {
        // Updating a controller's button impacts the joined controller
        if (GetMainAndOtherController(out Joycon mainController, out Joycon? otherController))
        {
            otherController.DoThingsWithButtonsEachController();
        }

        mainController.DoThingsWithButtonsEachController();
        mainController.DoThingsWithButtonsMainController();
    }

    private void DoThingsWithMotion()
    {
        DoThingsWithMotionEachController();
    }

    private void GetBatteryInfos(ReadOnlySpan<byte> reportBuf)
    {
        byte packetType = reportBuf[0];
        if (packetType != (byte)InputReportMode.StandardFull)
        {
            return;
        }

        var prevBattery = Battery;
        var prevCharging = Charging;

        byte highNibble = BitWrangler.UpperNibble(reportBuf[2]);
        Battery = BitWrangler.ByteToEnumOrDefault(highNibble, BatteryLevel.Unknown, 0x0E);
        Charging = (highNibble & 0x1) == 1;

        // The first Home LED write must carry the real battery state: let the
        // send thread's wait complete.
        _batteryReported.Set();

        if (prevBattery != Battery || prevCharging != Charging)
        {
            Log($"Battery {Battery} (raw 0x{highNibble:X2}), charging={Charging}", LogLevel.Debug, DebugType.Comms);
        }

        if (prevBattery != Battery)
        {
            BatteryChanged();
        }

        if (prevCharging != Charging)
        {
            ChargingChanged();
        }
    }

    private void SendCommands(CancellationToken token)
    {
        // Native cadence (hid-nintendo JC_RUMBLE_PERIOD_MS = 50): rumble is a
        // held value, not a continuous stream — send at most 20x/s.
        const int SendRumbleIntervalMs = 50;
        // Wait (bounded) for the first battery report before the first Home LED
        // computation: the receive thread sets _batteryReported in
        // GetBatteryInfos. Without the wait the Ready event wrote a steady
        // default and the real pattern back-to-back, which the controller could
        // drop after a power-off reconnect.
        const int HomeLightBatteryReportTimeoutMs = 1000;

        Stopwatch timeSinceRumble = new();
        var waitedForBatteryReport = false;

        while (IsDeviceReady)
        {
            token.ThrowIfCancellationRequested();

            if (Program.IsSuspended)
            {
                lock (_transport.Lock)
                {
                    _transport.StopRumbleInSubcommands();
                }

                Thread.Sleep(10);
                continue;
            }

            if (!waitedForBatteryReport)
            {
                waitedForBatteryReport = true;
                _batteryReported.Wait(HomeLightBatteryReportTimeoutMs, token);
            }

            // The receive thread may be handling a request (or a soft
            // reconnect): wait for the device lock instead of the old pause
            // handshake. The rumble buffer is shared with the receive thread's
            // subcommands, so the dequeue is inside the lock too.
            lock (_transport.Lock)
            {
                var sendRumble = false;

                if (!timeSinceRumble.IsRunning || timeSinceRumble.ElapsedMilliseconds > SendRumbleIntervalMs)
                {
                    if (_rumbles.TryDequeueLast(_transport.RumbleBuffer))
                    {
                        // ViGEm re-raises the same feedback value every frame;
                        // only send when it changed from what is applied.
                        sendRumble = _transport.IsRumbleChanged();
                        _transport.CommitRumble();
                        timeSinceRumble.Restart();
                    }
                }

                var subCommandSent = false;
                var homeLightState = HomeLightIndicator.Compute(
                    new HomeLightSettings(Config.HomeLEDOn, Config.HomeLEDIntensity, Config.BatteryIndicatorEnabled),
                    Battery,
                    Charging);

                // This thread starts only after the controller is fully
                // initialized (Begin() == "Ready"), so the first iteration is
                // the ready event: apply the home light once, then only on a
                // real pattern change (config, battery level or charging).
                // The pattern repeats on the controller itself (0x38 full
                // cycles = repeat forever), so no periodic writes are needed.
                if (_lastHomeLightState != homeLightState)
                {
                    subCommandSent = SetHomeLight(homeLightState);
                    _lastHomeLightState = homeLightState;
                }

                if (sendRumble)
                {
                    // A subcommand (home light) already carries the latest
                    // rumble in its rumble field; otherwise send the dedicated
                    // rumble-only report (0x10, no subcommand, no ACK).
                    if (!subCommandSent)
                    {
                        _transport.SendRumbleOnly();
                    }

                    _transport.IgnoreRumbleInSubcommands();
                }
            }

            // Event-driven wait: rumble enqueues wake this immediately; when
            // idle, wake at most 20x/s instead of the previous 200x/s poll.
            _rumbleSignal.Wait(50, token);
        }
    }

    private void ReceiveReports(CancellationToken token)
    {
        Span<byte> buf = stackalloc byte[ReportLength];
        buf.Clear();

        Stopwatch timeSinceError = new();
        Stopwatch timeSinceRequest = new();
        int errorTimerOffsetMs = 0;
        int reconnectAttempts = 0;
        ReceiveError error = ReceiveError.None;

        // For motion timestamp calculation
        _avgReceiveDeltaMs.Clear();
        _avgReceiveDeltaMs.AddValue(15); // default value of 15ms between packets
        _timeSinceReceive.Reset();
        Timestamp = 0;

        while (IsDeviceReady)
        {
            token.ThrowIfCancellationRequested();

            if (Program.IsSuspended)
            {
                Thread.Sleep(10);
                continue;
            }

            if (error == ReceiveError.ReadError)
            {
                Thread.Sleep(10); // to avoid spin
                error = ReceiveError.None;
            }

            // Requests are handled here: the receive thread is the single
            // reader, so it also writes these commands and reads their ACKs.
            bool shutdownRequested = HasPendingShutdown();

            if (_requests.TryPeek(out var request) &&
                (!timeSinceRequest.IsRunning || timeSinceRequest.ElapsedMilliseconds > 500))
            {
                bool requestSuccess;

                lock (_transport.Lock)
                {
                    _transport.StopRumbleInSubcommands();

                    if (request.Kind == SendRequestKind.Shutdown)
                    {
                        requestSuccess = Shutdown(request.Reason ?? "requested");
                        DebugPrint($"Request Shutdown: ok={requestSuccess}", DebugType.Comms);
                    }
                    else
                    {
                        requestSuccess = SetLEDByPadID();
                        DebugPrint($"Request SetLEDByPadID: ok={requestSuccess}", DebugType.Comms);
                    }
                }

                if (requestSuccess)
                {
                    _requests.TryDequeue(out _);
                    timeSinceRequest.Reset();

                    if (request.Kind == SendRequestKind.Shutdown)
                    {
                        // exit
                        continue;
                    }
                }
                else
                {
                    timeSinceRequest.Restart();
                }
            }

            // Attempt reconnection. The device lock keeps the send thread from
            // writing a rumble packet while we talk to the controller.
            if (timeSinceError.ElapsedMilliseconds + errorTimerOffsetMs >= _dropAfterMs)
            {
                if (shutdownRequested || (IsUSB && reconnectAttempts >= 3))
                {
                    Log("Dropped.", LogLevel.Warning);
                    Drop(!shutdownRequested, false);

                    // exit
                    continue;
                }

                lock (_transport.Lock)
                {
                    _transport.StopRumbleInSubcommands();

                    if (IsUSB)
                    {
                        Log("Attempt soft reconnect...");
                        try
                        {
                            USBPairing();
                            SetFeatures();
                            SetReportMode(InputReportMode.StandardFull);
                            RequestSetLEDByPadID();
                        }
                        // ignore and retry
                        catch (Exception e)
                        {
                            Log("Soft reconnect failed.", e, LogLevel.Debug);
                        }
                    }
                    else
                    {
                        //Log("Attempt soft reconnect...");
                        SetReportMode(InputReportMode.StandardFull);
                    }

                    // The controller may have lost its Home LED pattern while
                    // the link was down: re-apply the current state.
                    ResetHomeLight();

                    ++reconnectAttempts;
                    timeSinceError.Restart();
                    errorTimerOffsetMs = 0;
                }
            }

            // Receive controller data
            error = ReceiveRaw(buf);

            switch (error)
            {
                case ReceiveError.None:
                    ProcessInputReport(buf);

                    if (IsDeviceReady)
                    {
                        State = ControllerStatus.MotionDataOk;
                        timeSinceError.Reset();
                        errorTimerOffsetMs = 0;
                        reconnectAttempts = 0;
                    }
                    break;
                case ReceiveError.InvalidHandle:
                    // should not happen
                    Log("Dropped (invalid handle).", LogLevel.Error);
                    Drop(true, false);
                    break;
                case ReceiveError.Disconnected:
                    Log("Disconnected.", LogLevel.Warning);
                    Drop(true, false);
                    break;
                case ReceiveError.NoData:
                    // The read timed out (no report for _dropAfterMs): the
                    // controller went silent, so count a full idle window and
                    // let the watchdog reconnect/drop.
                    timeSinceError.Start();
                    errorTimerOffsetMs += _dropAfterMs;
                    break;
                default:
                    // Read error, invalid packet or interrupt
                    timeSinceError.Start();
                    break;
            }
        }
    }

    private void ExtractSticksValues(ReadOnlySpan<byte> reportBuf)
    {
        if (!SticksSupported())
        {
            return;
        }

        (_stickPrecal, _stick2Precal) = ControllerReportDecoder.DecodeSticksRaw(reportBuf, IsLeft, IsPro, _stickCal);
    }

    private void ExtractButtonsValues(ReadOnlySpan<byte> reportBuf)
    {
        ControllerReportDecoder.DecodeButtons(reportBuf, IsJoycon, IsLeft, _buttons);
    }

    private void ProcessButtonsAndSticks(ReadOnlySpan<byte> reportBuf)
    {
        if (SticksSupported())
        {
            ExtractSticksValues(reportBuf);

            var cal = _stickCal;
            var dz = _deadZone;
            var range = _range;
            var antiDeadzone = Config.StickLeftAntiDeadzone;

            if (_SticksCalibrated)
            {
                cal = _activeStick1;
                dz = StickDeadZoneCalibration.FromConfigLeft(Config);
                range = StickRangeCalibration.FromConfigLeft(Config);
            }

            CalculateStickCenter(_stickPrecal, cal, dz, range, antiDeadzone, ref _stick);

            if (_rawStickLogUntil == 0)
            {
                _rawStickLogUntil = Stopwatch.GetTimestamp();
            }

            double elapsed = Stopwatch.GetElapsedTime(_rawStickLogUntil).TotalSeconds;
            bool deflected = Math.Abs((int)_stickPrecal.X - (int)_stickCal.XCenter) > 300 ||
                             Math.Abs((int)_stickPrecal.Y - (int)_stickCal.YCenter) > 300;
            if (elapsed < 5 || (elapsed < 60 && deflected))
            {
                DebugPrint($"Raw sticks: L=({_stickPrecal.X},{_stickPrecal.Y}) R=({_stick2Precal.X},{_stick2Precal.Y})", DebugType.Threading);
            }

            if (IsPro)
            {
                cal = _stick2Cal;
                dz = _deadZone2;
                range = _range2;
                antiDeadzone = Config.StickRightAntiDeadzone;

                if (_SticksCalibrated)
                {
                    cal = _activeStick2;
                    dz = StickDeadZoneCalibration.FromConfigRight(Config);
                    range = StickRangeCalibration.FromConfigRight(Config);
                }

                CalculateStickCenter(_stick2Precal, cal, dz, range, antiDeadzone, ref _stick2);
            }
            // Read other Joycon's sticks
            else
            {
                _stick2 = Stick.Zero;
            }

            if (_calibrateSticks)
            {
                var sticks = new SticksData(_stickPrecal, _stick2Precal);
                CalibrationStickDatas.Add(sticks);
            }
            else
            {
                //DebugPrint($"X1={_stick[0]:0.00} Y1={_stick[1]:0.00}. X2={_stick2[0]:0.00} Y2={_stick2[1]:0.00}", DebugType.Threading);
            }
        }

        Array.Clear(_buttons);

        ExtractButtonsValues(reportBuf);
    }

    private void CopyInputFromJoinedController()
    {
        if (!GetMainAndOtherController(out Joycon mainController, out Joycon? otherController))
        {
            return;
        }

        mainController._buttons[(int)ControllerButton.B] = otherController._buttons[(int)ControllerButton.DpadDown];
        mainController._buttons[(int)ControllerButton.A] = otherController._buttons[(int)ControllerButton.DpadRight];
        mainController._buttons[(int)ControllerButton.X] = otherController._buttons[(int)ControllerButton.DpadUp];
        mainController._buttons[(int)ControllerButton.Y] = otherController._buttons[(int)ControllerButton.DpadLeft];

        mainController._buttons[(int)ControllerButton.Stick2] = otherController._buttons[(int)ControllerButton.Stick];
        mainController._buttons[(int)ControllerButton.Shoulder21] = otherController._buttons[(int)ControllerButton.Shoulder1];
        mainController._buttons[(int)ControllerButton.Shoulder22] = otherController._buttons[(int)ControllerButton.Shoulder2];

        mainController._buttons[(int)ControllerButton.Home] = otherController._buttons[(int)ControllerButton.Home];
        mainController._buttons[(int)ControllerButton.Plus] = otherController._buttons[(int)ControllerButton.Plus];

        mainController._stick2 = otherController._stick;
    }

    // Must be done by all controllers when their input is updated (in the case they are joined)
    private void UpdateInputActivityEachController()
    {
        var activity = false;
        var timestamp = Stopwatch.GetTimestamp();

        if (SticksSupported())
        {
            const float StickActivityThreshold = 0.1f;
            if (MathF.Abs(_stick.X) > StickActivityThreshold ||
                MathF.Abs(_stick.Y) > StickActivityThreshold ||
                MathF.Abs(_stick2.X) > StickActivityThreshold ||
                MathF.Abs(_stick2.Y) > StickActivityThreshold)
            {
                activity = true;
            }
        }

        for (var i = 0; i < _buttons.Length; ++i)
        {
            _buttonsUp[i] = _buttonsPrev[i] && !_buttons[i];
            _buttonsDown[i] = !_buttonsPrev[i] && _buttons[i];
            if (_buttonsPrev[i] != _buttons[i])
            {
                _buttonsDownTimestamp[i] = _buttons[i] ? timestamp : -1;
            }

            if (_buttonsUp[i] || _buttonsDown[i])
            {
                activity = true;
            }
        }

        Array.Copy(_buttons, _buttonsPrev, _buttons.Length);

        if (activity)
        {
            _timestampActivity = timestamp;
        }
    }

    private void UpdateInputActivity()
    {
        if (!GetMainAndOtherController(out Joycon mainController, out Joycon? otherController))
        {
            mainController.UpdateInputActivityEachController();
            return;
        }

        // Need to update both joined controllers in case they are split afterward
        mainController.UpdateInputActivityEachController();
        otherController.UpdateInputActivityEachController();

        // Consider the other joined controller active when the main controller is (so it doesn't power off after splitting)
        var mostRecentActivity = Math.Max(mainController._timestampActivity, otherController._timestampActivity);
        mainController._timestampActivity = mostRecentActivity;
        otherController._timestampActivity = mostRecentActivity;
    }

    private static long TimestampToMs(long timestamp)
    {
        long ticksPerMillisecond = Stopwatch.Frequency / 1000;
        return timestamp / ticksPerMillisecond;
    }

    // Get Gyro/Accel data
    private bool ExtractMotionValues(ReadOnlySpan<byte> reportBuf, int n = 0)
    {
        if (!MotionSupported() || reportBuf[0] != (byte)InputReportMode.StandardFull)
        {
            return false;
        }

        var offset = n * 12;

        MotionShort motionRaw = new(
            gyroscope: new(
                X: BitWrangler.EncodeBytesAsWordLittleEndianSigned(reportBuf[19 + offset], reportBuf[20 + offset]),
                Y: BitWrangler.EncodeBytesAsWordLittleEndianSigned(reportBuf[21 + offset], reportBuf[22 + offset]),
                Z: BitWrangler.EncodeBytesAsWordLittleEndianSigned(reportBuf[23 + offset], reportBuf[24 + offset])
            ),
            accelerometer: new(
                X: BitWrangler.EncodeBytesAsWordLittleEndianSigned(reportBuf[13 + offset], reportBuf[14 + offset]),
                Y: BitWrangler.EncodeBytesAsWordLittleEndianSigned(reportBuf[15 + offset], reportBuf[16 + offset]),
                Z: BitWrangler.EncodeBytesAsWordLittleEndianSigned(reportBuf[17 + offset], reportBuf[18 + offset])
            )
        );

        if (_calibrateMotion)
        {
            // We need to add the accelerometer offset from the origin position when it's on a flat surface
            ThreeAxisShort accOffset;
            if (IsPro)
            {
                accOffset = _accProHorOffset;
            }
            else if (IsLeft)
            {
                accOffset = _accLeftHorOffset;
            }
            else
            {
                accOffset = _accRightHorOffset;
            }

            var motionData = new MotionShort(motionRaw.Gyroscope, motionRaw.Accelerometer - accOffset);
            CalibrationMotionDatas.Add(motionData);
        }

        var direction = IsLeft ? 1 : -1;

        MotionShort neutral = _motionCalibrated
            ? new(
                accelerometer: new(
                    X: _activeMotionData[3],
                    Y: _activeMotionData[4],
                    Z: _activeMotionData[5]
                ),
                gyroscope: new(
                    X: _activeMotionData[0],
                    Y: _activeMotionData[1],
                    Z: _activeMotionData[2]
                )
            )
            : new(
                // Don't use neutral position with factory calibration for the accelerometer, it's more accurate
                accelerometer: ThreeAxisShort.Zero,
                gyroscope: _motionCalibration.GyroscopeNeutral
            );

        _motion.Accelerometer.X = (motionRaw.Accelerometer.X - neutral.Accelerometer.X) * (1.0f / (_motionCalibration.AccelerometerSensitivity.X - _motionCalibration.AccelerometerNeutral.X)) * 4.0f;
        _motion.Accelerometer.Y = direction * (motionRaw.Accelerometer.Y - neutral.Accelerometer.Y) * (1.0f / (_motionCalibration.AccelerometerSensitivity.Y - _motionCalibration.AccelerometerNeutral.Y)) * 4.0f;
        _motion.Accelerometer.Z = direction * (motionRaw.Accelerometer.Z - neutral.Accelerometer.Z) * (1.0f / (_motionCalibration.AccelerometerSensitivity.Z - _motionCalibration.AccelerometerNeutral.Z)) * 4.0f;

        _motion.Gyroscope.X = (motionRaw.Gyroscope.X - neutral.Gyroscope.X) * (816.0f / (_motionCalibration.GyroscopeSensitivity.X - neutral.Gyroscope.X));
        _motion.Gyroscope.Y = -direction * (motionRaw.Gyroscope.Y - neutral.Gyroscope.Y) * (816.0f / (_motionCalibration.GyroscopeSensitivity.Y - neutral.Gyroscope.Y));
        _motion.Gyroscope.Z = -direction * (motionRaw.Gyroscope.Z - neutral.Gyroscope.Z) * (816.0f / (_motionCalibration.GyroscopeSensitivity.Z - neutral.Gyroscope.Z));

        if (IsJoycon && Other == null)
        {
            // single joycon mode; Z do not swap, rest do
            if (IsLeft)
            {
                _motion.Accelerometer.X = -_motion.Accelerometer.X;
                _motion.Accelerometer.Y = -_motion.Accelerometer.Y;
                _motion.Gyroscope.X = -_motion.Gyroscope.X;
            }
            else
            {
                _motion.Gyroscope.Y = -_motion.Gyroscope.Y;
            }

            var temp = _motion.Accelerometer.X;
            _motion.Accelerometer.X = _motion.Accelerometer.Y;
            _motion.Accelerometer.Y = -temp;

            temp = _motion.Gyroscope.X;
            _motion.Gyroscope.X = _motion.Gyroscope.Y;
            _motion.Gyroscope.Y = temp;
        }

        // Update rotation Quaternion (only when a consumer of the filtered
        // orientation exists; see NeedsFilteredMotion)
        if (NeedsFilteredMotion())
        {
            var degToRad = 0.0174533f;
            _AHRS.Update(
                _motion.Gyroscope.X * degToRad,
                _motion.Gyroscope.Y * degToRad,
                _motion.Gyroscope.Z * degToRad,
                _motion.Accelerometer.X,
                _motion.Accelerometer.Y,
                _motion.Accelerometer.Z
            );
        }

        return true;
    }

    public void Begin()
    {
        if (_receiveReportsThread != null || _sendCommandsThread != null)
        {
            Log("Poll thread cannot start!", LogLevel.Error);
            return;
        }

        _ctsCommunications ??= new();

        // Suppress the rumble "connect burst" (Windows/ViGEm probing the motors
        // right after the virtual device is created) for the first 2 seconds.
        _rumbleSuppressUntil = Stopwatch.GetTimestamp() + 2 * Stopwatch.Frequency;

        // Note: the receive phase is blocking and interruptible via the
        // transport's InterruptRead (upstream "read interrupt" change).

        _receiveReportsThread = new Thread(
            () =>
            {
                try
                {
                    ThreadBoundary.SafeRun(
                        () => ReceiveReports(_ctsCommunications.Token),
                        _logger,
                        "Thread receive reports error."
                    );
                    Log("Thread receive reports finished.", LogLevel.Debug);
                }
                catch (OperationCanceledException) when (_ctsCommunications.IsCancellationRequested)
                {
                    Log("Thread receive reports canceled.", LogLevel.Debug);
                }
            }
        )
        {
            IsBackground = true
        };

        _sendCommandsThread = new Thread(
            () =>
            {
                try
                {
                    ThreadBoundary.SafeRun(
                        () => SendCommands(_ctsCommunications.Token),
                        _logger,
                        "Thread send commands error."
                    );
                    Log("Thread send commands finished.", LogLevel.Debug);
                }
                catch (OperationCanceledException) when (_ctsCommunications.IsCancellationRequested)
                {
                    Log("Thread send commands canceled.", LogLevel.Debug);
                }
            }
        )
        {
            IsBackground = true
        };

        _sendCommandsThread.Start();
        Log("Thread send commands started.", LogLevel.Debug);

        _receiveReportsThread.Start();
        Log("Thread receive reports started.", LogLevel.Debug);

        Log("Ready.");
    }

    private void LogPipelineLatency()
    {
        if (_pipelineLatencyMs.Count == 0)
        {
            return;
        }

        _pipelineLatencyMs.Sort();
        double avg = _pipelineLatencyMs.Average();
        double p95 = _pipelineLatencyMs[(int)(0.95 * (_pipelineLatencyMs.Count - 1))];
        double max = _pipelineLatencyMs[^1];
        DebugPrint($"Pipeline latency (read->submit) ms: avg={avg:F2} p95={p95:F2} max={max:F1} n={_pipelineLatencyMs.Count}", DebugType.Threading);
        _pipelineLatencyMs.Clear();
    }

    private static float GetOctagonRadius(float angle, float cardinalRadius, float diagonalRadius)
    {
        float cos = MathF.Abs(MathF.Cos(angle));
        float sin = MathF.Abs(MathF.Sin(angle));

        float max = MathF.Max(cos, sin);
        float min = MathF.Min(cos, sin);

        // For a regular octagon: radius = 1/(max + k*min) where k = sqrt(2) - 1
        float k = (cardinalRadius / diagonalRadius) * (MathF.Sqrt(2) - 1.0f);

        float baseRadius = 1.0f / (max + k * min);
        float radius = baseRadius * cardinalRadius;

        return radius;
    }

    private void CalculateStickCenter(TwoAxisUShort vals, StickLimitsCalibration cal, float deadzone, float range, float[] antiDeadzone, ref Stick stick)
    {
        float dx = vals.X - cal.XCenter;
        float dy = vals.Y - cal.YCenter;

        float normalizedX = dx / (dx > 0 ? cal.XMax : cal.XMin);
        float normalizedY = dy / (dy > 0 ? cal.YMax : cal.YMin);

        float magnitude = MathF.Sqrt(normalizedX * normalizedX + normalizedY * normalizedY);

        if (magnitude <= deadzone || range <= deadzone)
        {
            // Inner deadzone
            stick.X = 0.0f;
            stick.Y = 0.0f;
        }
        else
        {
            float normalizedMagnitudeX = Math.Min(1.0f, (magnitude - deadzone) / (range - deadzone));
            float normalizedMagnitudeY = normalizedMagnitudeX;

            if (antiDeadzone[0] > 0.0f)
            {
                normalizedMagnitudeX = antiDeadzone[0] + (1.0f - antiDeadzone[0]) * normalizedMagnitudeX;
            }

            if (antiDeadzone[1] > 0.0f)
            {
                normalizedMagnitudeY = antiDeadzone[1] + (1.0f - antiDeadzone[1]) * normalizedMagnitudeY;
            }

            normalizedX *= normalizedMagnitudeX / magnitude;
            normalizedY *= normalizedMagnitudeY / magnitude;

            if (Config.SticksShape == StickShape.Circle || normalizedX == 0f || normalizedY == 0f)
            {
                stick.X = normalizedX;
                stick.Y = normalizedY;
            }
            else if (Config.SticksShape == StickShape.N64)
            {
                float angle = MathF.Atan2(normalizedX, normalizedY);
                float radius = GetOctagonRadius(angle, cardinalRadius: 1.0f, diagonalRadius: 1.9f);

                stick.X = normalizedX * radius;
                stick.Y = normalizedY * radius;
            }
            else
            {
                // Expand the circle to a square area
                if (Math.Abs(normalizedX) > Math.Abs(normalizedY))
                {
                    stick.X = Math.Sign(normalizedX) * normalizedMagnitudeX;
                    stick.Y = stick.X * normalizedY / normalizedX;
                }
                else
                {
                    stick.Y = Math.Sign(normalizedY) * normalizedMagnitudeY;
                    stick.X = stick.Y * normalizedX / normalizedY;
                }
            }

            stick.X = Math.Clamp(stick.X, -1.0f, 1.0f);
            stick.Y = Math.Clamp(stick.Y, -1.0f, 1.0f);
        }
    }

    public void SetRumble(float lowFreq, float highFreq, float lowAmplitude, float highAmplitude)
    {
        if (State <= ControllerStatus.Attached)
        {
            return;
        }

        // RumbleStrength scales the XInput feedback down: the Switch motors are
        // much stronger than the native console rumble at full XInput amplitude,
        // so the default keeps the experience closer to Steam/native.
        float strength = Config.RumbleStrength;
        _rumbles.Enqueue(lowFreq, highFreq, lowAmplitude * strength, highAmplitude * strength);

        // Wake the send thread immediately instead of waiting for its next poll.
        _rumbleSignal.Release();
    }

    private bool CalibrationDataSupported()
    {
        return !IsThirdParty && (IsJoycon || IsPro || IsN64);
    }

    private bool SticksSupported()
    {
        return IsJoycon || IsPro || IsN64;
    }

    public bool MotionSupported()
    {
        return IsJoycon || IsPro;
    }

    public bool HomeLightSupported()
    {
        return Type == ControllerType.JoyconRight || IsPro;
    }

    private bool UseGyroAnalogSliders()
    {
        return Config.GyroAnalogSliders && MotionSupported() && (!IsJoycon || Other != null);
    }

    // True only when something actually consumes the filtered orientation
    // (AHRS/Euler). Consumers: gyro mouse, gyro stick (joy_left/joy_right) and
    // gyro analog sliders — all only when UseFilteredMotion is on. DSU motion
    // uses the raw gyro/accel; DetectShake uses the raw accelerometer.
    private bool NeedsFilteredMotion()
    {
        if (!Config.UseFilteredMotion)
        {
            return false;
        }

        bool gyroFeatureActive = Config.ExtraGyroFeature == "mouse" || Config.ExtraGyroFeature.StartsWith("joy");
        return UseGyroAnalogSliders() || (IsPrimaryGyro && gyroFeatureActive);
    }

    // Wait (bounded) for the first StandardFull input report before issuing SPI
    // subcommands. The controller answers SPI only once it is actually reporting
    // in the new mode; the SetReportMode ACK alone is not enough (the USB->BT
    // fallback re-enumerates for a few seconds before reporting).
    private void WaitForFirstStandardFullReport()
    {
        var readiness = new TransportReadiness();
        Span<byte> report = stackalloc byte[ReportLength];
        long start = Stopwatch.GetTimestamp();

        while (!readiness.IsReadyForSpi)
        {
            int elapsedMs = (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            int remainingMs = FirstReportTimeoutMs - elapsedMs;
            if (remainingMs <= 0)
            {
                throw new DeviceComFailedException("first input report");
            }

            int length = _transport.Read(report, Math.Min(remainingMs, 100));
            if (length > 0)
            {
                DebugPrint($"wait-first-report: type=0x{report[0]:X2} len={length} elapsed={elapsedMs}ms", DebugType.Comms);
            }
            TransportReadiness.ObserveRead(readiness, length, report[0]);
            if (length < 0)
            {
                // Transient read error while the transport re-enumerates (e.g.
                // the USB -> BT fallback): keep waiting instead of failing.
                DebugPrint("First report read error; retrying.", DebugType.Comms);
                Thread.Sleep(10);
            }
        }
    }

    private bool DumpCalibrationData()
    {
        if (!CalibrationDataSupported())
        {
            _deadZone = StickDeadZoneCalibration.FromConfigLeft(Config);
            _deadZone2 = StickDeadZoneCalibration.FromConfigRight(Config);

            _range = StickRangeCalibration.FromConfigLeft(Config);
            _range2 = StickRangeCalibration.FromConfigRight(Config);

            _DumpedCalibration = false;

            return true;
        }

        var ok = true;

        // get user calibration data if possible

        // Sticks axis
        {
            var userStickData = _transport.ReadSPICheck(SPIPage.UserStickCalibration, ref ok);
            var factoryStickData = _transport.ReadSPICheck(SPIPage.FactoryStickCalibration, ref ok);

            PrintArray<byte>(userStickData.AsSpan(), DebugType.Comms, "User stick cal raw: {0:S}");
            PrintArray<byte>(factoryStickData.AsSpan(), DebugType.Comms, "Factory stick cal raw: {0:S}");

            var stick1Data = new ReadOnlySpan<byte>(userStickData, IsLeft ? 2 : 13, 9);
            var stick1Name = IsLeft ? "left" : "right";

            if (ok)
            {
                if (userStickData[IsLeft ? 0 : 11] == 0xB2 && userStickData[IsLeft ? 1 : 12] == 0xA1)
                {
                    DebugPrint($"Retrieve user {stick1Name} stick calibration data.", DebugType.Comms);
                }
                else
                {
                    stick1Data = new ReadOnlySpan<byte>(factoryStickData, IsLeft ? 0 : 9, 9);

                    DebugPrint($"Retrieve factory {stick1Name} stick calibration data.", DebugType.Comms);
                }
            }

            _stickCal = IsLeft ?
                StickLimitsCalibration.FromLeftStickCalibrationBytes(stick1Data) :
                StickLimitsCalibration.FromRightStickCalibrationBytes(stick1Data);

            DebugPrint(_stickCal, DebugType.None);

            if (IsPro) //If it is pro, then it is also always left
            {
                var stick2Data = new ReadOnlySpan<byte>(userStickData, 13, 9);
                var stick2Name = "right";

                if (ok)
                {
                    if (userStickData[11] == 0xB2 && userStickData[12] == 0xA1)
                    {
                        DebugPrint($"Retrieve user {stick2Name} stick calibration data.", DebugType.Comms);
                    }
                    else
                    {
                        stick2Data = new ReadOnlySpan<byte>(factoryStickData, 9, 9);

                        DebugPrint($"Retrieve factory {stick2Name} stick calibration data.", DebugType.Comms);
                    }
                }

                _stick2Cal = StickLimitsCalibration.FromRightStickCalibrationBytes(stick2Data);

                DebugPrint(_stick2Cal, DebugType.None);
            }
        }

        // Sticks deadzones and ranges
        // Looks like the range is a 12 bits precision ratio.
        // I suppose the right way to interpret it is as a float by dividing it by 0xFFF
        {
            var factoryDeadzoneData = _transport.ReadSPICheck(SPIPage.StickDeadZone, ref ok);

            var offset = IsLeft ? 0 : 0x12;

            _deadZone = new StickDeadZoneCalibration(_stickCal, factoryDeadzoneData.AsSpan(offset, 2));
            _range = new StickRangeCalibration(factoryDeadzoneData.AsSpan(offset + 1, 2));

            if (IsPro) //If it is pro, then it is also always left
            {
                offset = 0x12;

                _deadZone2 = new StickDeadZoneCalibration(_stick2Cal, factoryDeadzoneData.AsSpan(offset, 2));
                _range2 = new StickRangeCalibration(factoryDeadzoneData.AsSpan(offset + 1, 2));
            }
        }

        // Gyro and accelerometer
        if (MotionSupported())
        {
            var userSensorData = _transport.ReadSPICheck(SPIPage.UserMotionCalibration, ref ok);
            var sensorData = new ReadOnlySpan<byte>(userSensorData, 2, 24);

            if (ok)
            {
                if (userSensorData[0] == 0xB2 && userSensorData[1] == 0xA1)
                {
                    DebugPrint("Retrieve user sensors calibration data.", DebugType.Comms);
                }
                else
                {
                    var factorySensorData = _transport.ReadSPICheck(SPIPage.FactoryMotionCalibration, ref ok);
                    sensorData = new ReadOnlySpan<byte>(factorySensorData, 0, 24);

                    DebugPrint("Retrieve factory sensors calibration data.", DebugType.Comms);
                }
            }

            _motionCalibration = new MotionCalibration(sensorData);

            if (_motionCalibration.UsedDefaultValues)
            {
                Log("Some sensor calibrations datas are missing, fallback to default ones.", LogLevel.Warning);
            }

            DebugPrint(_motionCalibration, DebugType.Motion);
        }

        if (!ok)
        {
            Log("Error while reading calibration datas.", LogLevel.Error);
        }

        _DumpedCalibration = ok;

        return ok;
    }

    public void SetCalibration(bool userCalibration)
    {
        if (userCalibration)
        {
            GetActiveMotionData();
            GetActiveSticksData();
        }
        else
        {
            _motionCalibrated = false;
            _SticksCalibrated = false;
        }

        var calibrationType = _SticksCalibrated ? "user" : _DumpedCalibration ? "controller" : "default";
        Log($"Using {calibrationType} sticks calibration.");

        if (MotionSupported())
        {
            calibrationType = _motionCalibrated ? "user" : _DumpedCalibration ? "controller" : "default";
            Log($"Using {calibrationType} sensors calibration.");
        }
    }

    private void PrintArray<T>(
        ReadOnlySpan<T> array,
        DebugType type = DebugType.None,
        string format = "{0:S}"
    )
    {
        if (!ShouldLog(type))
        {
            return;
        }

        var arrayAsStr = string.Empty;

        if (!array.IsEmpty)
        {
            var output = new StringBuilder();

            var elementFormat = array[0] switch
            {
                byte => "{0:X2} ",
                float => "{0:F} ",
                _ => "{0:D} "
            };

            foreach (var element in array)
            {
                output.AppendFormat(elementFormat, element);
            }

            arrayAsStr = output.ToString(0, output.Length - 1); // Remove trailing space
        }

        Log(string.Format(format, arrayAsStr), LogLevel.Debug, type);
    }

    public class StateChangedEventArgs : EventArgs
    {
        public ControllerStatus State { get; }

        public StateChangedEventArgs(ControllerStatus state)
        {
            State = state;
        }
    }

    private ControllerMappingSnapshot BuildSnapshot()
    {
        return new ControllerMappingSnapshot
        {
            Buttons = _buttonsRemapped,
            Stick = _stick,
            Stick2 = _stick2,
            SliderLeft = _sliderVal[0],
            SliderRight = _sliderVal[1],
            IsN64 = IsN64,
            IsJoycon = IsJoycon,
            IsLeft = IsLeft,
            SticksSupported = SticksSupported(),
            GyroAnalogSliders = UseGyroAnalogSliders(),
            SwapAB = Config.SwapAB,
            SwapXY = Config.SwapXY,
            MinusToShare = Config.MinusToShare,
            Joined = Other != null,
            JoinedToSelf = ReferenceEquals(Other, this),
            OtherSwapAB = Other?.Config.SwapAB ?? false,
            OtherSwapXY = Other?.Config.SwapXY ?? false,
            OtherGyroAnalogSliders = Other?.UseGyroAnalogSliders() ?? false,
        };
    }

    private OutputControllerXbox360InputState MapToXbox360Input()
    {
        return ControllerOutputMapper.MapToXbox360(BuildSnapshot());
    }

    public OutputControllerDualShock4InputState MapToDualShock4Input()
    {
        return ControllerOutputMapper.MapToDualShock4(BuildSnapshot());
    }

    public static string GetControllerName(ControllerType type)
    {
        return type switch
        {
#pragma warning disable IDE0055 // Disable formatting
            ControllerType.JoyconLeft  => "Left joycon",
            ControllerType.JoyconRight => "Right joycon",
            ControllerType.Pro         => "Pro controller",
            ControllerType.SNES        => "SNES controller",
            ControllerType.NES         => "NES controller",
            ControllerType.FamicomI    => "Famicom I controller",
            ControllerType.FamicomII   => "Famicom II controller",
            ControllerType.N64         => "N64 controller",
            _                          => "Controller"
#pragma warning restore IDE0055
        };
    }

    public string GetControllerName()
    {
        return GetControllerName(Type);
    }

    public void StartSticksCalibration()
    {
        CalibrationStickDatas.Clear();
        _calibrateSticks = true;
    }

    public void StopSticksCalibration(bool clean = false)
    {
        _calibrateSticks = false;

        if (clean)
        {
            CalibrationStickDatas.Clear();
        }
    }

    public void StartMotionCalibration()
    {
        CalibrationMotionDatas.Clear();
        _calibrateMotion = true;
    }

    public void StopMotionCalibration(bool clean = false)
    {
        _calibrateMotion = false;

        if (clean)
        {
            CalibrationMotionDatas.Clear();
        }
    }

    private void Log(string message, LogLevel level = LogLevel.Info, DebugType type = DebugType.None)
    {
        if (level == LogLevel.Debug && type != DebugType.None)
        {
            _logger?.Log($"[P{PadId + 1}] [{type.ToString().ToUpper()}] {message}", level);
        }
        else
        {
            _logger?.Log($"[P{PadId + 1}] {message}", level);
        }
    }

    private void Log(string message, Exception e, LogLevel level = LogLevel.Error)
    {
        _logger?.Log($"[P{PadId + 1}] {message}", e, level);
    }

    public void ApplyConfig(bool showErrors = true)
    {
        var oldConfig = Config.Clone();
        Config.ShowErrors = showErrors;
        Config.Update();

        if (oldConfig.ShowAsXInput != Config.ShowAsXInput)
        {
            if (Config.ShowAsXInput)
            {
                if (CanEnableOutput(this))
                {
                    OutXbox.Connect();
                }
            }
            else
            {
                OutXbox.Disconnect();
            }
        }

        if (oldConfig.ShowAsDs4 != Config.ShowAsDs4)
        {
            if (Config.ShowAsDs4)
            {
                if (CanEnableOutput(this))
                {
                    OutDs4.Connect();
                }
            }
            else
            {
                OutDs4.Disconnect();
            }
        }

        if (!CalibrationDataSupported())
        {
            if (oldConfig.StickLeftDeadzone != Config.StickLeftDeadzone)
            {
                _deadZone = StickDeadZoneCalibration.FromConfigLeft(Config);
            }

            if (oldConfig.StickRightDeadzone != Config.StickRightDeadzone)
            {
                _deadZone2 = StickDeadZoneCalibration.FromConfigRight(Config);
            }

            if (oldConfig.StickLeftRange != Config.StickLeftRange)
            {
                _range = StickRangeCalibration.FromConfigLeft(Config);
            }

            if (oldConfig.StickRightRange != Config.StickRightRange)
            {
                _range2 = StickRangeCalibration.FromConfigRight(Config);
            }
        }

        if (oldConfig.AllowCalibration != Config.AllowCalibration)
        {
            SetCalibration(Config.AllowCalibration);
        }

        if (oldConfig.HomeLEDOn != Config.HomeLEDOn ||
            oldConfig.HomeLEDIntensity != Config.HomeLEDIntensity ||
            oldConfig.BatteryIndicatorEnabled != Config.BatteryIndicatorEnabled)
        {
            // Recompute the Home LED pattern now instead of waiting for the next tick.
            _rumbleSignal.Release();
        }
    }

    private class RumbleQueue
    {
        private struct Rumble(float lowFreq, float highFreq, float lowAmplitude, float highAmplitude)
        {
            public float LowFreq = lowFreq;
            public float HighFreq = highFreq;
            public float LowAmplitude = lowAmplitude;
            public float HighAmplitude = highAmplitude;
        }

        private const int MaxRumble = 15;
        private readonly ConcurrentSpinQueue<Rumble> _queue;

        public RumbleQueue()
        {
            _queue = new(MaxRumble);

            var noRumble = new Rumble(0f, 0f, 0f, 0f);
            _queue.Enqueue(noRumble);
        }

        public void Enqueue(float lowFreq, float highFreq, float lowAmplitude, float highAmplitude)
        {
            var rumble = new Rumble(lowFreq, highFreq, lowAmplitude, highAmplitude);
            _queue.Enqueue(rumble);
        }

        private static byte EncodeAmplitude(float amp)
        {
            // Determined with the tables at https://github.com/dekuNukem/Nintendo_Switch_Reverse_Engineering/blob/master/rumble_data_table.md
            return amp switch
            {
                < 0.01182818f => (byte)MathF.Round(10467 * amp * amp + 45.408f * amp),
                < 0.1124807f => (byte)MathF.Round(4 * MathF.Log2(amp) + 27.608f),
                < 0.2249712f => (byte)MathF.Round(16 * MathF.Log2(amp) + 65.435f),
                < 1.003f => (byte)MathF.Round(32 * MathF.Log2(amp) + 99.87f),
                _ => 0
            };
        }

        private static ushort EncodeLowAmplitude(byte encodedAmplitude)
        {
            return (ushort)(ushort.RotateRight(encodedAmplitude, 1) + 0x40);
        }

        private static byte EncodeHighAmplitude(byte encodedAmplitude)
        {
            return (byte)(encodedAmplitude * 2);
        }

        private static byte EncodeFrequency(float frequency)
        {
            return (byte)MathF.Round(32f * MathF.Log2(frequency * 0.1f));
        }

        private static ushort EncodeHighFrequency(float frequency)
        {
            return (ushort)((EncodeFrequency(frequency) - 0x60) * 4);
        }

        private static byte EncodeLowFrequency(float frequency)
        {
            return (byte)(EncodeFrequency(frequency) - 0x40);
        }

        private static void EncodeRumble(Span<byte> rumbleData, float lowFreq, float highFreq, float amplitude)
        {
            if (amplitude <= 0.0f)
            {
                rumbleData[0] = 0x0;
                rumbleData[1] = 0x1;
                rumbleData[2] = 0x40;
                rumbleData[3] = 0x40;

                return;
            }

            var hf = EncodeHighFrequency(highFreq);
            var lf = EncodeLowFrequency(lowFreq);

            var encodedAmplitude = EncodeAmplitude(amplitude);
            var ha = EncodeHighAmplitude(encodedAmplitude);
            var la = EncodeLowAmplitude(encodedAmplitude);

            rumbleData[0] = (byte)(hf & 0xFF);
            rumbleData[1] = (byte)(((hf >> 8) & 0xFF) + ha);
            rumbleData[2] = (byte)(((la >> 8) & 0xFF) + lf);
            rumbleData[3] = (byte)(la & 0xFF);
        }

        private static void Encode(Span<byte> rumbleData, Rumble rumble)
        {
            rumble.LowFreq = Math.Clamp(rumble.LowFreq, 40.875885f, 626.286133f);
            rumble.HighFreq = Math.Clamp(rumble.HighFreq, 81.75177f, 1252.572266f);
            rumble.LowAmplitude = Math.Clamp(rumble.LowAmplitude, 0.0f, 1.0f);
            rumble.HighAmplitude = Math.Clamp(rumble.HighAmplitude, 0.0f, 1.0f);

            // Left rumble
            EncodeRumble(rumbleData[..4], rumble.LowFreq, rumble.HighFreq, rumble.HighAmplitude);

            // Right rumble
            EncodeRumble(rumbleData.Slice(4, 4), rumble.LowFreq, rumble.HighFreq, rumble.LowAmplitude);
        }

        // Keep only the latest rumble value: ViGEm re-raises the same feedback
        // every frame, so intermediate entries are stale and only the newest
        // one matters for the next update.
        public bool TryDequeueLast(Span<byte> rumbleData)
        {
            Rumble? latest = null;

            while (_queue.TryDequeue(out var rumble))
            {
                latest = rumble;
            }

            if (!latest.HasValue)
            {
                return false;
            }

            Encode(rumbleData, latest.Value);

            return true;
        }

        public void Clear()
        {
            _queue.Clear();
        }
    }

    private class RollingAverage
    {
        private readonly Queue<int> _samples;
        private readonly int _size;
        private long _sum;

        public RollingAverage(int size)
        {
            _size = size;
            _samples = new Queue<int>(size);
            _sum = 0;
        }

        public void AddValue(int value)
        {
            if (_samples.Count >= _size)
            {
                int sample = _samples.Dequeue();
                _sum -= sample;
            }

            _samples.Enqueue(value);
            _sum += value;
        }

        public void Clear()
        {
            _samples.Clear();
            _sum = 0;
        }

        public bool Empty()
        {
            return _samples.Count == 0;
        }

        public float GetAverage()
        {
            return Empty() ? 0 : _sum / _samples.Count;
        }
    }
}

public record struct SticksData(TwoAxisUShort Stick1, TwoAxisUShort Stick2);
