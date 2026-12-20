using BetterJoy.Collections;
using BetterJoy.Config;
using BetterJoy.Controller;
using BetterJoy.Controller.Mapping;
using BetterJoy.Forms;
using BetterJoy.HIDApi.Exceptions;
using BetterJoy.HIDApi.Native;
using BetterJoy.Logging;
using BetterJoy.Network;
using BetterJoy.Threading;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace BetterJoy;

public readonly struct ControllerIdentifier
{
    public readonly string Path;
    public readonly long TimestampCreation;

    public ControllerIdentifier(Joycon controller)
    {
        Path = controller.Path;
        TimestampCreation = controller.TimestampCreation;
    }
}

public class JoyconManager
{
    private const ushort VendorId = 0x57e;
    private const ushort ProductL = 0x2006;
    private const ushort ProductR = 0x2007;
    private const ushort ProductPro = 0x2009;
    private const ushort ProductSNES = 0x2017;
    private const ushort ProductNES = 0x2007;
    private const ushort ProductFamicomI = 0x2007;
    private const ushort ProductFamicomII = 0x2007;
    private const ushort ProductN64 = 0x2019;

    private readonly ILogger? _logger;
    private readonly MainForm _form;

    [MemberNotNullWhen(returnValue: true,
        nameof(_ctsDevicesNotifications),
        nameof(_devicesNotificationTask))]
    public bool Running { get; private set; } = false;
    private CancellationTokenSource? _ctsDevicesNotifications;

    public ConcurrentList<Joycon> Controllers { get; } = []; // connected controllers

    private readonly Channel<DeviceNotification> _channelDeviceNotifications;
    private Task? _devicesNotificationTask;

    private readonly Lock _joinOrSplitJoyconLock = new();

    // Loop protection: stop auto-reconnect after repeated attach failures on the
    // same device path (e.g. another program holding the controller). Attempts
    // resume once the failure window expires or the controller reconnects.
    private const int MaxAttachFailures = 3;
    private static readonly TimeSpan AttachFailureWindow = TimeSpan.FromSeconds(30);
    private readonly Dictionary<string, (int Failures, long LastFailure)> _attachFailures = [];

    // One logical controller per MAC, shared across USB/Bluetooth (ADR-004).
    private readonly Dictionary<string, ControllerSession> _sessions = [];

    // Identity used for dedupe and pad persistence: the controller MAC, which
    // is canonical for both transports (GetMAC reverses the Bluetooth serial
    // to the same byte order as the USB device-info answer). Falls back to
    // the device path when the controller does not report a MAC.
    private static string? IdentityOf(Joycon controller)
    {
        var mac = controller.MacAddress.ToString();
        return mac == "000000000000" ? null : mac;
    }

    // Parse the Bluetooth HID serial into the canonical MAC identity (the same
    // value the active USB transport reports via the device-info subcommand).
    // The serial lists the MAC bytes reversed; see Joycon.GetMAC().
    internal static string? BtIdentity(string serial)
    {
        if (serial.Length < 12)
        {
            return null;
        }

        try
        {
            MacAddress mac = default;
            Span<byte> macBytes = mac;

            for (var n = 0; n < macBytes.Length; n++)
            {
                macBytes[n] = Convert.ToByte(serial.Substring(n * 2, 2), 16);
            }

            macBytes.Reverse();

            var id = mac.ToString();
            return id == "000000000000" ? null : id;
        }
        catch
        {
            return null;
        }
    }

    // Before a full attach the transport may already belong to a logical
    // session (same MAC seen on the other transport). Reuse that session's
    // player slot so the LED/logs do not use a transient index.
    internal static int ResolvePadId(
        string? identity,
        IReadOnlyDictionary<string, ControllerSession> sessions,
        int fallbackIndex)
    {
        if (identity != null && sessions.TryGetValue(identity, out var session))
        {
            return session.PadId;
        }

        return fallbackIndex;
    }

    // Close a transport's HID handle without shutting the controller down (it
    // may still be connected on the other transport) and without the disconnect
    // bookkeeping. Drop first so Detach skips Shutdown; the shared pad is kept.
    private void CloseTransport(Joycon controller)
    {
        controller.StateChanged -= OnControllerStateChanged;
        controller.Detach(keepVirtualPad: true, shutdown: false);
    }

