using BetterJoy.Controller;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Characterization tests for the pure controller lifecycle state machine
/// (ADR-006, slice 4): status ordering and the derived readiness/error flags.
/// </summary>
public class ControllerStateMachineTests
{
    [Fact]
    public void Defaults_ToNotAttached()
    {
        var state = new ControllerStateMachine();

        Assert.Equal(ControllerStatus.NotAttached, state.Current);
    }

    [Theory]
    [InlineData(ControllerStatus.NotAttached, false)]
    [InlineData(ControllerStatus.AttachError, false)]
    [InlineData(ControllerStatus.Errored, false)]
    [InlineData(ControllerStatus.Dropped, false)]
    [InlineData(ControllerStatus.Attached, true)]
    [InlineData(ControllerStatus.MotionDataOk, true)]
    public void IsDeviceReady_MatchesOrdering(ControllerStatus status, bool expected)
    {
        var state = new ControllerStateMachine();
        state.TryTransition(status);

        Assert.Equal(expected, state.IsDeviceReady);
    }

    [Theory]
    [InlineData(ControllerStatus.NotAttached, false)]
    [InlineData(ControllerStatus.AttachError, true)]
    [InlineData(ControllerStatus.Errored, true)]
    [InlineData(ControllerStatus.Dropped, true)]
    [InlineData(ControllerStatus.Attached, false)]
    [InlineData(ControllerStatus.MotionDataOk, false)]
    public void IsDeviceError_MatchesOrdering(ControllerStatus status, bool expected)
    {
        var state = new ControllerStateMachine();
        state.TryTransition(status);

        Assert.Equal(expected, state.IsDeviceError);
    }

    [Fact]
    public void TryTransition_ChangesState_ReturnsTrue()
    {
        var state = new ControllerStateMachine();

        Assert.True(state.TryTransition(ControllerStatus.Attached));
        Assert.Equal(ControllerStatus.Attached, state.Current);
    }

    [Fact]
    public void TryTransition_SameState_ReturnsFalse()
    {
        var state = new ControllerStateMachine();
        state.TryTransition(ControllerStatus.Attached);

        Assert.False(state.TryTransition(ControllerStatus.Attached));
        Assert.Equal(ControllerStatus.Attached, state.Current);
    }
}
