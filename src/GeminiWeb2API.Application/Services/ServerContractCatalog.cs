using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Services;

/// <summary>
/// Describes only server versions whose API contract has been verified.
/// Unrecognized versions are never assumed to expose the pinned capabilities.
/// </summary>
public static class ServerContractCatalog
{
    public const string PinnedVersion = "4.37.0";

    private const ServerCapability PinnedCapabilities =
        ServerCapability.Health |
        ServerCapability.AdminApi |
        ServerCapability.OpenAiModels |
        ServerCapability.ChatCompletions |
        ServerCapability.LiveGenerationTest;

    public static ServerCompatibility Describe(string? version)
    {
        var normalized = Normalize(version);

        if (string.Equals(normalized, PinnedVersion, StringComparison.Ordinal))
        {
            return new ServerCompatibility(
                ServerVersionSupport.Verified,
                PinnedVersion,
                PinnedCapabilities,
                $"Server v{PinnedVersion} matches the verified API contract.",
                "No action is required.");
        }

        var reported = normalized is null ? "an unknown version" : $"v{normalized}";
        return new ServerCompatibility(
            ServerVersionSupport.Unverified,
            normalized,
            ServerCapability.None,
            $"Server {reported} has not been verified against the desktop API contract.",
            $"Use the pinned Go server v{PinnedVersion} or validate and register this version before relying on diagnostics or live generation.");
    }

    private static string? Normalize(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var trimmed = version.Trim();
        return trimmed.StartsWith('v') || trimmed.StartsWith('V')
            ? trimmed[1..].Trim()
            : trimmed;
    }
}
