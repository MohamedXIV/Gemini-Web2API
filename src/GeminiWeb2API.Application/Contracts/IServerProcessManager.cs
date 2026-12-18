using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Contracts;

public interface IServerProcessManager
{
    Task<ServerStatusSnapshot> GetCurrentSnapshotAsync(CancellationToken cancellationToken = default);

    Task<ServerStatusSnapshot> StartAsync(
        GoServerLaunchOptions options,
        CancellationToken cancellationToken = default);

    Task<ServerStatusSnapshot> ForceStopOwnedProcessAsync(
        bool userConfirmedForceStop,
        CancellationToken cancellationToken = default);
}
