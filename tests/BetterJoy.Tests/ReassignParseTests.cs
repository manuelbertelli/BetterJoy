using BetterJoy.Forms;
using Xunit;

namespace BetterJoy.Tests;

public class ReassignParseTests
{
    [Fact]
    public void Parse_UnknownValue_ReturnsDefault()
    {
        Assert.Null(Record.Exception(() => Reassign.ParseDisplayName("home")));
        Assert.Null(Reassign.ParseDisplayName("home"));
        Assert.Null(Reassign.ParseDisplayName("key_notanumber"));
        Assert.Null(Reassign.ParseDisplayName("mse_notanumber"));
        Assert.Null(Reassign.ParseDisplayName("0"));
    }
}
