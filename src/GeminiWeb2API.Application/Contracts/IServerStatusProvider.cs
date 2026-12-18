using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Contracts;

public interface IServerStatusProvider
{
    Task<ServerStatusSnapshot> GetCurrentSnapshotAsync(CancellationToken cancellationToken = default);
}