    private class DeviceNotification
    {
        public enum Type
        {
            Unknown,
            Connected,
            Disconnected,
            ForceDisconnected,
            Errored,
            VirtualControllerErrored
        }

        public readonly Type Notification;
        public readonly object Data;

        public DeviceNotification(Type notification, object data) // data must be immutable
        {
            Notification = notification;
            Data = data;
        }
    }

    public JoyconManager(ILogger? logger, MainForm form)
    {
        _logger = logger;
        _form = form;

        _channelDeviceNotifications = Channel.CreateUnbounded<DeviceNotification>(
            new UnboundedChannelOptions
            {
                SingleWriter = false,
                SingleReader = true,
                AllowSynchronousContinuations = false
            }
        );
    }

    public bool Start()
    {
        if (Running)
        {
            return true;
        }

        try
        {
            HIDApi.Manager.Init();

            HIDApi.Manager.DeviceNotificationReceived += OnDeviceNotification;
            HIDApi.Manager.StartDeviceNotifications();
        }
        catch (BadImageFormatException e)
        {
            _logger?.Log("Invalid hidapi.dll. (32 bits VS 64 bits)", e);
            return false;
        }
        catch (HIDApiInitFailedException e)
        {
            _logger?.Log("Could not initialize hidapi.", e);
            return false;
        }
        catch (HIDApiCallbackFailedException e)
        {
            _logger?.Log("Could not register hidapi callback.", e);
            HIDApi.Manager.Exit();
            return false;
        }

        _ctsDevicesNotifications = new CancellationTokenSource();
        _devicesNotificationTask = Task.Run(
            async () =>
            {
                try
                {
                    await ThreadBoundary.SafeRunAsync(
                        () => ProcessDevicesNotifications(_ctsDevicesNotifications.Token),
                        _logger,
                        "Task devices notification error."
                    );
                    _logger?.Log("Task devices notification finished.", LogLevel.Debug);
                }
                catch (OperationCanceledException) when (_ctsDevicesNotifications.IsCancellationRequested)
                {
                    _logger?.Log("Task devices notification canceled.", LogLevel.Debug);
                }
            }
        );
        _logger?.Log("Task devices notification started.", LogLevel.Debug);

        Running = true;
        return true;
    }

    private void OnDeviceNotification(object? sender, HIDApi.DeviceNotificationEventArgs e)
    {
        var notification = DeviceNotification.Type.Unknown;
        switch (e.DeviceEvent)
        {
            case HotplugEvent.DeviceArrived:
                notification = DeviceNotification.Type.Connected;
                break;
            case HotplugEvent.DeviceLeft:
                notification = DeviceNotification.Type.Disconnected;
                break;
        }

        var job = new DeviceNotification(notification, e.DeviceInfo);

        // Unbounded channel: TryWrite always succeeds.
        _channelDeviceNotifications.Writer.TryWrite(job);
    }

    private async Task ProcessDevicesNotifications(CancellationToken token)
    {
        await NotificationLoop.ProcessAsync(
            _channelDeviceNotifications.Reader,
            HandleDeviceNotification,
            _logger,
            token
        );
    }

    private void HandleDeviceNotification(DeviceNotification job)
    {
        switch (job.Notification)
        {
            case DeviceNotification.Type.Connected:
            {
                var deviceInfos = (DeviceInfo)job.Data;
                OnDeviceConnected(deviceInfos);
                break;
            }
            case DeviceNotification.Type.Disconnected:
            {
                var deviceInfos = (DeviceInfo)job.Data;
                OnDeviceDisconnected(deviceInfos);
                break;
            }
            case DeviceNotification.Type.ForceDisconnected:
            {
                var deviceIdentifier = (ControllerIdentifier)job.Data;
                OnDeviceDisconnected(deviceIdentifier);
                break;
            }
            case DeviceNotification.Type.Errored:
            {
                var deviceIdentifier = (ControllerIdentifier)job.Data;
                OnDeviceErrored(deviceIdentifier);
                break;
            }
            case DeviceNotification.Type.VirtualControllerErrored:
            {
                var deviceIdentifier = (ControllerIdentifier)job.Data;
                OnVirtualControllerErrored(deviceIdentifier);
                break;
            }
        }
    }

