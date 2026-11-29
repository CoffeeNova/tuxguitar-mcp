// Ported from PyGuitarPro 0.11 guitarpro/iobase.py (LGPL-3.0-only).
using System.Buffers.Binary;
using System.Text;
using TuxGuitar.Gp5.Editing;

namespace TuxGuitar.Gp5.Writing;

/// <summary>Little-endian primitives of the GP file format. Strings are UTF-8 and never truncated.</summary>
public sealed class Gp5BinaryWriter(Stream stream)
{
    private static readonly UTF8Encoding Utf8 = new(false);

    public void Placeholder(int count)
    {
        for (var i = 0; i < count; i++)
        {
            stream.WriteByte(0);
        }
    }

    public void WriteI8(int value) => stream.WriteByte(unchecked((byte)(sbyte)value));

    public void WriteU8(int value) => stream.WriteByte((byte)value);

    public void WriteBool(bool value) => stream.WriteByte(value ? (byte)1 : (byte)0);

    public void WriteI16(int value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteInt16LittleEndian(buffer, (short)value);
        stream.Write(buffer);
    }

    public void WriteI32(int value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
        stream.Write(buffer);
    }

    public void WriteF64(double value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(buffer, value);
        stream.Write(buffer);
    }

    /// <summary>One length byte, then the UTF-8 bytes padded with zeros to <paramref name="size"/> bytes.</summary>
    public void WriteByteSizeString(string value, int size)
    {
        var encoded = Utf8.GetBytes(value);
        if (encoded.Length > size)
        {
            throw new SongEditException($"Text '{value}' is {encoded.Length} UTF-8 bytes (allowed: at most {size}).");
        }

        WriteU8(encoded.Length);
        stream.Write(encoded);
        Placeholder(size - encoded.Length);
    }

    /// <summary>I32 length, then the UTF-8 bytes.</summary>
    public void WriteIntSizeString(string value)
    {
        var encoded = Utf8.GetBytes(value);
        WriteI32(encoded.Length);
        stream.Write(encoded);
    }

    /// <summary>I32 (length + 1), one length byte, then the UTF-8 bytes (at most 255).</summary>
    public void WriteIntByteSizeString(string value)
    {
        var encoded = Utf8.GetBytes(value);
        if (encoded.Length > 0xFF)
        {
            throw new SongEditException($"Text is {encoded.Length} UTF-8 bytes (allowed: at most 255).");
        }

        WriteI32(encoded.Length + 1);
        WriteU8(encoded.Length);
        stream.Write(encoded);
    }
}
