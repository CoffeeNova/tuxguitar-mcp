namespace TuxGuitar.Mcp.Tests;

public sealed class ServerLauncherTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "tuxguitar-launcher-" + Guid.NewGuid().ToString("N"));

    public ServerLauncherTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Touch(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void Resolve_NoOverride_UsesDotnetAndDll()
    {
        var dll = Touch("TuxGuitar.Mcp.dll");

        var (command, arguments) = ServerLauncher.Resolve(null, _directory);

        Assert.Equal("dotnet", command);
        Assert.Equal([dll], arguments);
    }

    [Fact]
    public void Resolve_Override_UsesExecutable()
    {
        var exe = Touch("TuxGuitar.Mcp.exe");

        var (command, arguments) = ServerLauncher.Resolve(exe, _directory);

        Assert.Equal(exe, command);
        Assert.Empty(arguments);
    }

    [Fact]
    public void Resolve_MissingOverride_Throws()
    {
        var missing = Path.Combine(_directory, "nope.exe");

        var ex = Assert.Throws<FileNotFoundException>(() => ServerLauncher.Resolve(missing, _directory));

        Assert.Contains(missing, ex.Message);
    }

    [Fact]
    public void Resolve_MissingDll_Throws()
    {
        var ex = Assert.Throws<FileNotFoundException>(() => ServerLauncher.Resolve(null, _directory));

        Assert.Contains("TuxGuitar.Mcp.dll", ex.Message);
    }

    [Fact]
    public void Resolve_EmptyOverride_FallsBackToDll()
    {
        var dll = Touch("TuxGuitar.Mcp.dll");

        var (command, arguments) = ServerLauncher.Resolve("", _directory);

        Assert.Equal("dotnet", command);
        Assert.Equal([dll], arguments);
    }
}