    private void OnDeviceConnected(DeviceInfo info)
    {
        if (GetControllerByPath(info.Path) != null)
        {
            return;
        }

        // Don't need to put NES or Famicom here because they are the same as the right Joycon
        bool validController = info is
        {
            VendorId: VendorId,
            ProductId: ProductL or ProductR or ProductPro or ProductSNES or ProductN64
        };

        _3rdPartyControllers.SController? thirdParty = null;

        // Check if it's a custom controller
        foreach (var currentThirdparty in Program.ThirdpartyCons)
        {
            if (info.VendorId == currentThirdparty.VendorId &&
                info.ProductId == currentThirdparty.ProductId &&
                info.SerialNumber == currentThirdparty.SerialNumber &&
                info.ManufacturerString == currentThirdparty.Manufacturer &&
                info.ProductString == currentThirdparty.Product)
            {
                validController = true;
                thirdParty = currentThirdparty;
                break;
            }
        }

        if (!validController)
        {
            return;
        }

        Joycon.ControllerType type;

        if (thirdParty == null)
        {
            switch (info.ProductId)
            {
                case ProductL:
                    type = Joycon.ControllerType.JoyconLeft;
                    break;
                case ProductR:
                    type = Joycon.ControllerType.JoyconRight;
                    break;
                case ProductPro:
                    type = Joycon.ControllerType.Pro;
                    break;
                case ProductSNES:
                    type = Joycon.ControllerType.SNES;
                    break;
                case ProductN64:
                    type = Joycon.ControllerType.N64;
                    break;
                default:
                    _logger?.Log($"Invalid product ID: {info.ProductId}.", LogLevel.Error);
                    return;
            }
        }
        else
        {
            if (!Enum.IsDefined(typeof(Joycon.ControllerType), thirdParty.Type))
            {
                _logger?.Log($"Invalid third-party controller type: {thirdParty.Type}.", LogLevel.Error);
                return;
            }

            type = (Joycon.ControllerType)thirdParty.Type;
        }

        var isUSB = info.BusType == BusType.USB;

        OnDeviceConnected(info.Path, info.SerialNumber, type, isUSB, thirdParty != null);
    }

