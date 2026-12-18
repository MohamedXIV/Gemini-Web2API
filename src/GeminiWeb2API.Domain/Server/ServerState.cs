namespace GeminiWeb2API.Domain.Server;

public enum ServerState
{
    Unknown,
    Stopped,
    Starting,
    Running,
    Stopping,
    Faulted,
    PortConflict,
    ExternalRunning
}
