namespace BetterJoy.Controller;

/// <summary>
/// Pure joy-con pairing rules (ADR-006): the join eligibility and output-enable
/// predicates, extracted from <c>JoyconManager.TryJoinJoycon</c> and
/// <c>Joycon.CanEnableOutput</c> so they are testable without a live controller.
/// </summary>
public static class ControllerPairing
{
    /// <summary>A joined right joy-con does not expose its own virtual pad.</summary>
    public static bool CanEnableOutput(bool isJoined, bool isLeft) => !isJoined || isLeft;

    /// <summary>
    /// Whether <paramref name="otherIsJoycon"/>'s controller can join this one.
    /// Mirrors the head of <c>JoyconManager.TryJoinJoycon</c>.
    /// </summary>
    public static bool CanJoin(
        bool controllerIsLeft,
        bool otherIsJoycon,
        bool otherIsLeft,
        bool otherJoined,
        bool sameInstance,
        ControllerStatus otherState)
    {
        return otherIsJoycon &&
               !otherJoined &&
               controllerIsLeft != otherIsLeft &&
               !sameInstance &&
               otherState >= ControllerStatus.Attached;
    }
}