    private void OnDeviceConnected(string path, string serial, Joycon.ControllerType type, bool isUSB, bool isThirdparty, bool reconnect = false)
    {
        if (_attachFailures.TryGetValue(path, out var failure) &&
            failure.Failures >= MaxAttachFailures &&
            Stopwatch.GetElapsedTime(failure.LastFailure) < AttachFailureWindow)
        {
            _logger?.Log(
                $"[{Joycon.GetControllerName(type)}] Too many attach attempts, waiting before trying again " +
                $"(another program may be using the controller).",
                LogLevel.Warning);
            return;
        }

        var device = HIDApi.Device.OpenPath(path);
        if (!device.IsValid)
        {
            // don't show an error message when the controller was dropped without hidapi callback notification (after standby for example)
            if (!reconnect)
            {
                _logger?.Log($"Unable to open device: {HIDApi.Manager.GetError()}.", LogLevel.Error);
            }

            return;
        }

        // Non-Joycon Bluetooth: the MAC is available from the serial without any
        // subcommand. If this physical controller is already active on the other
        // transport (USB), register it as the dormant transport instead of doing
        // a full attach — the calibration is per-controller and the SPI read
        // fails while USB owns the controller (and a full attach here would also
        // mint a phantom extra player slot).
        if (!isUSB && type is not (Joycon.ControllerType.JoyconLeft or Joycon.ControllerType.JoyconRight))
        {
            var btIdentity = BtIdentity(serial);
            if (btIdentity != null && _sessions.TryGetValue(btIdentity, out var existing) && existing.Active != null)
            {
                // Hide the raw BT device from Windows/Steam while USB is active.
                Program.AddDeviceToBlocklist(device);

                var dormant = new Joycon(
                    _logger,
                    _form,
                    device,
                    path,
                    serial,
                    isUSB,
                    existing.Active.PadId,
                    type,
                    isThirdparty
                );
                dormant.Controller = existing;
                existing.Bt = dormant;

                // Close the handle now; the path/serial are kept for the
                // fallback reopen when the active transport leaves.
                device.Dispose();
                return;
            }
        }

        var index = GetControllerIndex(type);
        var name = Joycon.GetControllerName(type);

        // Add controller to block-list for HidHide
        Program.AddDeviceToBlocklist(device);

        var controller = new Joycon(
            _logger,
            _form,
            device,
            path,
            serial,
            isUSB,
            index,
            type,
            isThirdparty
        );
        controller.StateChanged += OnControllerStateChanged;

        ControllerSession? session = null;
        string? identity = null;
        bool reusedSession = false;
        bool registeredSession = false;

        // Identify first (USB handshake + MAC), resolve the logical session and
        // its PadId, then finish the attach (report mode, calibration, LED).
        // This keeps the secondary transport from logging/LED-ing a wrong slot.
        try
        {
            controller.Identify();

            if (!controller.IsJoycon)
            {
                identity = IdentityOf(controller);

                if (identity != null && _sessions.TryGetValue(identity, out var existing))
                {
                    session = existing;
                    reusedSession = true;
                    controller.Controller = session;
                }
                else
                {
                    session = controller.Controller;
                    if (identity != null)
                    {
                        _sessions[identity] = session;
                        registeredSession = true;
                    }
                }

                controller.PadId = ResolvePadId(identity, _sessions, index);
            }

            controller.FinishAttach();
        }
        catch (Exception e)
        {
            if (registeredSession && identity != null)
            {
                _sessions.Remove(identity);
            }

            _logger?.Log($"[P{controller.PadId + 1}] Could not connect.", e);
            _attachFailures[path] = (failure.Failures + 1, Stopwatch.GetTimestamp());
            return;
        }

        _attachFailures.Remove(path);
        _logger?.Log($"[P{controller.PadId + 1}] {name} connected.");

        // Logical session by MAC: one ControllerSession per physical controller,
        // shared across its USB and Bluetooth transports (ADR-004). Joycons keep
        // the legacy flow (pairing).
        var isActive = true;
        if (!controller.IsJoycon)
        {
            if (session == null)
            {
                return;
            }

            controller.Controller = session;
            if (reusedSession)
            {
                controller.RequestSetLEDByPadID();
            }

            if (controller.IsUSB)
            {
                session.Usb = controller;
            }
            else
            {
                session.Bt = controller;
            }

            // Active transport: USB preferred over Bluetooth.
            var previous = session.Active;
            if (previous == null)
            {
                session.Active = controller;
            }
            else if (!ReferenceEquals(previous, controller) && (controller.IsUSB || !previous.IsUSB))
            {
                previous.UnsubscribeFeedback();
                CloseTransport(previous);
                Controllers.Remove(previous);
                _form.RemoveController(previous);
                _logger?.Log(
                    $"[P{previous.PadId + 1}] {previous.GetControllerName()} switched transport.",
                    LogLevel.Info);
                session.Active = controller;
            }
            else
            {
                // The other transport stays active: close this one but keep its
                // identity/path so it can be re-opened when the active drops.
                isActive = false;
                CloseTransport(controller);
            }

            if (isActive)
            {
                controller.SubscribeFeedback();
            }
        }

        if (isActive)
        {
            Controllers.Add(controller);
            _form.AddController(controller);

            // attempt to auto join-up joycons on connection
            var doNotRejoin = controller.Config.DoNotRejoin;
            if (doNotRejoin != Joycon.Orientation.Horizontal)
            {
                bool joinSelf = doNotRejoin != Joycon.Orientation.None;
                if (JoinJoycon(controller, joinSelf))
                {
                    _form.JoinJoycon(controller, controller.Other!);
                }
            }

            controller.SetCalibration(_form.Config.AllowCalibration);

            if (Joycon.CanEnableOutput(controller))
            {
                try
                {
                    controller.ConnectViGEm();
                }
                catch (Exception e)
                {
                    _logger?.Log("Could not connect the virtual controller. Retrying...", e);

                    ReconnectVirtualControllerDelayed(controller);
                }
            }

            controller.Begin();
        }
    }

    private void OnDeviceDisconnected(DeviceInfo info)
    {
        var controller = GetControllerByPath(info.Path);
        if (controller == null)
        {
            return;
        }

        // Mark the transport dropped: the StateChanged(Dropped) event drives the
        // teardown (DisconnectController → ForceDisconnected → OnDeviceDisconnected),
        // so the manager reacts to the event instead of detaching imperatively.
        controller.Drop();
    }

