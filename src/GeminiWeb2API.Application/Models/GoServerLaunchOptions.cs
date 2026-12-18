namespace GeminiWeb2API.Application.Models;

/// <summary>
/// Explicit, non-secret launch configuration for the existing Go server executable.
/// Secrets remain in the server's config/secrets files and are never added to process arguments.
/// </summary>
public sealed record GoServerLaunchOptions(
    string ExecutablePath,
    string ConfigurationPath,
    string WorkingDirectory,
    TimeSpan StartupTimeout);
