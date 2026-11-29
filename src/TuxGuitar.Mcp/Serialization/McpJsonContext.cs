using System.Text.Json;
using System.Text.Json.Serialization;
using TuxGuitar.Mcp.Dto;

namespace TuxGuitar.Mcp.Serialization;

/// <summary>
/// Source-generated JSON metadata for the types that appear in tool parameters, so binding tool arguments
/// needs no runtime reflection (required for Native AOT). The settings mirror the MCP SDK defaults
/// (<c>McpJsonUtilities.DefaultOptions</c>): web naming, case-insensitive matching, nulls omitted, numbers readable from strings.
/// </summary>
[JsonSourceGenerationOptions(
    JsonSerializerDefaults.Web,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(bool?))]
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(BeatDto))]
[JsonSerializable(typeof(BeatDto[]))]
[JsonSerializable(typeof(NoteDto))]
[JsonSerializable(typeof(NoteDto[]))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(JsonElement?))]
internal sealed partial class McpJsonContext : JsonSerializerContext;