    private void OnDeviceDisconnected(Joycon? controller)
    {
        if (controller == null)
        {
            return;
        }

        ControllerStatus oldState = controller.State;
        controller.StateChanged -= OnControllerStateChanged;

        ControllerSession? session = null;
        Joycon? fallback = null;

        // Non-Joycon: logical session (ADR-004). The virtual pad belongs to the
        // session, so Detach must not unplug it; switch to the other transport.
        if (!controller.IsJoycon)
        {
            var identity = IdentityOf(controller);
            if (identity != null)
            {
                _sessions.TryGetValue(identity, out session);
            }

            if (session != null)
            {
                if (ReferenceEquals(session.Usb, controller)) session.Usb = null;
                if (ReferenceEquals(session.Bt, controller)) session.Bt = null;

                if (ReferenceEquals(session.Active, controller))
                {
                    controller.UnsubscribeFeedback();
                    session.Active = null;
                    fallback = session.Bt ?? session.Usb; // remaining transport, if any
                }
            }
        }

        controller.Detach(keepVirtualPad: session != null);

        var otherController = controller.Other;

        if (otherController != null && otherController != controller)
        {
            otherController.Other = null; // The other of the other is the joycon itself
            otherController.RequestSetLEDByPadID();

            try
            {
                otherController.ConnectViGEm();
            }
            catch (Exception e)
            {
                _logger?.Log("Could not connect the virtual controller for the unjoined joycon. Retrying...", e);

                ReconnectVirtualControllerDelayed(otherController);
            }
        }

        if (Controllers.Remove(controller) &&
            oldState > ControllerStatus.AttachError)
        {
            _form.RemoveController(controller);
        }

        var name = controller.GetControllerName();
        _logger?.Log($"[P{controller.PadId + 1}] {name} disconnected.");

        if (fallback != null)
        {
            // React to the transport-left event by re-opening the other
            // transport (Bluetooth usually stays connected while the USB cable
            // is in). Opening its HID device is what makes the controller
            // re-enumerate and answer again after the USB→BT switch.
            _logger?.Log(
                $"[P{fallback.PadId + 1}] {fallback.GetControllerName()} switched to the other transport.",
                LogLevel.Info);
            OnDeviceConnected(fallback.Path, fallback.SerialNumber, fallback.Type, fallback.IsUSB, fallback.IsThirdParty);
        }
        else if (session != null && session.Active == null)
        {
            session.OutXbox.UpdateInput(default);
            session.OutDs4.UpdateInput(OutputControllerDualShock4InputState.Neutral);
        }
    }

    private void OnDeviceDisconnected(ControllerIdentifier deviceIdentifier)
    {
        Joycon? controller = GetControllerByPath(deviceIdentifier.Path);
        if (controller == null ||
            controller.TimestampCreation != deviceIdentifier.TimestampCreation)
        {
            return;
        }

        if (controller.IsDeviceReady)
        {
            // device not dropped anymore (after a reset or a reconnection from the system)
            return;
        }

        OnDeviceDisconnected(controller);
    }

    private void OnDeviceErrored(ControllerIdentifier deviceIdentifier)
    {
        Joycon? controller = GetControllerByPath(deviceIdentifier.Path);
        if (controller == null ||
            controller.TimestampCreation != deviceIdentifier.TimestampCreation)
        {
            return;
        }

        if (controller.IsDeviceReady)
        {
            // device not in error anymore (after a reset or a reconnection from the system)
            return;
        }

        OnDeviceDisconnected(controller);
        OnDeviceConnected(controller.Path, controller.SerialNumber, controller.Type, controller.IsUSB, controller.IsThirdParty, true);
    }

    private void OnVirtualControllerErrored(ControllerIdentifier deviceIdentifier)
    {
        Joycon? controller = GetControllerByPath(deviceIdentifier.Path);
        if (controller == null ||
            controller.TimestampCreation != deviceIdentifier.TimestampCreation)
        {
            return;
        }

        if (!controller.IsDeviceReady ||
            (controller.IsJoined && !controller.IsLeft) ||
            controller.IsViGEmSetup())
        {
            return;
        }

        try
        {
            controller.ConnectViGEm();
            _logger?.Log($"[P{controller.PadId + 1}] Virtual controller reconnected.");
        }
        catch (Exception e)
        {
            _logger?.Log($"[P{controller.PadId + 1}] Could not reconnect the virtual controller. Retrying...", e);

            ReconnectVirtualControllerDelayed(controller);
        }
    }

