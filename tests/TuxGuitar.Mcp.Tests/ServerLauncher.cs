namespace TuxGuitar.Mcp.Tests;

/// <summary>Decides how the stdio tests start the server: the managed dll through <c>dotnet</c>, or a published native executable.</summary>
internal static class ServerLauncher
{
    /// <summary>Path of a published executable to launch instead of <c>dotnet TuxGuitar.Mcp.dll</c>.</summary>
    internal const string ExeVariable = "TUXGUITAR_MCP_SERVER_EXE";

    /// <summary>When set, the ping test asserts that the server reports exactly this version.</summary>
    internal const string ExpectedVersionVariable = "TUXGUITAR_MCP_EXPECTED_VERSION";

    internal static (string Command, string[] Arguments) Resolve(string? exeOverride, string baseDirectory)
    {
        if (!string.IsNullOrEmpty(exeOverride))
        {
            if (!File.Exists(exeOverride))
            {
                throw new FileNotFoundException($"Server executable not found at {exeOverride}", exeOverride);
            }

            return (exeOverride, []);
        }

        // The project reference copies TuxGuitar.Mcp.dll, its runtimeconfig and deps next to the test assembly,
        // so the same lookup works for Debug and Release.
        var dll = Path.Combine(baseDirectory, "TuxGuitar.Mcp.dll");
        if (!File.Exists(dll))
        {
            throw new FileNotFoundException($"Server not found at {dll}", dll);
        }

        return ("dotnet", [dll]);
    }
}
