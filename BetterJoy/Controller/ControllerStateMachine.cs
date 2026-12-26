namespace BetterJoy.Controller;

/// <summary>
/// Lifecycle status of a controller transport (ADR-006). Moved out of
/// <see cref="Joycon"/> so the state machine is a pure domain concern.
/// </summary>
public enum ControllerStatus : uint
{
    NotAttached,
    AttachError,
    Errored,
    Dropped,
    Attached,
    MotionDataOk
}

/// <summary>
/// Pure controller lifecycle state (ADR-006): owns the current status and its
/// derived flags. It fires no event — the adapter (<see cref="Joycon"/>) keeps
/// the <c>StateChanged</c> event so its sender stays the Joycon instance.
/// </summary>
public sealed class ControllerStateMachine
{
    public ControllerStatus Current { get; private set; }

    public bool IsDeviceReady => Current > ControllerStatus.Dropped;

    public bool IsDeviceError => !IsDeviceReady && Current != ControllerStatus.NotAttached;

    /// <summary>Move to <paramref name="next"/>; returns false (and does nothing) when unchanged.</summary>
    public bool TryTransition(ControllerStatus next)
    {
        if (Current == next)
        {
            return false;
        }

        Current = next;

        return true;
    }
}
