using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Contracts;

public interface IConnectionDiagnosticsService
{
    Task<DiagnosticCheck> CheckAdminAuthenticationAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default);

    Task<OpenAiApiKeyCheckResult> CheckApiKeyAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default);

    Task<ApiResult<OpenAiModelList>> DiscoverModelsAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default);

    Task<ConnectionDiagnosticsReport> RunReadOnlyDiagnosticsAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default);

    Task<LiveGenerationResult> RunLiveGenerationAsync(
        LiveGenerationRequest request,
        ServerCredentials credentials,
        CancellationToken cancellationToken = default);
}
