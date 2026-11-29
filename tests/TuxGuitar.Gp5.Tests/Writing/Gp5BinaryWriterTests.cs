using TuxGuitar.Gp5.Editing;
using TuxGuitar.Gp5.Writing;

namespace TuxGuitar.Gp5.Tests.Writing;

public class Gp5BinaryWriterTests
{
    private static byte[] Capture(Action<Gp5BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        write(new Gp5BinaryWriter(stream));
        return stream.ToArray();
    }

    [Fact]
    public void WriteIntByteSizeString_PrefixesTotalAndLength()
    {
        var bytes = Capture(w => w.WriteIntByteSizeString("ab"));

        Assert.Equal([0x03, 0x00, 0x00, 0x00, 0x02, 0x61, 0x62], bytes);
    }

    [Fact]
    public void WriteIntByteSizeString_Empty()
    {
        var bytes = Capture(w => w.WriteIntByteSizeString(""));

        Assert.Equal([0x01, 0x00, 0x00, 0x00, 0x00], bytes);
    }

    [Fact]
    public void WriteIntByteSizeString_OverLimit_Throws()
    {
        Assert.Throws<SongEditException>(() => Capture(w => w.WriteIntByteSizeString(new string('a', 256))));
    }

    [Fact]
    public void WriteIntSizeString_PrefixesLengthOnly()
    {
        var bytes = Capture(w => w.WriteIntSizeString("ab"));

        Assert.Equal([0x02, 0x00, 0x00, 0x00, 0x61, 0x62], bytes);
    }

    [Fact]
    public void WriteByteSizeString_PadsWithZeros()
    {
        var bytes = Capture(w => w.WriteByteSizeString("ab", 4));

        Assert.Equal([0x02, 0x61, 0x62, 0x00, 0x00], bytes);
    }

    [Fact]
    public void WriteByteSizeString_CountsUtf8Bytes()
    {
        var bytes = Capture(w => w.WriteByteSizeString("т", 4));

        Assert.Equal([0x02, 0xD1, 0x82, 0x00, 0x00], bytes);
    }

    [Fact]
    public void WriteByteSizeString_OverSize_Throws()
    {
        Assert.Throws<SongEditException>(() => Capture(w => w.WriteByteSizeString("abcde", 4)));
        Assert.Throws<SongEditException>(() => Capture(w => w.WriteByteSizeString("ттт", 5)));
    }

    [Fact]
    public void WriteI16_IsLittleEndianTwosComplement()
    {
        Assert.Equal([0xFE, 0xFF], Capture(w => w.WriteI16(-2)));
    }

    [Fact]
    public void WriteI32_IsLittleEndian()
    {
        Assert.Equal([0x01, 0x02, 0x00, 0x00], Capture(w => w.WriteI32(0x0201)));
        Assert.Equal([0xFF, 0xFF, 0xFF, 0xFF], Capture(w => w.WriteI32(-1)));
    }

    [Fact]
    public void WriteSmallPrimitives()
    {
        Assert.Equal([0xFF], Capture(w => w.WriteI8(-1)));
        Assert.Equal([0xFF], Capture(w => w.WriteU8(255)));
        Assert.Equal([0x01, 0x00], Capture(w =>
        {
            w.WriteBool(true);
            w.WriteBool(false);
        }));
    }

    [Fact]
    public void WriteF64_IsLittleEndianIeee()
    {
        Assert.Equal([0, 0, 0, 0, 0, 0, 0xF0, 0x3F], Capture(w => w.WriteF64(1.0)));
    }

    [Fact]
    public void Placeholder_WritesZeroBytes()
    {
        Assert.Equal([0, 0, 0], Capture(w => w.Placeholder(3)));
    }
}
