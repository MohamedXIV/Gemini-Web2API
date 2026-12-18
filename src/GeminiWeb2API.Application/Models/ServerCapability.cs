namespace GeminiWeb2API.Application.Models;

[Flags]
public enum ServerCapability
{
    None = 0,
    Health = 1 << 0,
    AdminApi = 1 << 1,
    OpenAiModels = 1 << 2,
    ChatCompletions = 1 << 3,
    LiveGenerationTest = 1 << 4
}

public enum ServerVersionSupport
{
    Unverified,
    Verified
}

public sealed record ServerCompatibility(
    ServerVersionSupport Support,
    string? Version,
    ServerCapability Capabilities,
    string Summary,
    string NextStep);
