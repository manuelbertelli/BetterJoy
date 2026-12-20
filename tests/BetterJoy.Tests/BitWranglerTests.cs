using BetterJoy.Hardware.Data;
using Xunit;

namespace BetterJoy.Tests;

public class BitWranglerTests
{
    private enum ByteEnum : byte
    {
        Zero = 0x00,
        One = 0x01,
        Fifteen = 0x0F,
        Max = 0xFF,
    }

    [Fact]
    public void LowerNibble_ExtractsLowFourBits()
    {
        Assert.Equal((byte)0x00, BitWrangler.LowerNibble(0x00));
        Assert.Equal((byte)0x0F, BitWrangler.LowerNibble(0x0F));
        Assert.Equal((byte)0x0F, BitWrangler.LowerNibble(0xFF));
        Assert.Equal((byte)0x0B, BitWrangler.LowerNibble(0xAB));
        Assert.Equal((byte)0x00, BitWrangler.LowerNibble(0x10));
    }

    [Fact]
    public void UpperNibble_ExtractsHighFourBits()
    {
        Assert.Equal((byte)0x00, BitWrangler.UpperNibble(0x00));
        Assert.Equal((byte)0x00, BitWrangler.UpperNibble(0x0F));
        Assert.Equal((byte)0x0F, BitWrangler.UpperNibble(0xFF));
        Assert.Equal((byte)0x0A, BitWrangler.UpperNibble(0xAB));
        Assert.Equal((byte)0x01, BitWrangler.UpperNibble(0x10));
    }

    [Fact]
    public void LowerToUpper_ShiftsLowNibbleIntoHighPosition()
    {
        Assert.Equal((byte)0x00, BitWrangler.LowerToUpper(0x00));
        Assert.Equal((byte)0x10, BitWrangler.LowerToUpper(0x01));
        Assert.Equal((byte)0xF0, BitWrangler.LowerToUpper(0x0F));
        Assert.Equal((byte)0xB0, BitWrangler.LowerToUpper(0xAB));
        Assert.Equal((byte)0xF0, BitWrangler.LowerToUpper(0xFF));
    }

    [Fact]
    public void EncodeNibblesAsByteLittleEndian_PacksLowAndHighNibbles()
    {
        Assert.Equal((byte)0x0F, BitWrangler.EncodeNibblesAsByteLittleEndian(0x0F, 0x00));
        Assert.Equal((byte)0xF0, BitWrangler.EncodeNibblesAsByteLittleEndian(0x00, 0x0F));
        Assert.Equal((byte)0xDB, BitWrangler.EncodeNibblesAsByteLittleEndian(0xAB, 0xCD));
        Assert.Equal((byte)0xFF, BitWrangler.EncodeNibblesAsByteLittleEndian(0xFF, 0xFF));
    }

    [Fact]
    public void EncodeBytesAsWordLittleEndian_CombinesLowAndHighBytes()
    {
        Assert.Equal((ushort)0x0000, BitWrangler.EncodeBytesAsWordLittleEndian(0x00, 0x00));
        Assert.Equal((ushort)0x1234, BitWrangler.EncodeBytesAsWordLittleEndian(0x34, 0x12));
        Assert.Equal((ushort)0x00FF, BitWrangler.EncodeBytesAsWordLittleEndian(0xFF, 0x00));
        Assert.Equal((ushort)0xFF00, BitWrangler.EncodeBytesAsWordLittleEndian(0x00, 0xFF));
        Assert.Equal((ushort)0xFFFF, BitWrangler.EncodeBytesAsWordLittleEndian(0xFF, 0xFF));
    }

    [Fact]
    public void EncodeBytesAsWordLittleEndianSigned_TreatsResultAsSignedShort()
    {
        Assert.Equal((short)0, BitWrangler.EncodeBytesAsWordLittleEndianSigned(0x00, 0x00));
        Assert.Equal((short)0x1234, BitWrangler.EncodeBytesAsWordLittleEndianSigned(0x34, 0x12));
        Assert.Equal((short)0x7FFF, BitWrangler.EncodeBytesAsWordLittleEndianSigned(0xFF, 0x7F));
        Assert.Equal((short)(-32768), BitWrangler.EncodeBytesAsWordLittleEndianSigned(0x00, 0x80));
        Assert.Equal((short)(-1), BitWrangler.EncodeBytesAsWordLittleEndianSigned(0xFF, 0xFF));
    }

