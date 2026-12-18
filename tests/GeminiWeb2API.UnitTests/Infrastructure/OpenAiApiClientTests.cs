using System.Net;
using System.Text.Json;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Domain.Server;
using GeminiWeb2API.Infrastructure.Api;
using GeminiWeb2API.UnitTests.TestSupport;
using Xunit;

namespace GeminiWeb2API.UnitTests.Infrastructure;

public sealed class OpenAiApiClientTests
{
    private const string ApiKey = "api-key-very-secret";
    private static readonly ServerEndpoint Endpoint = ServerEndpoint.Parse("http://127.0.0.1:18083");

    [Fact]
    public async Task DiscoverModelsAsync_ParsesAndSortsModelsAndUsesBearerOnly()
    {
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """
            {
              "object": "list",
              "data": [
                {"id":"gemini-z","object":"model","created":1700000000,"owned_by":"google","description":"Z model"},
                {"id":"gemini-a","object":"model","created":1700000001,"owned_by":"google","description":"A model"}
              ]
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.DiscoverModelsAsync(new SecretValue(ApiKey));

        Assert.True(result.IsSuccess);
        Assert.Equal("list", result.Value!.Object);
        Assert.Equal(["gemini-a", "gemini-z"], result.Value.Data.Select(m => m.Id).ToArray());
        Assert.Equal("A model", result.Value.Data[0].Description);
        Assert.Equal(1700000001, result.Value.Data[0].Created);
        Assert.Equal("google", result.Value.Data[0].OwnedBy);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/v1/models", request.RequestUri.AbsolutePath);
        Assert.Equal(string.Empty, request.RequestUri.Query);
        Assert.Equal($"Bearer {ApiKey}", request.Authorization);
        Assert.Null(request.Cookie);
        Assert.DoesNotContain(ApiKey, result.ToString());
    }

    [Fact]
    public async Task DiscoverModelsAsync_WithInvalidKey_ReturnsInvalidCredentialsWithoutLeakingKey()
    {
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.Unauthorized,
            $$$"""
            {"error":{"message":"Invalid API key. Echo {{{ApiKey}}}","type":"invalid_request_error","code":"invalid_api_key"}}
            """);
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.DiscoverModelsAsync(new SecretValue(ApiKey));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, result.Check.FailureKind);
        Assert.Equal(401, result.Check.HttpStatusCode);
        Assert.DoesNotContain(ApiKey, result.ToString());
        var request = Assert.Single(handler.Requests);
        Assert.Equal(string.Empty, request.RequestUri.Query);
        Assert.Equal($"Bearer {ApiKey}", request.Authorization);
        Assert.Null(request.Cookie);
    }

    [Fact]
    public async Task DiscoverModelsAsync_WhenResponseIsMalformed_ReturnsMalformedResponse()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.OK, """{"object":"list","data":[{"owned_by":"google"}]}"""));
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.DiscoverModelsAsync(new SecretValue(ApiKey));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.MalformedResponse, result.Check.FailureKind);
        Assert.Equal(200, result.Check.HttpStatusCode);
    }

    [Fact]
    public async Task DiscoverModelsAsync_WhenRequestTimesOut_ReturnsTimedOut()
    {
        var handler = new RecordingHttpMessageHandler().Enqueue(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable");
        });
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(
            httpClient,
            Endpoint,
            readOnlyRequestTimeout: TimeSpan.FromMilliseconds(25));

        var result = await client.DiscoverModelsAsync(new SecretValue(ApiKey));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.TimedOut, result.Check.FailureKind);
    }

    [Fact]
    public async Task CheckApiKeyAsync_WhenProtectionIsEnabled_ReusesModelsFromOneAuthenticatedRequest()
    {
        var handler = new RecordingHttpMessageHandler()
            .EnqueueResponse(
                HttpStatusCode.OK,
                """
                {"object":"list","data":[
                  {"id":"gemini-z","object":"model","created":1700000000,"owned_by":"google","description":"Z"},
                  {"id":"gemini-a","object":"model","created":1700000000,"owned_by":"google","description":"A"}
                ]}
                """)
            .EnqueueResponse(
                HttpStatusCode.Unauthorized,
                """{"error":{"message":"Invalid API key.","type":"invalid_request_error","code":"invalid_api_key"}}""");
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.CheckApiKeyAsync(new SecretValue(ApiKey));

        Assert.Equal(DiagnosticOutcome.Passed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.None, result.Check.FailureKind);
        Assert.True(result.Models.IsSuccess);
        Assert.Equal(["gemini-a", "gemini-z"], result.Models.Value!.Data.Select(m => m.Id).ToArray());
        Assert.Equal(2, handler.Requests.Count);

        var authenticated = handler.Requests[0];
        Assert.Equal(HttpMethod.Get, authenticated.Method);
        Assert.Equal("/v1/models", authenticated.RequestUri.AbsolutePath);
        Assert.Equal(string.Empty, authenticated.RequestUri.Query);
        Assert.Equal($"Bearer {ApiKey}", authenticated.Authorization);
        Assert.Null(authenticated.Cookie);

        var unauthenticated = handler.Requests[1];
        Assert.Equal(HttpMethod.Get, unauthenticated.Method);
        Assert.Equal("/v1/models", unauthenticated.RequestUri.AbsolutePath);
        Assert.Equal(string.Empty, unauthenticated.RequestUri.Query);
        Assert.Null(unauthenticated.Authorization);
        Assert.Null(unauthenticated.Cookie);
    }

    [Fact]
    public async Task CheckApiKeyAsync_WhenUnauthenticatedModelsRequestSucceeds_ReturnsAuthenticationDisabledWarning()
    {
        const string modelsJson =
            """{"object":"list","data":[{"id":"gemini-a","object":"model","created":1700000000,"owned_by":"google","description":"A"}]}""";
        var handler = new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.OK, modelsJson)
            .EnqueueResponse(HttpStatusCode.OK, modelsJson);
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.CheckApiKeyAsync(new SecretValue(ApiKey));

        Assert.Equal(DiagnosticOutcome.Warning, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.AuthenticationDisabled, result.Check.FailureKind);
        Assert.Contains("not verified", result.Check.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.True(result.Models.IsSuccess);
        Assert.Single(result.Models.Value!.Data);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Null(handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task CheckApiKeyAsync_WhenKeyIsRejected_DoesNotRunUnauthenticatedProbe()
    {
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.Unauthorized,
            """{"error":{"message":"Invalid API key.","type":"invalid_request_error","code":"invalid_api_key"}}""");
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.CheckApiKeyAsync(new SecretValue(ApiKey));

        Assert.Equal(DiagnosticOutcome.Failed, result.Check.Outcome);
        Assert.Equal(DiagnosticFailureKind.InvalidCredentials, result.Check.FailureKind);
        Assert.False(result.Models.IsSuccess);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task CreateChatCompletionAsync_SendsExpectedNonStreamingPayloadAndParsesResponse()
    {
        const string apiKey = "chat-secret-key";
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.OK,
            """
            {
              "id": "chatcmpl-123",
              "object": "chat.completion",
              "created": 1700000100,
              "model": "gemini-a",
              "choices": [
                {
                  "index": 0,
                  "message": {"role": "assistant", "content": "hello", "reasoning_content": "thinking"},
                  "finish_reason": "stop"
                }
              ],
              "usage": {"prompt_tokens": 3, "completion_tokens": 2, "total_tokens": 5}
            }
            """);
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);
        var requestBody = new ChatCompletionRequest(
            "gemini-a",
            [new ChatCompletionMessage("user", "hello")]);

        var result = await client.CreateChatCompletionAsync(
            new SecretValue(apiKey),
            requestBody);

        Assert.True(result.IsSuccess);
        var completion = result.Value!;
        Assert.Equal("chatcmpl-123", completion.Id);
        Assert.Equal("chat.completion", completion.Object);
        Assert.Equal("gemini-a", completion.Model);
        var choice = Assert.Single(completion.Choices);
        Assert.Equal("assistant", choice.Message.Role);
        Assert.Equal("hello", choice.Message.Content);
        Assert.Equal("thinking", choice.Message.ReasoningContent);
        Assert.Equal("stop", choice.FinishReason);
        Assert.Equal(3, completion.Usage!.PromptTokens);
        Assert.Equal(2, completion.Usage.CompletionTokens);
        Assert.Equal(5, completion.Usage.TotalTokens);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/v1/chat/completions", request.RequestUri.AbsolutePath);
        Assert.Equal(string.Empty, request.RequestUri.Query);
        Assert.Equal($"Bearer {apiKey}", request.Authorization);
        Assert.Null(request.Cookie);
        Assert.NotNull(request.Body);

        using var json = JsonDocument.Parse(request.Body!);
        var root = json.RootElement;
        Assert.Equal("gemini-a", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());
        var message = Assert.Single(root.GetProperty("messages").EnumerateArray());
        Assert.Equal("user", message.GetProperty("role").GetString());
        Assert.Equal("hello", message.GetProperty("content").GetString());
        Assert.DoesNotContain(apiKey, result.ToString());
    }

    [Fact]
    public async Task CreateChatCompletionAsync_WhenRateLimited_ReturnsActionableRateLimitedFailure()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(
                HttpStatusCode.TooManyRequests,
                """{"error":{"message":"slot full","type":"rate_limit_exceeded","code":"ip_slot_full"}}"""));
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.CreateChatCompletionAsync(
            new SecretValue(ApiKey),
            new ChatCompletionRequest("gemini-a", [new ChatCompletionMessage("user", "hello")]));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.RateLimited, result.Check.FailureKind);
        Assert.Equal(429, result.Check.HttpStatusCode);
        Assert.Contains("slot full", result.Check.Summary);
        Assert.False(string.IsNullOrWhiteSpace(result.Check.NextStep));
    }

    [Fact]
    public async Task CreateChatCompletionAsync_WhenUpstreamFails_RedactsEchoedSecretAndReturnsUpstreamError()
    {
        var handler = new RecordingHttpMessageHandler().EnqueueResponse(
            HttpStatusCode.BadGateway,
            $$$"""{"error":{"message":"upstream error: echo {{{ApiKey}}}"}}""");
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.CreateChatCompletionAsync(
            new SecretValue(ApiKey),
            new ChatCompletionRequest("gemini-a", [new ChatCompletionMessage("user", "hello")]));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.UpstreamError, result.Check.FailureKind);
        Assert.Equal(502, result.Check.HttpStatusCode);
        Assert.Contains("[redacted]", result.Check.Summary);
        Assert.DoesNotContain(ApiKey, result.ToString());
    }

    [Fact]
    public async Task CreateChatCompletionAsync_WhenPromptIsEmpty_ReturnsInvalidRequestWithSanitizedDetail()
    {
        using var httpClient = new HttpClient(new RecordingHttpMessageHandler()
            .EnqueueResponse(HttpStatusCode.BadRequest, """{"error":{"message":"empty prompt"}}"""));
        var client = new OpenAiApiClient(httpClient, Endpoint);

        var result = await client.CreateChatCompletionAsync(
            new SecretValue(ApiKey),
            new ChatCompletionRequest("gemini-a", [new ChatCompletionMessage("user", "hello")]));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.InvalidRequest, result.Check.FailureKind);
        Assert.Equal(400, result.Check.HttpStatusCode);
        Assert.Contains("empty prompt", result.Check.Summary);
        Assert.DoesNotContain(ApiKey, result.ToString());
    }

    [Fact]
    public async Task CreateChatCompletionAsync_WhenLiveRequestTimesOut_UsesLiveTimeoutAndReturnsTimedOut()
    {
        var handler = new RecordingHttpMessageHandler().Enqueue(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("Unreachable");
        });
        using var httpClient = new HttpClient(handler);
        var client = new OpenAiApiClient(
            httpClient,
            Endpoint,
            readOnlyRequestTimeout: TimeSpan.FromSeconds(10),
            liveGenerationTimeout: TimeSpan.FromMilliseconds(25));

        var result = await client.CreateChatCompletionAsync(
            new SecretValue(ApiKey),
            new ChatCompletionRequest("gemini-a", [new ChatCompletionMessage("user", "hello")]));

        Assert.False(result.IsSuccess);
        Assert.Equal(DiagnosticFailureKind.TimedOut, result.Check.FailureKind);
    }
}
