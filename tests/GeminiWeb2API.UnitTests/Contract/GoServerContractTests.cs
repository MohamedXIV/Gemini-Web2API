using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Runtime;
using Xunit;

namespace GeminiWeb2API.UnitTests.Contract;

[Trait("Category", "Contract")]
public sealed class GoServerContractTests : IClassFixture<GoServerContractFixture>
{
    private readonly GoServerContractFixture _fixture;

    public GoServerContractTests(GoServerContractFixture fixture)
    {
        _fixture = fixture;
    }

    [ContractFact]
    public async Task Health_ReportsHealthyPinnedVersionAndVerifiedCatalog()
    {
        using var httpClient = new HttpClient(new SocketsHttpHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            UseProxy = false
        })
        {
            Timeout = TimeSpan.FromSeconds(5)
        };
        var statusProvider = new GoServerStatusProvider(httpClient, _fixture.Endpoint);

        var snapshot = await statusProvider.GetCurrentSnapshotAsync();

        Assert.Equal(ServerState.ExternalRunning, snapshot.State);
        Assert.Equal(GoServerContractFixture.PinnedVersion, snapshot.ServerVersion);
        var compatibility = ServerContractCatalog.Describe(snapshot.ServerVersion);
        Assert.Equal(ServerVersionSupport.Verified, compatibility.Support);
    }

    [ContractFact]
    public async Task AdminAuthentication_WithValidAndInvalidToken_MatchesPinnedContract()
    {
        var valid = await _fixture.AdminClient.CheckAuthenticationAsync(_fixture.AdminToken);
        var invalid = await _fixture.AdminClient.CheckAuthenticationAsync(
            new SecretValue("wrong-admin-token"));

        Assert.Equal(DiagnosticOutcome.Passed, valid.Outcome);
        Assert.Equal(DiagnosticFailureKind.None, valid.FailureKind);
        Assert.Equal(200, valid.HttpStatusCode);
        Assert.Equal(DiagnosticOutcome.Failed, invalid.Outcome);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, invalid.FailureKind);
        Assert.Equal(401, invalid.HttpStatusCode);
        Assert.DoesNotContain(_fixture.AdminToken.Reveal(), invalid.ToString());
    }

    [ContractFact]
    public async Task AdminStatsAndLogs_MatchPinnedReadOnlyContract()
    {
        var stats = await _fixture.AdminClient.GetStatsAsync(_fixture.AdminToken, hours: 24);
        var logs = await _fixture.AdminClient.GetLogsAsync(_fixture.AdminToken, tail: 50);

        Assert.True(stats.IsSuccess);
        var snapshot = stats.Value!;
        Assert.Equal(24, snapshot.WindowHours);
        Assert.True(snapshot.TotalRequests >= 0);
        Assert.Equal(snapshot.TotalRequests, snapshot.Success + snapshot.Failures);
        Assert.InRange(snapshot.SuccessRate, 0d, 1d);
        Assert.True(snapshot.AvgMs >= 0);
        Assert.True(snapshot.PromptTokens >= 0);
        Assert.True(snapshot.OutputTokens >= 0);
        Assert.NotNull(snapshot.ErrorBreakdown);
        Assert.NotNull(snapshot.ByModel);
        Assert.NotNull(snapshot.ByProxy);

        Assert.True(logs.IsSuccess);
        var logSnapshot = logs.Value!;
        Assert.True(logSnapshot.Total >= 0);
        Assert.Equal(logSnapshot.Total, logSnapshot.Items.Count);
        foreach (var entry in logSnapshot.Items)
        {
            Assert.True(entry.Id > 0);
            Assert.False(string.IsNullOrWhiteSpace(entry.Level));
            Assert.False(string.IsNullOrWhiteSpace(entry.Source));
            Assert.NotEqual(default, entry.Timestamp);
        }
    }

    [ContractFact]
    public async Task OpenAiApiKeyCheck_WithValidKey_VerifiesModelsAndEnabledProtection()
    {
        var result = await _fixture.OpenAiClient.CheckApiKeyAsync(_fixture.ApiKey);

        Assert.Equal(DiagnosticOutcome.Passed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.None, result.Check.FailureKind);
        Assert.True(result.Models.IsSuccess);
        var models = result.Models.Value!;
        Assert.Equal("list", models.Object);
        Assert.NotEmpty(models.Data);
        Assert.Equal(
            models.Data.Select(model => model.Id).OrderBy(id => id, StringComparer.Ordinal),
            models.Data.Select(model => model.Id));
        Assert.Contains(
            models.Data,
            model => model.Object == "model" &&
                     model.OwnedBy == "google" &&
                     model.Created == 1700000000 &&
                     !string.IsNullOrWhiteSpace(model.Id));
        Assert.DoesNotContain(_fixture.ApiKey.Reveal(), result.ToString());
    }

    [ContractFact]
    public async Task OpenAiAuthentication_WithInvalidKey_ReturnsInvalidCredentials()
    {
        var discovery = await _fixture.OpenAiClient.DiscoverModelsAsync(
            new SecretValue("sk-gemini-invalid-contract-key"));
        var keyCheck = await _fixture.OpenAiClient.CheckApiKeyAsync(
            new SecretValue("sk-gemini-invalid-contract-key"));

        Assert.False(discovery.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, discovery.Check.FailureKind);
        Assert.Equal(401, discovery.Check.HttpStatusCode);
        Assert.Equal(DiagnosticOutcome.Failed, keyCheck.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, keyCheck.Check.FailureKind);
    }

    [ContractFact]
    public async Task ChatCompletions_RejectsInvalidCredentialsAndInvalidModelWithoutGeneration()
    {
        var request = new ChatCompletionRequest(
            "contract-test-nonexistent-model",
            [new ChatCompletionMessage("user", "hello")]);

        var unauthorized = await _fixture.OpenAiClient.CreateChatCompletionAsync(
            new SecretValue("sk-gemini-invalid-contract-key"),
            request);
        var invalidModel = await _fixture.OpenAiClient.CreateChatCompletionAsync(
            _fixture.ApiKey,
            request);

        Assert.False(unauthorized.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, unauthorized.Check.FailureKind);
        Assert.Equal(401, unauthorized.Check.HttpStatusCode);

        Assert.False(invalidModel.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.InvalidRequest, invalidModel.Check.FailureKind);
        Assert.Equal(400, invalidModel.Check.HttpStatusCode);
        Assert.False(string.IsNullOrWhiteSpace(invalidModel.Check.Summary));
        Assert.False(string.IsNullOrWhiteSpace(invalidModel.Check.NextStep));
        Assert.DoesNotContain(_fixture.ApiKey.Reveal(), invalidModel.ToString());
    }
}
