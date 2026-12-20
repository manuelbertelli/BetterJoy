using BetterJoy.Controller;
using Xunit;

namespace BetterJoy.Tests;

public class OutputEnablePredicateTests
{
    [Fact]
    public void CanEnableOutput_JoinedRight_ReturnsFalse()
    {
        Assert.False(Joycon.CanEnableOutput(isJoined: true, isLeft: false));
        Assert.True(Joycon.CanEnableOutput(isJoined: true, isLeft: true));
        Assert.True(Joycon.CanEnableOutput(isJoined: false, isLeft: false));
        Assert.True(Joycon.CanEnableOutput(isJoined: false, isLeft: true));
    }
}
