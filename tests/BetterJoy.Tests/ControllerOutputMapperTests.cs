using BetterJoy.Controller;
using BetterJoy.Controller.Mapping;
using Xunit;

namespace BetterJoy.Tests;

/// <summary>
/// Characterization tests for the pure output mapper (ADR-005, slice 2). These
/// lock the button/stick/trigger translation that used to live inline in
/// <c>Joycon.MapToXbox360Input</c> / <c>MapToDualShock4Input</c>.
/// </summary>
public class ControllerOutputMapperTests
{
    private static ControllerMappingSnapshot Snapshot(
        bool isJoycon = false,
        bool isN64 = false,
        bool isLeft = true,
        bool sticksSupported = true)
    {
        return new ControllerMappingSnapshot
        {
            Buttons = new bool[ControllerReportDecoder.ButtonCount],
            Stick = Stick.Zero,
            Stick2 = Stick.Zero,
            IsJoycon = isJoycon,
            IsN64 = isN64,
            IsLeft = isLeft,
            SticksSupported = sticksSupported,
        };
    }

    private static void Press(ControllerMappingSnapshot s, ControllerButton button)
    {
        s.Buttons[(int)button] = true;
    }

    [Theory]
    [InlineData(false, false, false, false, DpadDirection.None)] // released
    [InlineData(true, false, false, false, DpadDirection.North)]
    [InlineData(false, true, false, false, DpadDirection.South)]
    [InlineData(false, false, true, false, DpadDirection.West)]
    [InlineData(false, false, false, true, DpadDirection.East)]
    [InlineData(true, true, false, false, DpadDirection.None)] // up+down conflict
    [InlineData(false, false, true, true, DpadDirection.None)] // left+right conflict
    [InlineData(true, false, true, false, DpadDirection.Northwest)]
    [InlineData(true, false, false, true, DpadDirection.Northeast)]
    [InlineData(false, true, true, false, DpadDirection.Southwest)]
    [InlineData(false, true, false, true, DpadDirection.Southeast)]
    public void GetDirection_ResolvesDirections(bool up, bool down, bool left, bool right, DpadDirection expected)
    {
        Assert.Equal(expected, ControllerOutputMapper.GetDirection(up, down, left, right));
    }

    [Fact]
    public void MapToXbox360_Pro_FaceButtons()
    {
        var s = Snapshot();
        Press(s, ControllerButton.B);
        Press(s, ControllerButton.A);
        Press(s, ControllerButton.X);
        Press(s, ControllerButton.Y);
        Press(s, ControllerButton.DpadUp);
        Press(s, ControllerButton.Minus);
        Press(s, ControllerButton.Plus);
        Press(s, ControllerButton.Home);
        Press(s, ControllerButton.Shoulder1);
        Press(s, ControllerButton.Shoulder21);
        Press(s, ControllerButton.Stick);
        Press(s, ControllerButton.Stick2);

        var output = ControllerOutputMapper.MapToXbox360(s);

        // Pro face buttons are swapped A<->B and X<->Y.
        Assert.True(output.A);
        Assert.True(output.B);
        Assert.True(output.X);
        Assert.True(output.Y);
        Assert.True(output.DpadUp);
        Assert.True(output.Back);
        Assert.True(output.Start);
        Assert.True(output.Guide);
        Assert.True(output.ShoulderLeft);
        Assert.True(output.ShoulderRight);
        Assert.True(output.ThumbStickLeft);
        Assert.True(output.ThumbStickRight);
    }

    [Fact]
    public void MapToXbox360_Pro_SticksAndTriggers()
    {
        var s = Snapshot();
        s.Stick = new Stick(1.0f, -1.0f);
        s.Stick2 = new Stick(0.25f, -0.5f);
        Press(s, ControllerButton.Shoulder2);
        Press(s, ControllerButton.Shoulder22);

        var output = ControllerOutputMapper.MapToXbox360(s);

        Assert.Equal((short)32767, output.AxisLeftX);
        Assert.Equal((short)-32768, output.AxisLeftY);
        Assert.Equal((short)8192, output.AxisRightX);
        Assert.Equal((short)-16384, output.AxisRightY);

        // Without gyro sliders, the triggers are full-range when the shoulder is held.
        Assert.Equal((byte)255, output.TriggerLeft);
        Assert.Equal((byte)255, output.TriggerRight);
    }

    [Fact]
    public void MapToXbox360_Pro_GyroAnalogSliders()
    {
        var s = Snapshot();
        s.GyroAnalogSliders = true;
        s.SliderLeft = 100;
        s.SliderRight = 200;
        Press(s, ControllerButton.Shoulder2);
        Press(s, ControllerButton.Shoulder22);

        var output = ControllerOutputMapper.MapToXbox360(s);

        Assert.Equal((byte)100, output.TriggerLeft);
        Assert.Equal((byte)200, output.TriggerRight);
    }

