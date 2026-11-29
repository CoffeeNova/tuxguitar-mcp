using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace TuxGuitar.Mcp.Tests;

/// <summary>Starts the real server process over stdio and drives it with the SDK client.</summary>
public sealed class StdioIntegrationTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private static readonly string[] ExpectedTools =
    [
        "new_song", "set_song_info", "get_song", "save_song", "create_track", "list_tracks", "set_tuning",
        "add_measure", "set_tempo", "set_time_signature", "add_beats", "add_tex", "clear_measure", "tuxguitar_ping",
    ];

    private McpClient? _client;

    public async Task InitializeAsync()
    {
        var (command, arguments) = ServerLauncher.Resolve(
            Environment.GetEnvironmentVariable(ServerLauncher.ExeVariable), AppContext.BaseDirectory);

        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "tuxguitar-test",
            Command = command,
            Arguments = arguments,
            ShutdownTimeout = TimeSpan.FromSeconds(5),
        });

        using var cts = new CancellationTokenSource(Timeout);
        _client = await McpClient.CreateAsync(transport, cancellationToken: cts.Token);
    }

    public async Task DisposeAsync()
    {
        if (_client is not null)
        {
            // Disposing the client closes stdin and kills the server process if it does not exit in time.
            await _client.DisposeAsync();
        }
    }

    private async Task<CallToolResult> CallAsync(string tool, object arguments)
    {
        var dictionary = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(arguments))!
            .ToDictionary(p => p.Key, p => (object?)p.Value);
        using var cts = new CancellationTokenSource(Timeout);
        return await _client!.CallToolAsync(tool, dictionary, cancellationToken: cts.Token);
    }

    private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));

    [Fact]
    public async Task ListTools_ReturnsTheFourteenTools()
    {
        using var cts = new CancellationTokenSource(Timeout);
        var tools = await _client!.ListToolsAsync(cancellationToken: cts.Token);

        Assert.Equal(ExpectedTools.Order(StringComparer.Ordinal), tools.Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Ping_ReturnsOk()
    {
        var result = await CallAsync("tuxguitar_ping", new { });

        Assert.NotEqual(true, result.IsError);
        Assert.StartsWith("ok ", Text(result));
        Assert.True(Text(result).Length > 3);

        var expectedVersion = Environment.GetEnvironmentVariable(ServerLauncher.ExpectedVersionVariable);
        if (!string.IsNullOrEmpty(expectedVersion))
        {
            Assert.Equal("ok " + expectedVersion, Text(result));
        }
    }

    [Fact]
    public async Task AddTex_Garbage_ReturnsToolErrorWithEditorMessage()
    {
        await CallAsync("create_track", new { name = "Guitar", tuning = new[] { 64, 59, 55, 50, 45, 40 } });

        var result = await CallAsync("add_tex", new { track_id = "track-1", start_measure = 0, text = "%%% not tex" });

        Assert.True(result.IsError);
        Assert.StartsWith("An error occurred invoking 'add_tex': ", Text(result));
        Assert.True(Text(result).Length > "An error occurred invoking 'add_tex': ".Length);
    }

    [Fact]
    public async Task AddBeats_WithBendObject_BindsThroughStdio()
    {
        await CallAsync("create_track", new { name = "Guitar", tuning = new[] { 64, 59, 55, 50, 45, 40 } });
        Assert.Equal("0", Text(await CallAsync("add_measure", new { time_signature = new[] { 4, 4 } })));

        var beats = new object[]
        {
            new
            {
                duration = "quarter",
                notes = new[]
                {
                    new
                    {
                        @string = 1,
                        fret = 5,
                        palmMute = true,
                        bend = new { points = new[] { new { position = 0, value = 0 }, new { position = 12, value = 4 } } },
                    },
                },
            },
            new { duration = "half", dotted = true, notes = Array.Empty<object>() },
        };
        var result = await CallAsync("add_beats", new { track_id = "track-1", measure_index = 0, beats });

        Assert.NotEqual(true, result.IsError);
        Assert.Equal("added: 2", Text(result));

        using var song = JsonDocument.Parse(Text(await CallAsync("get_song", new { })));
        var tex = song.RootElement.GetProperty("tracks")[0].GetProperty("tex").GetString()!;
        Assert.Contains("pm", tex);
        Assert.Contains("be (0 0 60 4)", tex);
    }

    [Fact]
    public async Task AddMeasure_WithAndWithoutTempo_BindsThroughStdio()
    {
        Assert.Equal("0", Text(await CallAsync("add_measure", new { time_signature = new[] { 4, 4 }, tempo = 96 })));
        Assert.Equal("1", Text(await CallAsync("add_measure", new { time_signature = new[] { 3, 4 } })));

        using var song = JsonDocument.Parse(Text(await CallAsync("get_song", new { })));
        var measures = song.RootElement.GetProperty("measures");
        Assert.Equal(96, measures[0].GetProperty("tempo").GetInt32());
        Assert.Equal(96, measures[1].GetProperty("tempo").GetInt32());
        Assert.Equal(3, measures[1].GetProperty("ts")[0].GetInt32());
    }

    [Fact]
    public async Task ListTools_AddBeatsSchema_IsOptionalExceptDurationAndString()
    {
        using var cts = new CancellationTokenSource(Timeout);
        var tools = await _client!.ListToolsAsync(cancellationToken: cts.Token);
        var addBeats = tools.Single(t => t.Name == "add_beats");

        Assert.False(string.IsNullOrWhiteSpace(addBeats.Description));
        var beat = addBeats.ProtocolTool.InputSchema.GetProperty("properties").GetProperty("beats").GetProperty("items");
        Assert.Equal(["duration"], beat.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        var note = beat.GetProperty("properties").GetProperty("notes").GetProperty("items");
        Assert.Equal(["string"], note.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.True(note.GetProperty("properties").TryGetProperty("palmMute", out _));
    }

    [Fact]
    public async Task AcceptanceSong_SavesThroughStdio()
    {
        var atex = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Acceptance", "acceptance.atex"));
        var path = Path.Combine(Path.GetTempPath(), "tuxguitar-mcp-acceptance.gp5");
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        Assert.Equal("ok", Text(await CallAsync("new_song", new { title = "Acceptance" })));
        Assert.Equal("track-1", Text(await CallAsync("create_track", new { name = "Guitar", tuning = new[] { 64, 59, 55, 50, 45, 40 } })));

        var addTex = await CallAsync("add_tex", new { track_id = "track-1", start_measure = 0, text = atex });
        Assert.NotEqual(true, addTex.IsError);
        Assert.Contains("measures 0..19", Text(addTex));
        Assert.DoesNotContain("short by", Text(addTex));

        var save = await CallAsync("save_song", new { path });
        Assert.NotEqual(true, save.IsError);
        Assert.StartsWith("written: ", Text(save));
        Assert.True(File.Exists(path));
        Assert.True(new FileInfo(path).Length > 0);
    }
}
