using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Domain.Server;
using Xunit;

namespace GeminiWeb2API.UnitTests.Application;

public sealed class ConnectionDiagnosticsServiceTests
{
    private const string AdminToken = "admin-token-very-secret";
    private const string ApiKey = "api-key-very-secret";
    private static readonly ServerEndpoint Endpoint = ServerEndpoint.Parse("http://127.0.0.1:18083");

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WhenServerStopped_SkipsAllAuthAndModelRequests()
    {
        var status = new FakeStatusProvider(new ServerStatusSnapshot(
            ServerState.Stopped,
            "No process is listening at the configured server endpoint.",
            Endpoint));
        var admin = new FakeAdminApiClient();
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(CreateCredentials());

        Assert.Equal(ServerState.Stopped, report.ServerStatus.State);
        Assert.Equal(ServerVersionSupport.Unverified, report.Compatibility.Support);
        AssertAllNotChecked(report, DiagnosticFailureKind.ServerStopped);
        Assert.Empty(report.Models);
        Assert.Equal(1, status.CallCount);
        Assert.Equal(0, admin.CheckAuthenticationCallCount);
        Assert.Equal(0, admin.GetStatsCallCount);
        Assert.Equal(0, admin.GetLogsCallCount);
        Assert.Equal(0, openAi.DiscoverModelsCallCount);
        Assert.Equal(0, openAi.CheckApiKeyCallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
        Assert.DoesNotContain(AdminToken, report.ToString());
        Assert.DoesNotContain(ApiKey, report.ToString());
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WhenPortConflict_SkipsAllAuthAndModelRequests()
    {
        var status = new FakeStatusProvider(new ServerStatusSnapshot(
            ServerState.PortConflict,
            "Another service is listening on the port.",
            Endpoint));
        var admin = new FakeAdminApiClient();
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(CreateCredentials());

        AssertAllNotChecked(report, DiagnosticFailureKind.PortConflict);
        Assert.Equal(0, admin.CheckAuthenticationCallCount);
        Assert.Equal(0, openAi.CheckApiKeyCallCount);
        Assert.Equal(0, openAi.DiscoverModelsCallCount);
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WithBothCredentials_ReusesKeyCheckModelsAndNeverCallsChat()
    {
        var models = new OpenAiModelList(
            "list",
            [
                new OpenAiModel("gemini-a", "model", 1700000000, "google", "A"),
                new OpenAiModel("gemini-z", "model", 1700000000, "google", "Z")
            ]);
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var admin = new FakeAdminApiClient
        {
            AuthenticationResult = DiagnosticCheck.Passed("Admin authentication passed.")
        };
        var openAi = new FakeOpenAiApiClient
        {
            ApiKeyCheckResult = new OpenAiApiKeyCheckResult(
                ApiResult<OpenAiModelList>.Success(models),
                DiagnosticCheck.Passed("API-key authentication passed."))
        };
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(CreateCredentials());

        Assert.Equal(ServerVersionSupport.Verified, report.Compatibility.Support);
        Assert.Equal(DiagnosticOutcome.Passed, report.AdminAuthentication.Outcome);
        Assert.Equal(DiagnosticOutcome.Passed, report.ApiKeyAuthentication.Outcome);
        Assert.Equal(DiagnosticOutcome.Passed, report.ModelDiscovery.Outcome);
        Assert.Equal(["gemini-a", "gemini-z"], report.Models.Select(m => m.Id).ToArray());
        Assert.Equal(1, admin.CheckAuthenticationCallCount);
        Assert.Equal(0, admin.GetStatsCallCount);
        Assert.Equal(0, admin.GetLogsCallCount);
        Assert.Equal(0, openAi.DiscoverModelsCallCount);
        Assert.Equal(1, openAi.CheckApiKeyCallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
        Assert.DoesNotContain(AdminToken, report.ToString());
        Assert.DoesNotContain(ApiKey, report.ToString());
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WithMissingCredentials_DoesNotCallClients()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var admin = new FakeAdminApiClient();
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(ServerCredentials.Empty);

        Assert.Equal(DiagnosticOutcome.NotChecked, report.AdminAuthentication.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, report.AdminAuthentication.FailureKind);
        Assert.Equal(DiagnosticOutcome.NotChecked, report.ApiKeyAuthentication.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, report.ApiKeyAuthentication.FailureKind);
        Assert.Equal(DiagnosticOutcome.NotChecked, report.ModelDiscovery.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, report.ModelDiscovery.FailureKind);
        Assert.Empty(report.Models);
        Assert.Equal(0, admin.CheckAuthenticationCallCount);
        Assert.Equal(0, openAi.CheckApiKeyCallCount);
        Assert.Equal(0, openAi.DiscoverModelsCallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WithAdminTokenOnly_RunsOnlyAdminCheck()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var admin = new FakeAdminApiClient
        {
            AuthenticationResult = DiagnosticCheck.Passed("Admin authentication passed.")
        };
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(
            new ServerCredentials(AdminToken: new SecretValue(AdminToken)));

        Assert.Equal(DiagnosticOutcome.Passed, report.AdminAuthentication.Outcome);
        Assert.Equal(DiagnosticOutcome.NotChecked, report.ApiKeyAuthentication.Outcome);
        Assert.Equal(DiagnosticOutcome.NotChecked, report.ModelDiscovery.Outcome);
        Assert.Equal(1, admin.CheckAuthenticationCallCount);
        Assert.Equal(0, openAi.CheckApiKeyCallCount);
        Assert.Equal(0, openAi.DiscoverModelsCallCount);
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WithApiKeyOnly_SkipsAdminCheck()
    {
        var models = new OpenAiModelList(
            "list",
            [new OpenAiModel("gemini-a", "model", 1700000000, "google", "A")]);
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var admin = new FakeAdminApiClient();
        var openAi = new FakeOpenAiApiClient
        {
            ApiKeyCheckResult = new OpenAiApiKeyCheckResult(
                ApiResult<OpenAiModelList>.Success(models),
                DiagnosticCheck.Warning(
                    DiagnosticFailureKind.AuthenticationDisabled,
                    "API-key protection is disabled and the key was not verified.",
                    "Configure an API key."))
        };
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(
            new ServerCredentials(ApiKey: new SecretValue(ApiKey)));

        Assert.Equal(DiagnosticOutcome.NotChecked, report.AdminAuthentication.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, report.AdminAuthentication.FailureKind);
        Assert.Equal(DiagnosticOutcome.Warning, report.ApiKeyAuthentication.Outcome);
        Assert.Equal(DiagnosticFailureKind.AuthenticationDisabled, report.ApiKeyAuthentication.FailureKind);
        Assert.Equal(DiagnosticOutcome.Passed, report.ModelDiscovery.Outcome);
        Assert.Single(report.Models);
        Assert.Equal(0, admin.CheckAuthenticationCallCount);
        Assert.Equal(1, openAi.CheckApiKeyCallCount);
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WithRejectedApiKey_ReportsModelDiscoveryFailure()
    {
        var rejection = DiagnosticCheck.Failed(
            DiagnosticFailureKind.InvalidCredentials,
            "The API key was rejected.",
            "Check the API key.",
            401);
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var openAi = new FakeOpenAiApiClient
        {
            ApiKeyCheckResult = new OpenAiApiKeyCheckResult(
                ApiResult<OpenAiModelList>.Failure(rejection),
                rejection)
        };
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(
            new ServerCredentials(ApiKey: new SecretValue(ApiKey)));

        Assert.Equal(rejection, report.ApiKeyAuthentication);
        Assert.Equal(rejection, report.ModelDiscovery);
        Assert.Empty(report.Models);
    }

    [Fact]
    public async Task RunReadOnlyDiagnosticsAsync_WithUnverifiedVersion_StillRunsReadOnlyChecks()
    {
        var status = new FakeStatusProvider(HealthyStatus("9.9.9"));
        var admin = new FakeAdminApiClient
        {
            AuthenticationResult = DiagnosticCheck.Passed("Admin authentication passed.")
        };
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var report = await service.RunReadOnlyDiagnosticsAsync(
            new ServerCredentials(AdminToken: new SecretValue(AdminToken)));

        Assert.Equal(ServerVersionSupport.Unverified, report.Compatibility.Support);
        Assert.Equal(1, admin.CheckAuthenticationCallCount);
    }

    [Fact]
    public async Task RunLiveGenerationAsync_WithoutConfirmation_ReturnsConfirmationRequiredWithoutAnyRequest()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var result = await service.RunLiveGenerationAsync(
            new LiveGenerationRequest("gemini-a", "hello", UserConfirmedQuotaUse: false),
            CreateCredentials());

        Assert.Equal(DiagnosticOutcome.Failed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.ConfirmationRequired, result.Check.FailureKind);
        Assert.Null(result.OutputText);
        Assert.Equal(0, status.CallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
        Assert.DoesNotContain(AdminToken, result.ToString());
        Assert.DoesNotContain(ApiKey, result.ToString());
    }

    [Fact]
    public async Task RunLiveGenerationAsync_WithUnverifiedVersion_RejectsBeforeCallingChat()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.1"));
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var result = await service.RunLiveGenerationAsync(
            new LiveGenerationRequest("gemini-a", "hello", UserConfirmedQuotaUse: true),
            CreateCredentials());

        Assert.Equal(DiagnosticOutcome.Failed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.UnsupportedVersion, result.Check.FailureKind);
        Assert.Null(result.OutputText);
        Assert.Equal(1, status.CallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
    }

    [Fact]
    public async Task RunLiveGenerationAsync_WhenServerStopped_RejectsWithoutCallingChat()
    {
        var status = new FakeStatusProvider(new ServerStatusSnapshot(
            ServerState.Stopped,
            "No server.",
            Endpoint));
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var result = await service.RunLiveGenerationAsync(
            new LiveGenerationRequest("gemini-a", "hello", UserConfirmedQuotaUse: true),
            CreateCredentials());

        Assert.Equal(DiagnosticOutcome.Failed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.ServerStopped, result.Check.FailureKind);
        Assert.Null(result.OutputText);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
    }

    [Fact]
    public async Task RunLiveGenerationAsync_WithMissingApiKey_ReturnsMissingCredentialsWithoutAnyRequest()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var result = await service.RunLiveGenerationAsync(
            new LiveGenerationRequest("gemini-a", "hello", UserConfirmedQuotaUse: true),
            ServerCredentials.Empty);

        Assert.Equal(DiagnosticOutcome.Failed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, result.Check.FailureKind);
        Assert.Null(result.OutputText);
        Assert.Equal(0, status.CallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
    }

    [Fact]
    public async Task RunLiveGenerationAsync_WithEmptyPrompt_ReturnsInvalidRequestWithoutAnyRequest()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var result = await service.RunLiveGenerationAsync(
            new LiveGenerationRequest("gemini-a", "   ", UserConfirmedQuotaUse: true),
            CreateCredentials());

        Assert.Equal(DiagnosticOutcome.Failed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.InvalidRequest, result.Check.FailureKind);
        Assert.Null(result.OutputText);
        Assert.Equal(0, status.CallCount);
        Assert.Equal(0, openAi.CreateChatCompletionCallCount);
    }

    [Fact]
    public async Task RunLiveGenerationAsync_WhenVerifiedAndConfirmed_ReturnsOutputAndQuotaNotice()
    {
        var completion = new ChatCompletionResponse(
            "chatcmpl-1",
            "chat.completion",
            1700000100,
            "gemini-a",
            [
                new ChatCompletionChoice(
                    0,
                    new ChatCompletionAssistantMessage("assistant", "hello back", null),
                    "stop")
            ],
            new ChatCompletionUsage(3, 2, 5));
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var openAi = new FakeOpenAiApiClient
        {
            ChatCompletionResult = ApiResult<ChatCompletionResponse>.Success(completion)
        };
        var service = new ConnectionDiagnosticsService(
            status,
            new FakeAdminApiClient(),
            openAi);

        var result = await service.RunLiveGenerationAsync(
            new LiveGenerationRequest("gemini-a", "hello", UserConfirmedQuotaUse: true),
            CreateCredentials());

        Assert.Equal(DiagnosticOutcome.Passed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.None, result.Check.FailureKind);
        Assert.Equal("hello back", result.OutputText);
        Assert.Contains("quota", result.Check.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, status.CallCount);
        Assert.Equal(1, openAi.CreateChatCompletionCallCount);
        var sent = Assert.Single(openAi.ChatCompletionRequests);
        Assert.Equal("gemini-a", sent.Model);
        var message = Assert.Single(sent.Messages);
        Assert.Equal("user", message.Role);
        Assert.Equal("hello", message.Content);
        Assert.DoesNotContain(AdminToken, result.ToString());
        Assert.DoesNotContain(ApiKey, result.ToString());
    }

    [Fact]
    public async Task IndividualChecks_WithMissingCredentials_ReturnNotCheckedWithoutCallingClients()
    {
        var status = new FakeStatusProvider(HealthyStatus("4.37.0"));
        var admin = new FakeAdminApiClient();
        var openAi = new FakeOpenAiApiClient();
        var service = new ConnectionDiagnosticsService(status, admin, openAi);

        var adminResult = await service.CheckAdminAuthenticationAsync(ServerCredentials.Empty);
        var openAiResult = await service.CheckApiKeyAsync(ServerCredentials.Empty);
        var modelsResult = await service.DiscoverModelsAsync(ServerCredentials.Empty);

        Assert.Equal(DiagnosticOutcome.NotChecked, adminResult.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, adminResult.FailureKind);
        Assert.Equal(DiagnosticOutcome.NotChecked, openAiResult.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, openAiResult.Check.FailureKind);
        Assert.False(openAiResult.Models.IsSuccess);
        Assert.Equal(DiagnosticOutcome.NotChecked, modelsResult.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.MissingCredentials, modelsResult.Check.FailureKind);
        Assert.Equal(0, admin.CheckAuthenticationCallCount);
        Assert.Equal(0, openAi.CheckApiKeyCallCount);
        Assert.Equal(0, openAi.DiscoverModelsCallCount);
    }

    private static ServerCredentials CreateCredentials() =>
        new(new SecretValue(AdminToken), new SecretValue(ApiKey));

    private static ServerStatusSnapshot HealthyStatus(string version) =>
        new(
            ServerState.ExternalRunning,
            $"Gemini Web2API server v{version} is healthy.",
            Endpoint,
            ServerVersion: version);

    private static void AssertAllNotChecked(
        ConnectionDiagnosticsReport report,
        DiagnosticFailureKind expectedFailureKind)
    {
        foreach (var check in new[]
                 {
                     report.AdminAuthentication,
                     report.ApiKeyAuthentication,
                     report.ModelDiscovery
                 })
        {
            Assert.Equal(DiagnosticOutcome.NotChecked, check.Outcome);
            Assert.Equal(expectedFailureKind, check.FailureKind);
            Assert.False(string.IsNullOrWhiteSpace(check.Summary));
            Assert.False(string.IsNullOrWhiteSpace(check.NextStep));
        }
    }

    private sealed class FakeStatusProvider(ServerStatusSnapshot snapshot) : IServerStatusProvider
    {
        public int CallCount { get; private set; }

        public Task<ServerStatusSnapshot> GetCurrentSnapshotAsync(
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(snapshot);
        }
    }

    private sealed class FakeAdminApiClient : IAdminApiClient
    {
        public int CheckAuthenticationCallCount { get; private set; }
        public int GetStatsCallCount { get; private set; }
        public int GetLogsCallCount { get; private set; }

        public DiagnosticCheck AuthenticationResult { get; set; } =
            DiagnosticCheck.Passed("Admin authentication passed.");

        public Task<DiagnosticCheck> CheckAuthenticationAsync(
            SecretValue adminToken,
            CancellationToken cancellationToken = default)
        {
            CheckAuthenticationCallCount++;
            return Task.FromResult(AuthenticationResult);
        }

        public Task<ApiResult<AdminStatsSnapshot>> GetStatsAsync(
            SecretValue adminToken,
            int hours = 24,
            CancellationToken cancellationToken = default)
        {
            GetStatsCallCount++;
            throw new InvalidOperationException("Diagnostics must not request admin stats.");
        }

        public Task<ApiResult<AdminLogsSnapshot>> GetLogsAsync(
            SecretValue adminToken,
            int tail = 100,
            CancellationToken cancellationToken = default)
        {
            GetLogsCallCount++;
            throw new InvalidOperationException("Diagnostics must not request admin logs.");
        }
    }

    private sealed class FakeOpenAiApiClient : IOpenAiApiClient
    {
        public int DiscoverModelsCallCount { get; private set; }
        public int CheckApiKeyCallCount { get; private set; }
        public int CreateChatCompletionCallCount { get; private set; }

        public OpenAiApiKeyCheckResult ApiKeyCheckResult { get; set; } = new(
            ApiResult<OpenAiModelList>.Failure(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.InvalidCredentials,
                    "Default fake rejection.",
                    "Check the API key.")),
            DiagnosticCheck.Failed(
                DiagnosticFailureKind.InvalidCredentials,
                "Default fake rejection.",
                "Check the API key."));

        public ApiResult<ChatCompletionResponse> ChatCompletionResult { get; set; } =
            ApiResult<ChatCompletionResponse>.Failure(
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.MalformedResponse,
                    "Default fake chat result.",
                    "Check the fake setup."));

        public List<ChatCompletionRequest> ChatCompletionRequests { get; } = [];

        public Task<ApiResult<OpenAiModelList>> DiscoverModelsAsync(
            SecretValue apiKey,
            CancellationToken cancellationToken = default)
        {
            DiscoverModelsCallCount++;
            return Task.FromResult(ApiKeyCheckResult.Models);
        }

        public Task<OpenAiApiKeyCheckResult> CheckApiKeyAsync(
            SecretValue apiKey,
            CancellationToken cancellationToken = default)
        {
            CheckApiKeyCallCount++;
            return Task.FromResult(ApiKeyCheckResult);
        }

        public Task<ApiResult<ChatCompletionResponse>> CreateChatCompletionAsync(
            SecretValue apiKey,
            ChatCompletionRequest request,
            CancellationToken cancellationToken = default)
        {
            CreateChatCompletionCallCount++;
            ChatCompletionRequests.Add(request);
            return Task.FromResult(ChatCompletionResult);
        }
    }
}
