namespace GeminiWeb2API.Application.Models;

/// <summary>
/// Non-secret desktop preferences. Server credentials remain in the Go server's own files.
/// </summary>
public sealed record DesktopSettings(
    string ServerExecutablePath,
    string ServerConfigurationPath);