    [Fact]
    public void Lower3Nibbles_MasksOffUpperNibble()
    {
        Assert.Equal((ushort)0x0000, BitWrangler.Lower3Nibbles(0x0000));
        Assert.Equal((ushort)0x0FFF, BitWrangler.Lower3Nibbles(0x0FFF));
        Assert.Equal((ushort)0x0FFF, BitWrangler.Lower3Nibbles(0xFFFF));
        Assert.Equal((ushort)0x0234, BitWrangler.Lower3Nibbles(0x1234));
        Assert.Equal((ushort)0x0BCD, BitWrangler.Lower3Nibbles(0xABCD));
    }

    [Fact]
    public void Upper3Nibbles_ShiftsRightByOneNibble()
    {
        Assert.Equal((ushort)0x0000, BitWrangler.Upper3Nibbles(0x0000));
        Assert.Equal((ushort)0x0000, BitWrangler.Upper3Nibbles(0x000F));
        Assert.Equal((ushort)0x00FF, BitWrangler.Upper3Nibbles(0x0FFF));
        Assert.Equal((ushort)0x0123, BitWrangler.Upper3Nibbles(0x1234));
        Assert.Equal((ushort)0x0FFF, BitWrangler.Upper3Nibbles(0xFFFF));
    }

    [Fact]
    public void Lower3NibblesLittleEndian_ReadsLowerNibblesFromBytePair()
    {
        Assert.Equal((ushort)0x0000, BitWrangler.Lower3NibblesLittleEndian(0x00, 0x00));
        Assert.Equal((ushort)0x0234, BitWrangler.Lower3NibblesLittleEndian(0x34, 0x12));
        Assert.Equal((ushort)0x0FFF, BitWrangler.Lower3NibblesLittleEndian(0xFF, 0xFF));
    }

    [Fact]
    public void Upper3NibblesLittleEndian_ReadsUpperNibblesFromBytePair()
    {
        Assert.Equal((ushort)0x0000, BitWrangler.Upper3NibblesLittleEndian(0x00, 0x00));
        Assert.Equal((ushort)0x0123, BitWrangler.Upper3NibblesLittleEndian(0x34, 0x12));
        Assert.Equal((ushort)0x0FFF, BitWrangler.Upper3NibblesLittleEndian(0xFF, 0xFF));
    }

    [Fact]
    public void InvertWord_SubtractsFromUshortMax()
    {
        Assert.Equal((ushort)0xFFFF, BitWrangler.InvertWord(0x0000));
        Assert.Equal((ushort)0x0000, BitWrangler.InvertWord(0xFFFF));
        Assert.Equal((ushort)0xEDCB, BitWrangler.InvertWord(0x1234));
        Assert.Equal((ushort)0x7FFF, BitWrangler.InvertWord(0x8000));
    }

    [Fact]
    public void ByteToEnumOrDefault_MapsDefinedValue()
    {
        Assert.Equal(ByteEnum.Zero, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0x00, ByteEnum.Max));
        Assert.Equal(ByteEnum.One, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0x01, ByteEnum.Max));
        Assert.Equal(ByteEnum.Fifteen, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0x0F, ByteEnum.Max));
        Assert.Equal(ByteEnum.Max, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0xFF, ByteEnum.Zero));
    }

    [Fact]
    public void ByteToEnumOrDefault_ReturnsDefaultForUndefinedValue()
    {
        Assert.Equal(ByteEnum.Zero, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0x02, ByteEnum.Zero));
        Assert.Equal(ByteEnum.Max, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0xEE, ByteEnum.Max));
    }

    [Fact]
    public void ByteToEnumOrDefault_WithMask_AppliesMaskBeforeLookup()
    {
        Assert.Equal(ByteEnum.One, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0xF1, ByteEnum.Max, 0x0F));
        Assert.Equal(ByteEnum.Fifteen, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0xFF, ByteEnum.Max, 0x0F));
        Assert.Equal(ByteEnum.Zero, BitWrangler.ByteToEnumOrDefault<ByteEnum>(0x10, ByteEnum.Max, 0x0F));
    }
}
