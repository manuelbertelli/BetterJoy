namespace BetterJoy.Controller;

/// <summary>
/// Physical Switch controller buttons, indexed by the 20-slot button state array.
/// Moved out of <see cref="Joycon"/> to the domain (ADR-006, slice 5) so the
/// decoder/mapper do not depend on the Joycon class.
/// </summary>
public enum ControllerButton
{
    DpadDown = 0,
    DpadRight = 1,
    DpadLeft = 2,
    DpadUp = 3,
    SL = 4,
    SR = 5,
    Minus = 6,
    Home = 7,
    Plus = 8,
    Capture = 9,
    Stick = 10,
    Shoulder1 = 11,
    Shoulder2 = 12,

    // For pro controller
    B = 13,
    A = 14,
    Y = 15,
    X = 16,
    Stick2 = 17,
    Shoulder21 = 18,
    Shoulder22 = 19
}
