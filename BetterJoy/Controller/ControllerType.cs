namespace BetterJoy.Controller;

/// <summary>
/// Supported controller hardware types. Moved out of <see cref="Joycon"/> to the
/// domain (ADR-006, slice 5).
/// </summary>
public enum ControllerType : byte
{
    Pro = 0x01,
    JoyconLeft = 0x02,
    JoyconRight = 0x03,
    SNES = 0x04,
    N64 = 0x05,
    NES = 0x06,
    FamicomI = 0x07,
    FamicomII = 0x08,
}
