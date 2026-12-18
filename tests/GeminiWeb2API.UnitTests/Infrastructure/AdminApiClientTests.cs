using System.Net;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Api;
using GeminiWeb2API.UnitTests.TestSupport;
using Xunit;

namespace GeminiWeb2API.UnitTests.Infrastructure;

public sealed class AdminApiClientTests
{
    private const string AdminToken = "admin-token-very-secret";
    private static readonly ServerEndpoint Endpoint = ServerEndpoint.Parse("http://127.0.0.1:18083");

    [Fact]
    public async Task CheckAuthenticationAsync_WithEnabledAdminAuth_ReturnsPassedAndUsesBearerOnly()
    {
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"config":{},"models":["gemini-4-hydrogen"],"deploy":{"host":"127.0.0.1","port":8083,"db_path":"C:/db.sqlite","cookie_file":"","admin_auth":true,"api_key_locked":false}}""");
        using var httpClient = new HttpClient(handler);
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Passed, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.None, result.FailureKind);
        Assert.Equal(200, result.HttpStatusCode);
        Assert.DoesNotContain(AdminToken, result.ToString());
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/admin/api/config", request.RequestUri.AbsolutePath);
        Assert.Equal(string.Empty, request.RequestUri.Query);
        Assert.Equal($"Bearer {AdminToken}", request.Authorization);
        Assert.Null(request.Cookie);
    }

    [Fact]
    public async Task CheckAuthenticationAsync_WhenAdminAuthenticationIsDisabled_ReturnsWarning()
    {
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """{"config":{},"models":[],"deploy":{"admin_auth":false}}""");
        using var httpClient = new HttpClient(handler);
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Warning, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.AuthenticationDisabled, result.FailureKind);
        Assert.Contains("not verified", result.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(AdminToken, result.ToString());
    }

    [Fact]
    public async Task CheckAuthenticationAsync_WhenAdminTokenIsRejected_ReturnsInvalidCredentials()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.Unauthorized, """{"error":"unauthorized"}"""));
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Failed, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, result.FailureKind);
        Assert.Equal(401, result.HttpStatusCode);
        Assert.DoesNotContain(AdminToken, result.ToString());
    }

    [Fact]
    public async Task CheckAuthenticationAsync_WhenAdminRouteIsUnavailable_ReturnsAdminApiUnavailable()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.NotFound, """{"error":"not found"}"""));
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Failed, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.AdminApiUnavailable, result.FailureKind);
        Assert.Equal(404, result.HttpStatusCode);
    }

    [Fact]
    public async Task CheckAuthenticationAsync_WhenResponseIsMalformed_ReturnsMalformedResponse()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.OK, "not-json-with-admin-token-very-secret"));
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Failed, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.MalformedResponse, result.FailureKind);
        Assert.DoesNotContain(AdminToken, result.ToString());
    }

    [Fact]
    public async Task CheckAuthenticationAsync_WhenRequestTimesOut_ReturnsTimedOut()
    {
        var handler = new RecordingHttpMessageHandler().Enqueue(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable");
        });
        using var httpClient = new HttpClient(handler);
        var client = new AdminApiClient(httpClient, Endpoint, TimeSpan.FromMilliseconds(25));

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Failed, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.TimedOut, result.FailureKind);
    }

    [Fact]
    public async Task CheckAuthenticationAsync_WhenServerReturns500_ReturnsServerError()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.InternalServerError, """{"error":"boom"}"""));
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.CheckAuthenticationAsync(new SecretValue(AdminToken));

        Assert.Equal(DiagnosticOutcome.Failed, result.Outcome);
        Assert.Equal(DiagnosticFailureKind.ServerError, result.FailureKind);
        Assert.Equal(500, result.HttpStatusCode);
    }

    [Fact]
    public async Task GetStatsAsync_ParsesTypedFieldsAndRedactsSensitiveSamples()
    {
        const string apiKey = "sk-gemini-abcdef123456";
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.OK,
            $$"""
            {
              "window_hours": 6,
              "total_requests": 10,
              "success": 8,
              "failures": 2,
              "success_rate": 0.8,
              "avg_ms": 1234,
              "prompt_tokens": 50,
              "output_tokens": 75,
              "error_breakdown": [
                {"kind":"network","count":2,"sample":"admin {{AdminToken}} failed with {{apiKey}}"}
              ],
              "by_model": [
                {"model":"gemini-4-hydrogen","requests":10,"success":8,"avg_ms":1234,"prompt_tokens":50,"output_tokens":75}
              ],
              "by_proxy": [
                {"proxy":"(direct)","requests":10,"success":8,"avg_ms":1234}
              ]
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.GetStatsAsync(new SecretValue(AdminToken), hours: 6);

        Assert.True(result.IsSuccess);
        var stats = Assert.IsType<AdminStatsSnapshot>(result.Value);
        Assert.Equal(6, stats.WindowHours);
        Assert.Equal(10, stats.TotalRequests);
        Assert.Equal(8, stats.Success);
        Assert.Equal(2, stats.Failures);
        Assert.Equal(0.8, stats.SuccessRate, 3);
        Assert.Equal(1234, stats.AvgMs);
        Assert.Equal(50, stats.PromptTokens);
        Assert.Equal(75, stats.OutputTokens);
        var breakdown = Assert.Single(stats.ErrorBreakdown);
        Assert.Equal("network", breakdown.Kind);
        Assert.Equal(2, breakdown.Count);
        Assert.DoesNotContain(AdminToken, breakdown.Sample);
        Assert.DoesNotContain(apiKey, breakdown.Sample);
        var model = Assert.Single(stats.ByModel);
        Assert.Equal("gemini-4-hydrogen", model.Model);
        var proxy = Assert.Single(stats.ByProxy);
        Assert.Equal("(direct)", proxy.Proxy);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("/admin/api/stats", request.RequestUri.AbsolutePath);
        Assert.Equal("?hours=6", request.RequestUri.Query);
        Assert.Equal($"Bearer {AdminToken}", request.Authorization);
        Assert.Null(request.Cookie);
        Assert.DoesNotContain(AdminToken, result.ToString());
    }

