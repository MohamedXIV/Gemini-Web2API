using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Application.Services;

/// <summary>
/// Keeps health, admin authentication, API-key authentication, model discovery,
/// and live generation as separate operations. Live generation requires explicit
/// confirmation and is never invoked by read-only diagnostics.
/// </summary>
public sealed class ConnectionDiagnosticsService : IConnectionDiagnosticsService
{
    private readonly IServerStatusProvider _statusProvider;
    private readonly IAdminApiClient _adminApiClient;
    private readonly IOpenAiApiClient _openAiApiClient;

    public ConnectionDiagnosticsService(
        IServerStatusProvider statusProvider,
        IAdminApiClient adminApiClient,
        IOpenAiApiClient openAiApiClient)
    {
        _statusProvider = statusProvider ?? throw new ArgumentNullException(nameof(statusProvider));
        _adminApiClient = adminApiClient ?? throw new ArgumentNullException(nameof(adminApiClient));
        _openAiApiClient = openAiApiClient ?? throw new ArgumentNullException(nameof(openAiApiClient));
    }

    public async Task<DiagnosticCheck> CheckAdminAuthenticationAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        if (!credentials.HasAdminToken)
        {
            return MissingAdminTokenCheck();
        }

        return await _adminApiClient.CheckAuthenticationAsync(
            credentials.AdminToken!,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<OpenAiApiKeyCheckResult> CheckApiKeyAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        if (!credentials.HasApiKey)
        {
            var check = MissingApiKeyCheck(
                "No API key was supplied; API-key authentication and model discovery were not checked.");
            return new OpenAiApiKeyCheckResult(ApiResult<OpenAiModelList>.Failure(check), check);
        }

        return await _openAiApiClient.CheckApiKeyAsync(
            credentials.ApiKey!,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ApiResult<OpenAiModelList>> DiscoverModelsAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        if (!credentials.HasApiKey)
        {
            return ApiResult<OpenAiModelList>.Failure(
                MissingApiKeyCheck("No API key was supplied; models were not discovered."));
        }

        return await _openAiApiClient.DiscoverModelsAsync(
            credentials.ApiKey!,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConnectionDiagnosticsReport> RunReadOnlyDiagnosticsAsync(
        ServerCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var status = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);
        var compatibility = ServerContractCatalog.Describe(status.ServerVersion);

        if (!IsReachable(status.State))
        {
            var failureKind = FailureKindForState(status.State);
            var nextStep = NextStepForUnavailableState(status.State);
            var unavailableCheck = DiagnosticCheck.NotChecked(
                failureKind,
                "The server is not reachable, so admin authentication, API-key authentication, and model discovery were not checked.",
                nextStep);

            return new ConnectionDiagnosticsReport(
                status,
                compatibility,
                unavailableCheck,
                unavailableCheck,
                unavailableCheck,
                []);
        }

        var adminAuthentication = await CheckAdminAuthenticationAsync(credentials, cancellationToken)
            .ConfigureAwait(false);

        DiagnosticCheck apiKeyAuthentication;
        DiagnosticCheck modelDiscovery;
        IReadOnlyList<OpenAiModel> models = [];

        if (!credentials.HasApiKey)
        {
            apiKeyAuthentication = MissingApiKeyCheck(
                "No API key was supplied; API-key authentication was not checked.");
            modelDiscovery = MissingApiKeyCheck(
                "No API key was supplied; models were not discovered.");
        }
        else
        {
            var apiKeyCheck = await _openAiApiClient.CheckApiKeyAsync(
                credentials.ApiKey!,
                cancellationToken).ConfigureAwait(false);
            apiKeyAuthentication = apiKeyCheck.Check;

            if (apiKeyCheck.Models.IsSuccess)
            {
                models = apiKeyCheck.Models.Value!.Data;
                modelDiscovery = DiagnosticCheck.Passed(
                    $"Discovered {models.Count} model(s) from GET /v1/models.",
                    "No action is required.",
                    200);
            }
            else
            {
                modelDiscovery = apiKeyCheck.Models.Check;
            }
        }

        return new ConnectionDiagnosticsReport(
            status,
            compatibility,
            adminAuthentication,
            apiKeyAuthentication,
            modelDiscovery,
            models);
    }

    public async Task<LiveGenerationResult> RunLiveGenerationAsync(
        LiveGenerationRequest request,
        ServerCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(credentials);

        if (!request.UserConfirmedQuotaUse)
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.ConfirmationRequired,
                    "Live generation was not started because explicit confirmation to use Gemini quota was not provided.",
                    "Run the live generation test only after the user explicitly confirms that it may consume Gemini upstream quota."),
                null);
        }

