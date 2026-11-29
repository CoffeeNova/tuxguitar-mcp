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
        // The project reference copies TuxGuitar.Mcp.dll, its runtimeconfig and deps next to the test assembly,
        // so the same lookup works for Debug and Release.
        var dll = Path.Combine(AppContext.BaseDirectory, "TuxGuitar.Mcp.dll");
        Assert.True(File.Exists(dll), $"Server not found at {dll}");

        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "tuxguitar-test",
            Command = "dotnet",
            Arguments = [dll],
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