    private void ReconnectVirtualControllerDelayed(Joycon controller, int delayMs = 2000)
    {
        Task.Delay(delayMs).ContinueWith(_ => ReconnectVirtualController(controller));
    }

    private void ReconnectVirtualController(Joycon controller)
    {
        var identifier = new ControllerIdentifier(controller);
        var notification = new DeviceNotification(DeviceNotification.Type.VirtualControllerErrored, identifier);
        _channelDeviceNotifications.Writer.TryWrite(notification);
    }

    private void OnControllerStateChanged(object? sender, Joycon.StateChangedEventArgs e)
    {
        if (sender is not Joycon controller ||
            _ctsDevicesNotifications is not { IsCancellationRequested: false })
        {
            return;
        }

        switch (e.State)
        {
            case ControllerStatus.AttachError:
            case ControllerStatus.Errored:
                ReconnectControllerDelayed(controller);
                break;
            case ControllerStatus.Dropped:
                DisconnectController(controller);
                break;
        }
    }

    private void ReconnectControllerDelayed(Joycon controller, int delayMs = 2000)
    {
        Task.Delay(delayMs).ContinueWith(_ => ReconnectController(controller));
    }

    private void ReconnectController(Joycon controller)
    {
        var identifier = new ControllerIdentifier(controller);
        var notification = new DeviceNotification(DeviceNotification.Type.Errored, identifier);
        _channelDeviceNotifications.Writer.TryWrite(notification);
    }

    private void DisconnectController(Joycon controller)
    {
        var identifier = new ControllerIdentifier(controller);
        var notification = new DeviceNotification(DeviceNotification.Type.ForceDisconnected, identifier);
        _channelDeviceNotifications.Writer.TryWrite(notification);
    }

    private int GetControllerIndex(Joycon.ControllerType type)
    {
        const int NbControllersMax = 8;
        var controllers = Controllers.OrderBy(c => c.PadId);

        // Get the ID next to a matching joycon that is not joined if possible
        if (type == Joycon.ControllerType.JoyconLeft)
        {
            var rightJoycons = controllers.Where(c => c.Type == Joycon.ControllerType.JoyconRight && !c.IsJoined);
            foreach (var joycon in rightJoycons)
            {
                if (joycon.PadId < 1)
                {
                    continue;
                }

                if (joycon.PadId > NbControllersMax - 1)
                {
                    break;
                }

                var isIdTaken = controllers.Any(c => c.PadId == joycon.PadId - 1);
                if (!isIdTaken)
                {
                    return joycon.PadId - 1;
                }
            }
        }
        else if (type == Joycon.ControllerType.JoyconRight)
        {
            var leftJoycons = controllers.Where(c => c.Type == Joycon.ControllerType.JoyconLeft && !c.IsJoined);
            foreach (var joycon in leftJoycons)
            {
                if (joycon.PadId >= NbControllersMax - 1)
                {
                    break;
                }

                var isIdTaken = controllers.Any(c => c.PadId == joycon.PadId + 1);
                if (!isIdTaken)
                {
                    return joycon.PadId + 1;
                }
            }
        }

        int freeId = 0;
        int firstFreeId = -1;

        while (true)
        {
            var isIdTaken = controllers.Any(c => c.PadId == freeId);

            // Free ID found, force joycons left/right to be next to each others in the same order if possible
            if (!isIdTaken)
            {
                if (firstFreeId == -1)
                {
                    firstFreeId = freeId;
                }

                var isValid = true;
                var prevController = controllers.FirstOrDefault(c => c.PadId == freeId - 1);
                var nextController = controllers.FirstOrDefault(c => c.PadId == freeId + 1);

                if (type == Joycon.ControllerType.JoyconLeft)
                {
                    if (// Permit filling after a disconnect when using many controllers in the case : Left Joycon - empty - Right Joycon
                        (prevController != null && prevController.Type == Joycon.ControllerType.JoyconLeft &&
                         (nextController == null || nextController.Type != Joycon.ControllerType.JoyconRight || nextController.IsJoined)) ||
                        (nextController != null && (nextController.Type != Joycon.ControllerType.JoyconRight || nextController.IsJoined)))
                    {
                        isValid = false;
                    }
                }
                else if (type == Joycon.ControllerType.JoyconRight)
                {
                    if (freeId < 1 ||
                        // Permit filling after a disconnect when using many controllers in the case : Left Joycon - empty - Right Joycon
                        (nextController != null && nextController.Type == Joycon.ControllerType.JoyconRight &&
                         (prevController == null || prevController.Type != Joycon.ControllerType.JoyconLeft || prevController.IsJoined)) ||
                        (prevController != null && (prevController.Type != Joycon.ControllerType.JoyconLeft || prevController.IsJoined)))
                    {
                        isValid = false;
                    }
                }
                else
                {
                    if ((prevController != null && prevController.Type == Joycon.ControllerType.JoyconLeft && !prevController.IsJoined) ||
                        (nextController != null && nextController.Type == Joycon.ControllerType.JoyconRight && !nextController.IsJoined))
                    {
                        isValid = false;
                    }
                }

                if (isValid)
                {
                    return freeId;
                }

                // Fill a free spot even if it doesn't meet the rule of having a left and right joycon next to each others
                if (freeId >= NbControllersMax && firstFreeId != -1 && firstFreeId < NbControllersMax)
                {
                    return firstFreeId;
                }
            }

            ++freeId;
        }
    }

