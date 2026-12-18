using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Contracts;

public interface IAdminApiClient
{
    Task<DiagnosticCheck> CheckAuthenticationAsync(
        SecretValue adminToken,
        CancellationToken cancellationToken = default);

    Task<ApiResult<AdminStatsSnapshot>> GetStatsAsync(
        SecretValue adminToken,
        int hours = 24,
        CancellationToken cancellationToken = default);

    Task<ApiResult<AdminLogsSnapshot>> GetLogsAsync(
        SecretValue adminToken,
        int tail = 100,
        CancellationToken cancellationToken = default);
}
