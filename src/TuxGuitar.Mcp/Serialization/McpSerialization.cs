using System.Text.Json;
using ModelContextProtocol;

namespace TuxGuitar.Mcp.Serialization;

/// <summary>Serializer options handed to the MCP SDK when tools are registered.</summary>
public static class McpSerialization
{
    /// <summary>
    /// The SDK defaults plus <see cref="McpJsonContext"/> in front of the resolver chain, so our own parameter types
    /// resolve from generated metadata and everything else falls through to the SDK's generated metadata.
    /// </summary>
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions);
        options.TypeInfoResolverChain.Insert(0, McpJsonContext.Default);
        options.MakeReadOnly();
        return options;
    }
}
