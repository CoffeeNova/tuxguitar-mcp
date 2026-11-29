using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TuxGuitar.Mcp;
using TuxGuitar.Mcp.Serialization;
using TuxGuitar.Mcp.Tools;

var builder = Host.CreateApplicationBuilder(args);

// stdout belongs to the MCP protocol, so every log line goes to stderr.
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddSingleton<SessionState>();
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<TabTools>(McpSerialization.Options);

await builder.Build().RunAsync();