    [Fact]
    public void MapToXbox360_Pro_SwapABXY()
    {
        var s = Snapshot();
        s.SwapAB = true;
        s.SwapXY = true;
        Press(s, ControllerButton.B); // A in the virtual pad before swap
        Press(s, ControllerButton.X); // Y before swap

        var output = ControllerOutputMapper.MapToXbox360(s);

        // B -> A (swapAB moves it to B), X -> Y (swapXY moves it to X).
        Assert.False(output.A);
        Assert.True(output.B);
        Assert.True(output.X);
        Assert.False(output.Y);
    }

    [Fact]
    public void MapToXbox360_SingleJoyconHorizontal_Left()
    {
        var s = Snapshot(isJoycon: true, isLeft: true);
        Press(s, ControllerButton.DpadLeft);  // A
        Press(s, ControllerButton.DpadDown);  // B
        Press(s, ControllerButton.SL);        // shoulder left
        Press(s, ControllerButton.Stick);     // thumb left

        var output = ControllerOutputMapper.MapToXbox360(s);

        Assert.True(output.A);
        Assert.True(output.B);
        Assert.True(output.ShoulderLeft);
        Assert.True(output.ThumbStickLeft);
        Assert.False(output.Y);
        Assert.False(output.X);
    }

    [Fact]
    public void MapToXbox360_JoinedJoycon_LeftMain()
    {
        var s = Snapshot(isJoycon: true, isLeft: true);
        s.Joined = true;
        Press(s, ControllerButton.B);          // A (left main)
        Press(s, ControllerButton.Shoulder1);  // shoulder left
        Press(s, ControllerButton.Stick);      // thumb left

        var output = ControllerOutputMapper.MapToXbox360(s);

        Assert.True(output.A);
        Assert.True(output.ShoulderLeft);
        Assert.True(output.ThumbStickLeft);
    }

    [Fact]
    public void MapToDualShock4_Pro_FaceButtonsAndNeutralSticks()
    {
        var s = Snapshot();
        Press(s, ControllerButton.B);
        Press(s, ControllerButton.A);
        Press(s, ControllerButton.Y);
        Press(s, ControllerButton.X);
        Press(s, ControllerButton.DpadRight);
        Press(s, ControllerButton.Minus);
        Press(s, ControllerButton.Capture);
        Press(s, ControllerButton.Plus);
        Press(s, ControllerButton.Home);
        Press(s, ControllerButton.Shoulder1);
        Press(s, ControllerButton.Shoulder21);
        Press(s, ControllerButton.Stick);
        Press(s, ControllerButton.Stick2);

        var output = ControllerOutputMapper.MapToDualShock4(s);

        Assert.True(output.Cross);     // B
        Assert.True(output.Circle);    // A
        Assert.True(output.Square);    // Y
        Assert.True(output.Triangle);  // X
        Assert.Equal(DpadDirection.East, output.DPad);
        Assert.True(output.Share);     // MinusToShare=false → Share=Capture
        Assert.True(output.Touchpad);  // MinusToShare=false → Touchpad=Minus
        Assert.True(output.Options);
        Assert.True(output.Ps);
        Assert.True(output.ShoulderLeft);
        Assert.True(output.ShoulderRight);
        Assert.True(output.ThumbLeft);
        Assert.True(output.ThumbRight);

        // Neutral sticks centre at byte 128.
        Assert.Equal((byte)128, output.ThumbLeftX);
        Assert.Equal((byte)128, output.ThumbLeftY);
        Assert.Equal((byte)128, output.ThumbRightX);
        Assert.Equal((byte)128, output.ThumbRightY);
    }

    [Fact]
    public void MapToDualShock4_Pro_MinusToShare()
    {
        var s = Snapshot();
        s.MinusToShare = true;
        Press(s, ControllerButton.Minus);
        Press(s, ControllerButton.Capture);

        var output = ControllerOutputMapper.MapToDualShock4(s);

        Assert.True(output.Share);      // Minus
        Assert.True(output.Touchpad);   // Capture
    }

    [Fact]
    public void MapToDualShock4_SingleJoyconHorizontal_Right()
    {
        var s = Snapshot(isJoycon: true, isLeft: false);
        Press(s, ControllerButton.DpadRight); // Cross
        Press(s, ControllerButton.SR);        // shoulder right

        var output = ControllerOutputMapper.MapToDualShock4(s);

        Assert.True(output.Cross);
        Assert.True(output.ShoulderRight);
        Assert.False(output.Circle);
    }
}