    [Fact]
    public async Task GetLogsAsync_ParsesItemsAndRedactsSecretsBeforeReturningThem()
    {
        const string apiKey = "sk-gemini-abcdef123456";
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.OK,
            $$"""
            {
              "total": 1,
              "items": [
                {
                  "id": 7,
                  "ts": "2026-12-18T10:00:00Z",
                  "time": "10:00:00",
                  "level": "ERROR",
                  "source": "general",
                  "message": "request failed for {{AdminToken}}",
                  "raw": "[ERROR] Bearer {{AdminToken}} ?token={{AdminToken}} {{apiKey}}"
                }
              ]
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.GetLogsAsync(new SecretValue(AdminToken), tail: 50);

        Assert.True(result.IsSuccess);
        var logs = Assert.IsType<AdminLogsSnapshot>(result.Value);
        Assert.Equal(1, logs.Total);
        var item = Assert.Single(logs.Items);
        Assert.Equal(7, item.Id);
        Assert.Equal(DateTimeOffset.Parse("2026-12-18T10:00:00Z"), item.Timestamp);
        Assert.Equal("10:00:00", item.Time);
        Assert.Equal("ERROR", item.Level);
        Assert.Equal("general", item.Source);
        Assert.DoesNotContain(AdminToken, item.Message);
        Assert.DoesNotContain(AdminToken, item.Raw);
        Assert.DoesNotContain(apiKey, item.Raw);
        Assert.Contains("[redacted]", item.Message);
        Assert.DoesNotContain(AdminToken, result.ToString());

        var request = Assert.Single(handler.Requests);
        Assert.Equal("/admin/api/logs", request.RequestUri.AbsolutePath);
        Assert.Equal("?tail=50", request.RequestUri.Query);
        Assert.Equal($"Bearer {AdminToken}", request.Authorization);
        Assert.Null(request.Cookie);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, DiagnosticFailureKind.InvalidCredentials)]
    [InlineData(HttpStatusCode.NotFound, DiagnosticFailureKind.AdminApiUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, DiagnosticFailureKind.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, DiagnosticFailureKind.ServerError)]
    public async Task GetStatsAsync_MapsHttpErrorsToActionableFailures(
        HttpStatusCode statusCode,
        DiagnosticFailureKind expectedKind)
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(statusCode, """{"error":"failure"}"""));
        var client = new AdminApiClient(httpClient, Endpoint);

        var result = await client.GetStatsAsync(new SecretValue(AdminToken));

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedKind, result.Check.FailureKind);
        Assert.Equal((int)statusCode, result.Check.HttpStatusCode);
        Assert.DoesNotContain(AdminToken, result.ToString());
    }
}
