using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Runtime;
using Xunit;

namespace GeminiWeb2API.UnitTests.Infrastructure;

public sealed class GoServerProcessManagerTests
{
    [Fact]
    public async Task StartAsync_DoesNotStartSecondProcessWhenExternalServerIsHealthy()
    {
        var status = new ServerStatusSnapshot(
            ServerState.ExternalRunning,
            "External server is healthy.",
            ServerEndpoint.Parse("http://127.0.0.1:8083"),
            ServerVersion: "4.37.0");
        var manager = CreateManager(status);

        var result = await manager.StartAsync(new GoServerLaunchOptions(
            ExecutablePath: "missing-server.exe",
            ConfigurationPath: "missing-config.json",
            WorkingDirectory: "missing-directory",
            StartupTimeout: TimeSpan.FromSeconds(30)));

        Assert.Equal(ServerState.ExternalRunning, result.State);
        Assert.Contains("Start skipped", result.Summary);
    }

    [Fact]
    public async Task ForceStopOwnedProcessAsync_LeavesExternalServerUntouched()
    {
        var status = new ServerStatusSnapshot(
            ServerState.ExternalRunning,
            "External server is healthy.",
            ServerEndpoint.Parse("http://127.0.0.1:8083"));
        var manager = CreateManager(status);

        var result = await manager.ForceStopOwnedProcessAsync(userConfirmedForceStop: true);

        Assert.Equal(ServerState.ExternalRunning, result.State);
        Assert.Contains("will not stop it", result.Summary);
    }

    [Fact]
    public async Task StartAsync_RejectsMissingExecutableWhenEndpointIsStopped()
    {
        var status = new ServerStatusSnapshot(
            ServerState.Stopped,
            "No local server is running.",
            ServerEndpoint.Parse("http://127.0.0.1:8083"));
        var manager = CreateManager(status);

        var result = await manager.StartAsync(new GoServerLaunchOptions(
            ExecutablePath: "missing-server.exe",
            ConfigurationPath: "missing-config.json",
            WorkingDirectory: Path.GetTempPath(),
            StartupTimeout: TimeSpan.FromSeconds(30)));

        Assert.Equal(ServerState.Faulted, result.State);
        Assert.Contains("executable was not found", result.Summary);
    }

    private static GoServerProcessManager CreateManager(ServerStatusSnapshot status)
    {
        var directory = Path.Combine(Path.GetTempPath(), "GeminiWeb2API.Tests", Guid.NewGuid().ToString("N"));
        var statePath = Path.Combine(directory, "process-owner.json");
        return new GoServerProcessManager(new StaticStatusProvider(status), statePath);
    }

    private sealed class StaticStatusProvider(ServerStatusSnapshot snapshot) : IServerStatusProvider
    {
        public Task<ServerStatusSnapshot> GetCurrentSnapshotAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult(snapshot);
    }
}
