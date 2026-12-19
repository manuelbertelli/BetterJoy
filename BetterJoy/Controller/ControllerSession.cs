using BetterJoy.Controller.Mapping;
using BetterJoy.Network;

namespace BetterJoy.Controller;

// Logical controller: one physical controller identified by its MAC, regardless
// of how many transports (USB/Bluetooth) it is connected over. Owns the virtual
// pad, the player slot and the active transport (ADR-004).
public class ControllerSession
{
    public MacAddress MacAddress { get; set; } = new();
    public int PadId { get; set; }
    public OutputControllerXbox360 OutXbox { get; set; } = new();
    public OutputControllerDualShock4 OutDs4 { get; set; } = new();

    public Joycon? Usb { get; set; }
    public Joycon? Bt { get; set; }

    // The transport whose reports currently drive the virtual pad; null when no
    // transport is connected.
    public Joycon? Active { get; set; }
}
