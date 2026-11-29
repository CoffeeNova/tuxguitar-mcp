using System.IO.Pipelines;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using TuxGuitar.Mcp.Tools;

namespace TuxGuitar.Mcp.Tests;

/// <summary>Runs the real tools through the SDK over in-memory pipes (not stdio) to check schema, binding and error mapping.</summary>
public sealed class McpSdkBehaviorTests : IAsyncLifetime
{
    private IHost? _host;
    private McpClient? _client;

    public async Task InitializeAsync()
    {
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();

        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton<SessionState>();
        builder.Services
            .AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithTools<TabTools>()
            .WithTools([McpServerTool.Create((Func<string>)(() => throw new InvalidOperationException("secret")), new McpServerToolCreateOptions { Name = "boom" })]);
        _host = builder.Build();
        await _host.StartAsync();

        _client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()));
    }

    public async Task DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync();
        }

        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
    }

    private async Task<CallToolResult> CallAsync(string tool, object arguments)
    {
        var dictionary = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(arguments))!
            .ToDictionary(p => p.Key, p => (object?)p.Value);
        return await _client!.CallToolAsync(tool, dictionary);
    }

    private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));

    [Fact]
    public async Task ListTools_Has14Tools_WithSnakeCaseSchema()
    {
        var tools = await _client!.ListToolsAsync();

        Assert.Equal(15, tools.Count);
        Assert.Equal(14, tools.Count(t => t.Name != "boom"));
        var addMeasure = tools.Single(t => t.Name == "add_measure").ProtocolTool.InputSchema;
        var properties = addMeasure.GetProperty("properties");
        Assert.Equal("array", properties.GetProperty("time_signature").GetProperty("type").GetString());
        Assert.Equal("integer", properties.GetProperty("time_signature").GetProperty("items").GetProperty("type").GetString());
        Assert.Equal(["time_signature"], addMeasure.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToArray());

        var addBeats = tools.Single(t => t.Name == "add_beats").ProtocolTool.InputSchema.ToString();
        Assert.Contains("palmMute", addBeats);
        Assert.Contains("bendSemitones", addBeats);
        Assert.Contains("\"track_id\"", addBeats);
    }

    [Fact]
    public async Task AddBeatsSchema_RequiresOnlyDurationForBeatAndStringForNote()
    {
        var tools = await _client!.ListToolsAsync();
        var schema = tools.Single(t => t.Name == "add_beats").ProtocolTool.InputSchema;

        var required = new List<string>();
        CollectRequired(schema, required);

        Assert.Contains("[\"duration\"]", required);
        Assert.Contains("[\"string\"]", required);
        Assert.Equal(["[\"duration\"]", "[\"string\"]", "[\"track_id\",\"measure_index\",\"beats\"]"], required.Order().ToArray());
    }

    private static void CollectRequired(JsonElement element, List<string> found)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name == "required" && property.Value.ValueKind == JsonValueKind.Array)
                {
                    found.Add("[" + string.Join(",", property.Value.EnumerateArray().Select(e => $"\"{e.GetString()}\"")) + "]");
                }
                else
                {
                    CollectRequired(property.Value, found);
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                CollectRequired(item, found);
            }
        }
    }

    [Fact]
    public async Task CallTools_BindsArraysDtosAndOptionals_WithCamelCaseJson()
    {
        Assert.Equal("ok", Text(await CallAsync("new_song", new { title = "T" })));
        Assert.Equal("track-1", Text(await CallAsync("create_track", new { name = "G", tuning = new[] { 64, 59, 55, 50, 45, 40 } })));
        Assert.Equal("0", Text(await CallAsync("add_measure", new { time_signature = new[] { 4, 4 } })));

        var beats = JsonDocument.Parse(
            """
            [
              { "duration": "quarter", "dotted": true, "notes": [ { "string": 1, "fret": 5, "palmMute": true, "bend": "full" } ] },
              { "duration": "eighth", "notes": [ { "string": 2, "fret": 3, "bendSemitones": 1 } ] }
            ]
            """).RootElement;
        var result = await CallAsync("add_beats", new { track_id = "track-1", measure_index = 0, beats });

        Assert.NotEqual(true, result.IsError);
        Assert.StartsWith("added: 2", Text(result));
        var song = Text(await CallAsync("get_song", new { }));
        Assert.Contains("pm", song);
        Assert.Contains("be (0 0 30 4 60 4)", song);
        Assert.Contains("be (0 0 60 2)", song);
    }

    [Fact]
    public async Task SongEditError_ReachesClientAsToolErrorWithEditorMessage()
    {
        var result = await CallAsync("clear_measure", new { track_id = "track-9", measure_index = 0 });

        Assert.True(result.IsError);
        Assert.Equal("An error occurred invoking 'clear_measure': Unknown track id 'track-9' (the song has no tracks).", Text(result));
    }

    [Fact]
    public async Task SaveSong_IoFailure_ReachesClientWithPathAndReason()
    {
        var directory = Path.Combine(Path.GetTempPath(), "tuxguitar-mcp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var blocker = Path.Combine(directory, "blocker");
            File.WriteAllText(blocker, "x");
            var path = Path.Combine(blocker, "song.gp5");
            await CallAsync("create_track", new { name = "G", tuning = new[] { 64, 59, 55, 50, 45, 40 } });
            await CallAsync("add_measure", new { time_signature = new[] { 4, 4 } });

            var result = await CallAsync("save_song", new { path });

            Assert.True(result.IsError);
            Assert.Contains("Cannot write '", Text(result));
            Assert.Contains("song.gp5", Text(result));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task NonMcpException_IsReplacedByGenericMessage()
    {
        var result = await CallAsync("boom", new { });

        Assert.True(result.IsError);
        Assert.DoesNotContain("secret", Text(result));
    }

    [Fact]
    public async Task BadEnumString_ReachesClientWithValueAndAllowedList()
    {
        await CallAsync("create_track", new { name = "G", tuning = new[] { 64, 59, 55, 50, 45, 40 } });
        await CallAsync("add_measure", new { time_signature = new[] { 4, 4 } });
        var beats = JsonDocument.Parse("""[ { "duration": "quarterr", "notes": [] } ]""").RootElement;

        var result = await CallAsync("add_beats", new { track_id = "track-1", measure_index = 0, beats });

        Assert.True(result.IsError);
        Assert.Contains("'quarterr'", Text(result));
        Assert.Contains("allowed: whole", Text(result));
    }
}