    private Joycon? GetControllerByPath(string path)
    {
        foreach (var controller in Controllers)
        {
            if (controller.Path == path)
            {
                return controller;
            }
        }

        return null;
    }

    public async Task Stop()
    {
        if (!Running)
        {
            return;
        }

        Running = false;

        try
        {
            _ctsDevicesNotifications.Cancel();

            try
            {
                HIDApi.Manager.StopDeviceNotifications();
            }
            catch (HIDApiCallbackFailedException e)
            {
                _logger?.Log("Could not deregister the device notifications callback.", e);
            }

            await _devicesNotificationTask;

            foreach (var controller in Controllers)
            {
                controller.StateChanged -= OnControllerStateChanged;

                if (controller.Config.AutoPowerOff)
                {
                    controller.RequestShutdown("app closing");
                }
            }

            Stopwatch timeSincePowerOff = Stopwatch.StartNew();
            int timeoutPowerOff = 1800; // a bit of extra time to have 3 attempts

            foreach (var controller in Controllers)
            {
                if (controller.Config.AutoPowerOff)
                {
                    controller.WaitShutdown(timeoutPowerOff);

                    timeoutPowerOff -= (int)timeSincePowerOff.ElapsedMilliseconds;
                    if (timeoutPowerOff < 0)
                    {
                        timeoutPowerOff = 0;
                    }
                }
            }
        }
        finally
        {
            // Cleanup must run even if a handler threw above: otherwise HIDHide
            // could stay enabled and controllers blocked.
            foreach (var controller in Controllers)
            {
                try
                {
                    controller.StateChanged -= OnControllerStateChanged;
                    controller.Detach();
                }
                catch (Exception e)
                {
                    _logger?.Log("Error detaching a controller while stopping.", e);
                }
            }

            // Sessions without a live transport are not in Controllers — close their pads.
            foreach (var session in _sessions.Values)
            {
                try
                {
                    session.OutXbox.Disconnect();
                    session.OutDs4.Disconnect();
                }
                catch (Exception e)
                {
                    _logger?.Log("Error disconnecting a virtual pad while stopping.", e);
                }
            }

            _sessions.Clear();
            _ctsDevicesNotifications.Dispose();

            try
            {
                HIDApi.Manager.Exit();
            }
            catch (Exception e)
            {
                _logger?.Log("Error shutting down hidapi.", e);
            }
        }
    }

    private static bool TryJoinJoycon(Joycon controller, Joycon otherController)
    {
        if (!ControllerPairing.CanJoin(
                controller.IsLeft,
                otherController.IsJoycon,
                otherController.IsLeft,
                otherController.Other != null,
                controller == otherController,
                otherController.State))
        {
            return false;
        }

        controller.Other = otherController;
        otherController.Other = controller;

        controller.RequestSetLEDByPadID();
        otherController.RequestSetLEDByPadID();

        var rightController = controller.IsLeft ? otherController : controller;
        rightController.DisconnectViGEm();

        return true;
    }

