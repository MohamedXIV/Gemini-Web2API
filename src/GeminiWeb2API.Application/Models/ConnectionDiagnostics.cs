namespace GeminiWeb2API.Application.Models;

public sealed record ConnectionDiagnosticsReport(
    ServerStatusSnapshot ServerStatus,
    ServerCompatibility Compatibility,
    DiagnosticCheck AdminAuthentication,
    DiagnosticCheck ApiKeyAuthentication,
    DiagnosticCheck ModelDiscovery,
    IReadOnlyList<OpenAiModel> Models);

public sealed record LiveGenerationRequest(
    string Model,
    string Prompt,
    bool UserConfirmedQuotaUse);

public sealed record LiveGenerationResult(
    DiagnosticCheck Check,
    string? OutputText)
{
    public bool IsSuccess => Check.Outcome == DiagnosticOutcome.Passed;
}
