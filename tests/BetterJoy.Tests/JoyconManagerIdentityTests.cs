using BetterJoy.Controller;
using System.Collections.Generic;
using Xunit;

namespace BetterJoy.Tests;

public class JoyconManagerIdentityTests
{
    [Fact]
    public void BtIdentity_ParsesSerial_ToCanonicalMac()
    {
        Assert.Equal("001122334455", JoyconManager.BtIdentity("554433221100"));
        Assert.Null(JoyconManager.BtIdentity("zzzzzzzzzzzz"));
        Assert.Null(JoyconManager.BtIdentity("123"));
        Assert.Null(JoyconManager.BtIdentity("000000000000"));
    }

    [Fact]
    public void ResolvePadId_ExistingSession_ReturnsSessionPadId()
    {
        var sessions = new Dictionary<string, ControllerSession>
        {
            ["001122334455"] = new ControllerSession { PadId = 5 },
        };

        Assert.Equal(5, JoyconManager.ResolvePadId("001122334455", sessions, fallbackIndex: 1));
        Assert.Equal(1, JoyconManager.ResolvePadId("aabbccddeeff", sessions, fallbackIndex: 1));
        Assert.Equal(1, JoyconManager.ResolvePadId(null, sessions, fallbackIndex: 1));
    }
}
