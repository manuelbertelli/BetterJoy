using System;

namespace BetterJoy.Controller.Mapping;

/// <summary>
/// Contract for virtual controller backends (currently ViGEmBus; VirtualPad
/// later — see docs/adr-002-driver-layer.md). Consumers rely on
/// Connect/Disconnect/IsConnected/UpdateInput semantics only, so the backend
/// can be swapped without touching the input pipeline.
/// </summary>
public interface IVirtualController<TState> where TState : struct
{
    /// <summary>Whether the virtual device is currently plugged on the bus.</summary>
    bool IsConnected();

    /// <summary>Create the virtual device on the bus.</summary>
    void Connect();

    /// <summary>Remove the virtual device from the bus.</summary>
    void Disconnect();

    /// <summary>Apply one input state; no-op when unchanged or disconnected.</summary>
    bool UpdateInput(TState newState);
}
