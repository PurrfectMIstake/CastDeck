using System.Net;
using System.Net.Sockets;
using CastDeck.Models;
using CastDeck.Services;
using Xunit;

namespace CastDeck.Tests;

/// <summary>
/// Exercises the bundled adb.exe end-to-end against a real (empty) ADB server on a private port.
/// No TV or emulator is required.
/// </summary>
public sealed class AdbIntegrationTests : IAsyncLifetime
{
    private readonly string _root;
    private readonly AppPaths _paths;
    private readonly LogService _log;
    private string _adbPath = string.Empty;
    private int _port;
    private AdbClient _client = null!;

    public AdbIntegrationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "CastDeckTests", Guid.NewGuid().ToString("N"));
        _paths = new AppPaths(_root);
        _paths.EnsureCreated();
        _log = new LogService(_paths.LogFile);
    }

    public async Task InitializeAsync()
    {
        _port = GetFreeTcpPort();
        _adbPath = AdbProvisioner.EnsureExtracted(_paths, _log) ?? throw new InvalidOperationException("Bundled ADB could not be extracted.");
        _client = new AdbClient(_adbPath, _log, _port);
        var server = await _client.EnsureServerAsync();
        Assert.True(server.Success, $"ADB server did not start: {server.Message}");
    }

    public async Task DisposeAsync()
    {
        try
        {
            await _client.KillServerAsync();
        }
        catch
        {
            // Best-effort shutdown.
        }

        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of the temp test folder.
        }
    }

    [Fact]
    public void Provisioner_ExtractsBundledPlatformTools()
    {
        var dir = Path.GetDirectoryName(_adbPath)!;

        Assert.EndsWith("adb.exe", _adbPath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("adb-", Path.GetFileName(dir));
        foreach (var file in new[] { "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll", "NOTICE.txt", "source.properties" })
        {
            var path = Path.Combine(dir, file);
            Assert.True(File.Exists(path), $"Missing extracted file {file}");
            Assert.True(new FileInfo(path).Length > 0, $"Extracted file {file} is empty");
        }

        // Calling again reuses the already-extracted files.
        var second = AdbProvisioner.EnsureExtracted(_paths, _log);
        Assert.Equal(_adbPath, second);
    }

    [Fact]
    public void AdbServer_ListensOnTheDedicatedPort()
    {
        Assert.Equal(AdbClient.DefaultServerPort, 15037);
        Assert.Equal(_port, _client.ServerPort);

        var listening = WaitFor(() => CanConnect(IPAddress.Loopback, _port), TimeSpan.FromSeconds(3));
        Assert.True(listening, $"Expected an ADB server listening on 127.0.0.1:{_port}.");
    }

    [Fact]
    public async Task GetDevices_ReturnsWithoutError()
    {
        var devices = await _client.GetDevicesAsync();

        Assert.NotNull(devices);
        Assert.All(devices, d => Assert.False(string.IsNullOrWhiteSpace(d.Serial)));
    }

    [Fact]
    public async Task ConnectAsync_RejectsInvalidEndpoint()
    {
        var result = await _client.ConnectAsync("not-an-ip");

        Assert.False(result.Success);
        Assert.Contains("IPv4", result.Message);
    }

    [Fact]
    public async Task ConnectAsync_ReportsFailureForClosedPort()
    {
        var closedPort = GetFreeTcpPort();
        var result = await _client.ConnectAsync($"127.0.0.1:{closedPort}", TimeSpan.FromSeconds(8));

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public async Task PairAsync_ReportsFailureForClosedPort()
    {
        var closedPort = GetFreeTcpPort();
        var result = await _client.PairAsync($"127.0.0.1:{closedPort}", "123456");

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    private static int GetFreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static bool CanConnect(IPAddress address, int port)
    {
        try
        {
            using var client = new TcpClient();
            var task = client.ConnectAsync(address, port);
            return task.Wait(TimeSpan.FromMilliseconds(300)) && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static bool WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return condition();
    }
}
