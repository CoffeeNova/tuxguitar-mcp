using TuxGuitar.Gp5.Tests.Fixtures;
using TuxGuitar.Gp5.Writing;

namespace TuxGuitar.Gp5.Tests.Writing;

public class GoldenTests
{
    public static TheoryData<string> Fixtures => FixtureSongs.TheoryNames();

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Write_MatchesPyGuitarProFixture(string name)
    {
        var expected = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".gp5"));
        var song = FixtureSongs.BuildPrepared(name);

        using var stream = new MemoryStream();
        Gp5Writer.Write(song, stream);
        var actual = stream.ToArray();

        var offset = FirstDifference(expected, actual);
        Assert.True(
            offset < 0,
            $"{name}.gp5 differs at offset {offset} (expected {expected.Length} bytes, actual {actual.Length} bytes)."
            + $"{Environment.NewLine}expected: {Window(expected, offset)}"
            + $"{Environment.NewLine}actual:   {Window(actual, offset)}");
    }

    private static int FirstDifference(byte[] a, byte[] b)
    {
        var common = Math.Min(a.Length, b.Length);
        for (var i = 0; i < common; i++)
        {
            if (a[i] != b[i])
            {
                return i;
            }
        }

        return a.Length == b.Length ? -1 : common;
    }

    private static string Window(byte[] data, int offset)
    {
        if (offset < 0)
        {
            return "";
        }

        var start = Math.Min(offset, data.Length);
        var end = Math.Min(start + 16, data.Length);
        return Convert.ToHexString(data.AsSpan(start, end - start)).Chunk(2).Select(c => new string(c)).Aggregate("", (acc, c) => acc.Length == 0 ? c : acc + " " + c);
    }
}
