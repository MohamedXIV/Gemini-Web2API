using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Application.Models;

public sealed record ServerStatusSnapshot(
    ServerState State,
    string Summary,
    ServerEndpoint? Endpoint = null,
    int? ProcessId = null,
    string? ServerVersion = null)
{
    public static ServerStatusSnapshot NotImplemented { get; } = new(
        ServerState.Unknown,
        "Server monitoring is not connected yet.");
}