        if (!credentials.HasApiKey)
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.MissingCredentials,
                    "Live generation requires an API key.",
                    "Provide the server API key before running the live generation test."),
                null);
        }

        if (string.IsNullOrWhiteSpace(request.Model))
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.InvalidRequest,
                    "Live generation requires a model name.",
                    "Choose a model discovered from GET /v1/models."),
                null);
        }

        if (string.IsNullOrWhiteSpace(request.Prompt))
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.InvalidRequest,
                    "Live generation requires a non-empty prompt.",
                    "Enter a short prompt before running the live generation test."),
                null);
        }

        var status = await _statusProvider.GetCurrentSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!IsReachable(status.State))
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    FailureKindForState(status.State),
                    "Live generation was not started because the server is not reachable.",
                    NextStepForUnavailableState(status.State)),
                null);
        }

        var compatibility = ServerContractCatalog.Describe(status.ServerVersion);
        if (compatibility.Support != ServerVersionSupport.Verified ||
            !compatibility.Capabilities.HasFlag(ServerCapability.LiveGenerationTest))
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.UnsupportedVersion,
                    $"Live generation is disabled for this server: {compatibility.Summary}",
                    compatibility.NextStep),
                null);
        }

        var completion = await _openAiApiClient.CreateChatCompletionAsync(
            credentials.ApiKey!,
            new ChatCompletionRequest(
                request.Model,
                [new ChatCompletionMessage("user", request.Prompt)]),
            cancellationToken).ConfigureAwait(false);

        if (!completion.IsSuccess)
        {
            return new LiveGenerationResult(completion.Check, null);
        }

        var response = completion.Value!;
        if (response.Choices.Count == 0)
        {
            return new LiveGenerationResult(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.MalformedResponse,
                    "The live generation response did not include any choices.",
                    "Verify the Go server version and inspect the server logs.",
                    200),
                null);
        }

        var outputText = response.Choices[0].Message.Content;
        return new LiveGenerationResult(
            DiagnosticCheck.Passed(
                $"Live generation succeeded with model '{response.Model}'. This request may have consumed Gemini upstream quota.",
                "Review Gemini usage quota if needed; do not repeat the test unless intended.",
                200),
            outputText);
    }

    private static bool IsReachable(ServerState state) =>
        state is ServerState.Running or ServerState.ExternalRunning;

    private static DiagnosticFailureKind FailureKindForState(ServerState state) =>
        state switch
        {
            ServerState.Stopped => DiagnosticFailureKind.ServerStopped,
            ServerState.PortConflict => DiagnosticFailureKind.PortConflict,
            _ => DiagnosticFailureKind.ServerUnreachable
        };

    private static string NextStepForUnavailableState(ServerState state) =>
        state switch
        {
            ServerState.Stopped =>
                "Start the Go server or check the configured endpoint, then run diagnostics again.",
            ServerState.PortConflict =>
                "Stop or reconfigure the unrelated service occupying the port, or point the desktop app to the correct Gemini Web2API endpoint.",
            _ =>
                "Wait for the Go server to become reachable or inspect its logs, then retry."
        };

    private static DiagnosticCheck MissingAdminTokenCheck() =>
        DiagnosticCheck.NotChecked(
            DiagnosticFailureKind.MissingCredentials,
            "No admin token was supplied; admin authentication was not checked.",
            "Provide the server's admin token before running the admin authentication check.");

    private static DiagnosticCheck MissingApiKeyCheck(string summary) =>
        DiagnosticCheck.NotChecked(
            DiagnosticFailureKind.MissingCredentials,
            summary,
            "Provide the server API key before running API-key or model checks.");
}
