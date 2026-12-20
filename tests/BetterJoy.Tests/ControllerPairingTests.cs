using BetterJoy.Controller;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Characterization tests for the pure pairing rules (ADR-006, slice 4).
/// </summary>
public class ControllerPairingTests
{
    [Theory]
    [InlineData(true, false, false)]   // joined right: no own pad
    [InlineData(true, true, true)]     // joined left: owns the pad
    [InlineData(false, false, true)]   // unjoined right: owns the pad
    [InlineData(false, true, true)]    // unjoined left: owns the pad
    public void CanEnableOutput_MatchesRules(bool isJoined, bool isLeft, bool expected)
    {
        Assert.Equal(expected, ControllerPairing.CanEnableOutput(isJoined, isLeft));
    }

    [Fact]
    public void CanJoin_CompatiblePair_ReturnsTrue()
    {
        Assert.True(ControllerPairing.CanJoin(
            controllerIsLeft: true,
            otherIsJoycon: true,
            otherIsLeft: false,
            otherJoined: false,
            sameInstance: false,
            otherState: ControllerStatus.Attached));
    }

    [Theory]
    [InlineData(true, true, true, false, false, ControllerStatus.Attached)]  // same side
    [InlineData(true, true, false, true, false, ControllerStatus.Attached)]  // other already joined
    [InlineData(true, true, false, false, true, ControllerStatus.Attached)]  // same instance
    [InlineData(true, true, false, false, false, ControllerStatus.Dropped)]  // other not attached
    public void CanJoin_IncompatiblePair_ReturnsFalse(
        bool controllerIsLeft,
        bool otherIsJoycon,
        bool otherIsLeft,
        bool otherJoined,
        bool sameInstance,
        ControllerStatus otherState)
    {
        Assert.False(ControllerPairing.CanJoin(
            controllerIsLeft,
            otherIsJoycon,
            otherIsLeft,
            otherJoined,
            sameInstance,
            otherState));
    }

    [Fact]
    public void CanJoin_OtherNotJoycon_ReturnsFalse()
    {
        Assert.False(ControllerPairing.CanJoin(
            controllerIsLeft: true,
            otherIsJoycon: false,
            otherIsLeft: false,
            otherJoined: false,
            sameInstance: false,
            otherState: ControllerStatus.Attached));
    }
}
