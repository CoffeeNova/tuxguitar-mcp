using System.Reflection;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using TuxGuitar.Mcp.Dto;
using TuxGuitar.Mcp.Tools;

namespace TuxGuitar.Mcp.Tests;

public class TabToolsTests
{
    private static readonly int[] StandardTuning = [64, 59, 55, 50, 45, 40];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static TabTools NewTools() => new(new SessionState());

    private static TabTools ToolsWithTrackAndMeasure()
    {
        var tools = NewTools();
        Assert.Equal("track-1", tools.CreateTrack("Guitar", StandardTuning));
        Assert.Equal("0", tools.AddMeasure([4, 4], null));
        return tools;
    }

    private static BeatDto[] Beats(string json) => JsonSerializer.Deserialize<BeatDto[]>(json, Json)!;

    [Fact]
    public void ToolNames_MatchSpec()
    {
        var names = typeof(TabTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>())
            .Where(a => a is not null)
            .Select(a => a!.Name)
            .Order()
            .ToArray();

        string[] expected =
        [
            "add_beats", "add_measure", "add_tex", "clear_measure", "create_track", "get_song", "list_tracks",
            "new_song", "save_song", "set_song_info", "set_tempo", "set_time_signature", "set_tuning", "tuxguitar_ping",
        ];
        Assert.Equal(expected, names);
    }

    [Fact]
    public void AddBeats_Json_RoundTrip()
    {
        var tools = ToolsWithTrackAndMeasure();
        var beats = Beats("""
            [
              { "duration": "quarter", "dotted": true, "notes": [ { "string": 1, "fret": 5, "bend": "full" } ] },
              { "duration": "eighth", "notes": [ { "string": 1, "tie": true } ] }
            ]
            """);

        var response = tools.AddBeats("track-1", 0, beats);

        Assert.Equal("added: 2\nmeasure 0 of track-1 is short by 1/2", response);
        var song = JsonDocument.Parse(tools.GetSong()).RootElement;
        var tex = song.GetProperty("tracks")[0].GetProperty("tex").GetString()!;
        Assert.Contains("be (0 0 30 4 60 4)", tex);
        Assert.Contains("-.1", tex);
        Assert.Contains("{d be", tex);
    }

    [Fact]
    public void AddBeats_BadString_ThrowsMcpException()
    {
        var tools = ToolsWithTrackAndMeasure();
        var beats = Beats("""[ { "duration": "quarter", "notes": [ { "string": 9, "fret": 1 } ] } ]""");

        var ex = Assert.Throws<McpException>(() => tools.AddBeats("track-1", 0, beats));

        Assert.Contains("string 9", ex.Message);
        Assert.Contains("1..6", ex.Message);
    }

    [Fact]
    public void AddBeats_BadDurationString_ThrowsMcpException()
    {
        var tools = ToolsWithTrackAndMeasure();
        var beats = Beats("""[ { "duration": "quarterr", "notes": [] } ]""");

        var ex = Assert.Throws<McpException>(() => tools.AddBeats("track-1", 0, beats));

        Assert.Contains("'quarterr'", ex.Message);
    }

    [Fact]
    public void AddTex_ResponseFormat()
    {
        var tools = NewTools();
        tools.CreateTrack("Guitar", StandardTuning);

        var response = tools.AddTex("track-1", 0, ":4 1.1 | 2.1");

        Assert.Equal(
            "added: 2 beats in measures 0..1\ncreated measures: 0, 1\nmeasure 0 of track-1 is short by 3/4\nmeasure 1 of track-1 is short by 3/4",
            response);
    }

    [Fact]
    public void AddTex_ExistingMeasure_HasNoCreatedLine()
    {
        var tools = ToolsWithTrackAndMeasure();

        var response = tools.AddTex("track-1", 0, ":1 1.1");

        Assert.Equal("added: 1 beats in measures 0..0", response);
    }

    [Fact]
    public void AddTex_ParseError_ThrowsMcpException()
    {
        var tools = ToolsWithTrackAndMeasure();

        var ex = Assert.Throws<McpException>(() => tools.AddTex("track-1", 0, "1.1 {zz}"));

        Assert.Contains("line 1", ex.Message);
    }

    [Fact]
    public void CreateTrack_BadTuning_ThrowsMcpException()
    {
        var tools = NewTools();

        var ex = Assert.Throws<McpException>(() => tools.CreateTrack("Guitar", []));

        Assert.Equal("Tuning has 0 strings (allowed: 1..7).", ex.Message);
    }

