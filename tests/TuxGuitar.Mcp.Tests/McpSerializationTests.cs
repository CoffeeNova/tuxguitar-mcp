using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TuxGuitar.Mcp.Dto;
using TuxGuitar.Mcp.Serialization;

namespace TuxGuitar.Mcp.Tests;

public sealed class McpSerializationTests
{
    public static TheoryData<Type> ToolParameterTypes => new()
    {
        typeof(string),
        typeof(int),
        typeof(int?),
        typeof(int[]),
        typeof(BeatDto[]),
        typeof(bool?),
        typeof(JsonElement?),
    };

    [Theory]
    [MemberData(nameof(ToolParameterTypes))]
    public void Options_ResolveEveryToolParameterType(Type type)
    {
        var info = McpSerialization.Options.GetTypeInfo(type);

        Assert.NotNull(info);
        Assert.Equal(type, info.Type);
    }

    [Fact]
    public void Options_DeserializeBeatsWithBendObject()
    {
        const string json = """
            [{"duration":"quarter","notes":[{"string":1,"fret":5,"palmMute":true,
              "bend":{"points":[{"position":0,"value":0},{"position":12,"value":4}]}}]}]
            """;

        var beats = JsonSerializer.Deserialize<BeatDto[]>(json, McpSerialization.Options);

        var note = Assert.Single(Assert.Single(beats!).Notes!);
        Assert.Equal(1, note.String);
        Assert.Equal(5, note.Fret);
        Assert.True(note.PalmMute);
        Assert.Equal(JsonValueKind.Object, note.Bend!.Value.ValueKind);
    }

    [Fact]
    public void Options_AreReadOnlyAndUseGeneratedMetadata()
    {
        Assert.True(McpSerialization.Options.IsReadOnly);
        Assert.IsNotType<DefaultJsonTypeInfoResolver>(McpSerialization.Options.TypeInfoResolver);
        Assert.NotNull(McpJsonContext.Default.GetTypeInfo(typeof(BeatDto[])));
    }
}
