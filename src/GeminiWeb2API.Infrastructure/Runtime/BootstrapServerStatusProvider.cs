using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Infrastructure.Runtime;

internal sealed class BootstrapServerStatusProvider : IServerStatusProvider
{
    public ServerStatusSnapshot GetCurrentSnapshot() => ServerStatusSnapshot.NotImplemented;
}