    public bool JoinJoycon(Joycon controller, bool joinSelf = false)
    {
        if (!controller.IsJoycon)
        {
            return false;
        }

        lock (_joinOrSplitJoyconLock)
        {
            if (controller.Other != null)
            {
                return false;
            }

            if (joinSelf)
            {
                // hacky; implement check in Joycon.cs to account for this
                controller.Other = controller;

                return true;
            }

            // Join joycon with one next to it if possible
            {
                var otherPadId = controller.IsLeft ? controller.PadId + 1 : controller.PadId - 1;
                var otherController = Controllers.FirstOrDefault(c => c.PadId == otherPadId);

                if (otherController != null)
                {
                    if (TryJoinJoycon(controller, otherController))
                    {
                        return true;
                    }
                }
            }

            foreach (var otherController in Controllers.OrderBy(c => c.PadId))
            {
                if (!TryJoinJoycon(controller, otherController))
                {
                    continue;
                }

                return true;
            }
        }

        return false;
    }

    public bool SplitJoycon(Joycon controller, bool keep = true)
    {
        if (!controller.IsJoycon)
        {
            return false;
        }

        lock (_joinOrSplitJoyconLock)
        {
            var otherController = controller.Other;

            if (otherController == null)
            {
                return false;
            }

            // Reenable vigem for the joined controller
            try
            {
                if (keep)
                {
                    controller.ConnectViGEm();
                }
                otherController.ConnectViGEm();
            }
            catch (Exception e)
            {
                _logger?.Log("Could not connect the virtual controller for the split joycon. Retrying...", e);

                if (keep && !controller.IsViGEmSetup())
                {
                    ReconnectVirtualControllerDelayed(controller);
                }

                if (controller != otherController &&
                    !otherController.IsViGEmSetup())
                {
                    ReconnectVirtualControllerDelayed(otherController);
                }
            }

            controller.Other = null;
            otherController.Other = null;

            controller.RequestSetLEDByPadID();
            otherController.RequestSetLEDByPadID();
        }

        return true;
    }

    public bool JoinOrSplitJoycon(Joycon controller)
    {
        bool change = false;

        lock (_joinOrSplitJoyconLock)
        {
            if (controller.Other == null)
            {
                int nbJoycons = Controllers.Count(j => j.IsJoycon);

                // when we want to have a single joycon in vertical mode
                bool joinSelf = nbJoycons == 1 || controller.Config.DoNotRejoin != Joycon.Orientation.None;

                if (JoinJoycon(controller, joinSelf))
                {
                    _form.JoinJoycon(controller, controller.Other!);
                    change = true;
                }
            }
            else
            {
                Joycon other = controller.Other;

                if (SplitJoycon(controller))
                {
                    _form.SplitJoycon(controller, other);
                    change = true;
                }
            }
        }

        return change;
    }

    public void ChangeControllerSettings(
        bool forceActiveGyro = false,
        bool toggleSwapAB = false,
        bool toggleSwapXY = false)
    {
        if (forceActiveGyro || toggleSwapAB || toggleSwapXY)
        {
            foreach (var controller in Controllers)
            {
                controller.ActiveGyro |= forceActiveGyro;
                controller.Config.SwapAB ^= toggleSwapAB;
                controller.Config.SwapXY ^= toggleSwapXY;
            }
        }
    }

    public void DisableAllGyroscopes()
    {
        foreach (var controller in Controllers)
        {
            controller.ActiveGyro = false;
        }
    }

    public void ApplyAllConfigs(bool showErrors = true)
    {
        foreach (var controller in Controllers)
        {
            controller.ApplyConfig(showErrors);
            showErrors = false; // only show parsing errors once
        }

        // Sessions whose controller is not connected still own a plugged pad:
        // a disabled output must not stay plugged.
        if (_sessions.Count > 0)
        {
            var config = new ControllerConfig(_logger);
            config.Update();

            foreach (var session in _sessions.Values)
            {
                if (!config.ShowAsXInput)
                {
                    session.OutXbox.Disconnect();
                }

                if (!config.ShowAsDs4)
                {
                    session.OutDs4.Disconnect();
                }
            }
        }
    }
}