    [Fact]
    public void UnknownTrackId_ReturnsEditorMessageThroughMcpException()
    {
        var tools = ToolsWithTrackAndMeasure();

        var ex = Assert.Throws<McpException>(() => tools.ClearMeasure("track-7", 0));

        Assert.Equal("Unknown track id 'track-7' (valid ids: track-1..track-1).", ex.Message);
    }

    [Fact]
    public void EveryEditingTool_MapsSongEditExceptionToMcpException()
    {
        var tools = ToolsWithTrackAndMeasure();

        Assert.Throws<McpException>(() => tools.SetTuning("track-9", StandardTuning));
        Assert.Throws<McpException>(() => tools.AddMeasure([4, 3], null));
        Assert.Throws<McpException>(() => tools.SetTempo(5, 120));
        Assert.Throws<McpException>(() => tools.SetTimeSignature(5, [4, 4]));
        Assert.Throws<McpException>(() => tools.AddBeats("track-9", 0, []));
        Assert.Throws<McpException>(() => tools.AddTex("track-1", 3, "1.1"));
        Assert.Throws<McpException>(() => tools.ClearMeasure("track-1", 5));
        Assert.Throws<McpException>(() => NewTools().SaveSong(Path.Combine(Path.GetTempPath(), "never-written.gp5")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(new[] { 4 })]
    [InlineData(new[] { 4, 4, 4 })]
    public void TimeSignature_WrongLength_Throws(int[]? timeSignature)
    {
        var tools = ToolsWithTrackAndMeasure();

        var ex1 = Assert.Throws<McpException>(() => tools.AddMeasure(timeSignature!, null));
        var ex2 = Assert.Throws<McpException>(() => tools.SetTimeSignature(0, timeSignature!));

        Assert.Contains("[numerator, denominator]", ex1.Message);
        Assert.Contains("[numerator, denominator]", ex2.Message);
    }

    [Fact]
    public void SimpleCommands_ReturnOk()
    {
        var tools = ToolsWithTrackAndMeasure();

        Assert.Equal("ok", tools.NewSong("T", "A"));
        Assert.Equal("ok", tools.SetSongInfo("T2", null));
        Assert.Equal("track-1", tools.CreateTrack("Guitar", StandardTuning));
        Assert.Equal("0", tools.AddMeasure([4, 4], 90));
        Assert.Equal("ok", tools.SetTempo(0, 100));
        Assert.Equal("ok", tools.SetTuning("track-1", [64, 59, 55, 50, 45, 38]));
        Assert.Equal("ok", tools.SetTimeSignature(0, [3, 4]));
        Assert.Equal("ok", tools.ClearMeasure("track-1", 0));
    }

    [Fact]
    public void SetTimeSignature_OverfullMeasure_ReturnsWarning()
    {
        var tools = ToolsWithTrackAndMeasure();
        tools.AddTex("track-1", 0, ":4 1.1 1.1 1.1 1.1");

        var response = tools.SetTimeSignature(0, [2, 4]);

        Assert.Equal("ok\ntrack-1 measure 0 is now overfull: holds 1/1 of a whole note, 2/4 allows 1/2.", response);
    }

    [Fact]
    public void ListTracks_JsonShape()
    {
        var tools = NewTools();
        tools.CreateTrack("Guitar", StandardTuning);
        tools.CreateTrack("Bass \"4\"", [43, 38, 33, 28]);

        var json = tools.ListTracks();

        Assert.StartsWith("[{\"id\":\"track-1\",\"name\":\"Guitar\",\"tuning\":[64,59,55,50,45,40]},{\"id\":\"track-2\",\"name\":\"Bass ", json);
        Assert.EndsWith(",\"tuning\":[43,38,33,28]}]", json);
        var parsed = JsonDocument.Parse(json).RootElement;
        Assert.Equal("Bass \"4\"", parsed[1].GetProperty("name").GetString());
    }

    [Fact]
    public void GetSong_JsonShape()
    {
        var tools = NewTools();
        tools.NewSong("My \"Song\"", "Me");
        tools.CreateTrack("Guitar", StandardTuning);
        tools.AddMeasure([4, 4], 100);
        tools.AddMeasure([3, 4], null);
        tools.AddTex("track-1", 0, ":4 1.1 2.2 3.3 4.4 | \\db 5.5 6.6 0.1");

        var json = tools.GetSong();

        Assert.DoesNotContain("\n  ", json);
        var root = JsonDocument.Parse(json).RootElement;
        Assert.Equal("My \"Song\"", root.GetProperty("title").GetString());
        Assert.Equal("Me", root.GetProperty("artist").GetString());
        var track = root.GetProperty("tracks")[0];
        Assert.Equal("track-1", track.GetProperty("id").GetString());
        Assert.Equal("Guitar", track.GetProperty("name").GetString());
        Assert.Equal(StandardTuning, track.GetProperty("tuning").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.Equal("\\ts (4 4) \\tempo 100 1.1 2.2 3.3 4.4 |\n\\ts (3 4) \\db 5.5 6.6 0.1", track.GetProperty("tex").GetString());
        var measures = root.GetProperty("measures");
        Assert.Equal(2, measures.GetArrayLength());
        Assert.Equal(0, measures[0].GetProperty("index").GetInt32());
        Assert.Equal([4, 4], measures[0].GetProperty("ts").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.Equal(100, measures[0].GetProperty("tempo").GetInt32());
        Assert.False(measures[0].GetProperty("doubleBar").GetBoolean());
        Assert.Equal([3, 4], measures[1].GetProperty("ts").EnumerateArray().Select(e => e.GetInt32()).ToArray());
        Assert.True(measures[1].GetProperty("doubleBar").GetBoolean());
        Assert.Equal(
            ["index", "ts", "tempo", "doubleBar"],
            measures[0].EnumerateObject().Select(p => p.Name).ToArray());
    }

    [Fact]
    public void SaveSong_ResponseListsPadding()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuxguitar-mcp-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tools = ToolsWithTrackAndMeasure();
            tools.AddTex("track-1", 0, ":4 1.1 1.1 1.1");
            var path = Path.Combine(directory, "sub", "song.gp5");

            var response = tools.SaveSong(path);

            Assert.Equal($"written: {Path.GetFullPath(path)}\npadded: track-1 m0 (+1/4)", response);
            Assert.True(File.Exists(path));
            Assert.True(new FileInfo(path).Length > 0);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void SaveSong_ParentIsRegularFile_ThrowsMcpExceptionWithPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuxguitar-mcp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var blocker = Path.Combine(directory, "blocker");
            File.WriteAllText(blocker, "x");
            var path = Path.Combine(blocker, "song.gp5");
            var tools = ToolsWithTrackAndMeasure();

            var ex = Assert.Throws<McpException>(() => tools.SaveSong(path));

            Assert.StartsWith("Cannot write '", ex.Message);
            Assert.Contains(path, ex.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SaveSong_EmptyPath_ThrowsMcpExceptionWithPath(string path)
    {
        var tools = ToolsWithTrackAndMeasure();

        var ex = Assert.Throws<McpException>(() => tools.SaveSong(path));

        Assert.StartsWith($"Cannot write '{path}': ", ex.Message);
    }

    [Fact]
    public void SaveSong_NothingPadded_HasNoPaddedLine()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuxguitar-mcp-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tools = ToolsWithTrackAndMeasure();
            tools.AddTex("track-1", 0, ":1 1.1");
            var path = Path.Combine(directory, "song.gp5");

            var response = tools.SaveSong(path);

            Assert.Equal($"written: {Path.GetFullPath(path)}", response);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Ping_ReturnsOkAndVersionWithoutBuildMetadata()
    {
        var response = NewTools().TuxguitarPing();

        Assert.StartsWith("ok ", response);
        Assert.DoesNotContain('+', response);
        Assert.True(response.Length > 3);
    }

    [Fact]
    public void AddTexDescription_Under1200Chars()
    {
        Assert.True(ToolDescriptions.AddTex.Length < 1200, $"length was {ToolDescriptions.AddTex.Length}");
        Assert.Contains("full = 4", ToolDescriptions.AddTex);
        const char emDash = (char)0x2014;
        Assert.DoesNotContain(emDash, ToolDescriptions.AddTex);
        Assert.DoesNotContain(emDash, ToolDescriptions.AddBeats);
    }

    [Fact]
    public void AddTexDescriptionExample_ParsesAndRoundTrips()
    {
        var tools = NewTools();
        tools.CreateTrack("Guitar", StandardTuning);

        var response = tools.AddTex("track-1", 0, ToolDescriptions.AddTexExample);

        Assert.Equal("added: 6 beats in measures 0..1\ncreated measures: 0, 1", response);
        Assert.DoesNotContain("short by", response);
    }

    [Fact]
    public void AddBeats_NullBeatElement_ThrowsMcpExceptionNamingIndex()
    {
        var tools = ToolsWithTrackAndMeasure();

        var ex = Assert.Throws<McpException>(() => tools.AddBeats("track-1", 0, [null!]));

        Assert.Contains("beats[0]", ex.Message);
    }
}
