using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Infrastructure.Api;

/// <summary>
/// OpenAI-compatible adapter for model discovery and explicit chat completions.
/// Credentials are sent only in Authorization: Bearer headers, never in URLs.
/// </summary>
public sealed class OpenAiApiClient : IOpenAiApiClient
{
    private static readonly TimeSpan DefaultReadOnlyTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DefaultLiveGenerationTimeout = TimeSpan.FromSeconds(180);

    private readonly HttpClient _httpClient;
    private readonly ServerEndpoint _endpoint;
    private readonly TimeSpan _readOnlyRequestTimeout;
    private readonly TimeSpan _liveGenerationTimeout;

    public OpenAiApiClient(
        HttpClient httpClient,
        ServerEndpoint endpoint,
        TimeSpan? readOnlyRequestTimeout = null,
        TimeSpan? liveGenerationTimeout = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _readOnlyRequestTimeout = readOnlyRequestTimeout ?? DefaultReadOnlyTimeout;
        _liveGenerationTimeout = liveGenerationTimeout ?? DefaultLiveGenerationTimeout;

        if (_readOnlyRequestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(readOnlyRequestTimeout));
        }

        if (_liveGenerationTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(liveGenerationTimeout));
        }
    }

    public async Task<ApiResult<OpenAiModelList>> DiscoverModelsAsync(
        SecretValue apiKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(apiKey);
        return await RequestModelsAsync(apiKey, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OpenAiApiKeyCheckResult> CheckApiKeyAsync(
        SecretValue apiKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(apiKey);

        var models = await RequestModelsAsync(apiKey, cancellationToken).ConfigureAwait(false);
        if (!models.IsSuccess)
        {
            return new OpenAiApiKeyCheckResult(models, models.Check);
        }

        var probe = await SendAsync(
            HttpMethod.Get,
            "v1/models",
            apiKey: null,
            jsonBody: null,
            _readOnlyRequestTimeout,
            cancellationToken).ConfigureAwait(false);

        if (probe.Failure is not null)
        {
            var failure = probe.Failure;
            return new OpenAiApiKeyCheckResult(
                models,
                DiagnosticCheck.Failed(
                    failure.FailureKind,
                    $"The API key was accepted, but the unauthenticated API-key protection probe failed. {failure.Summary}",
                    failure.NextStep,
                    failure.HttpStatusCode));
        }

        if (probe.StatusCode is 401 or 403)
        {
            return new OpenAiApiKeyCheckResult(
                models,
                DiagnosticCheck.Passed(
                    "The supplied API key was accepted and API-key protection is enabled.",
                    "No action is required.",
                    200));
        }

        if (probe.StatusCode == 200)
        {
            return new OpenAiApiKeyCheckResult(
                models,
                DiagnosticCheck.Warning(
                    DiagnosticFailureKind.AuthenticationDisabled,
                    "The supplied API key was accepted, but /v1/models also allows unauthenticated requests; API-key protection is disabled and the key was not verified.",
                    "Configure a server API key and restart the Go server before relying on API-key authentication.",
                    200));
        }

        return new OpenAiApiKeyCheckResult(
            models,
            MapHttpFailure(probe.StatusCode, probe.Body, apiKey, "API-key protection probe"));
    }

    public async Task<ApiResult<ChatCompletionResponse>> CreateChatCompletionAsync(
        SecretValue apiKey,
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(apiKey);
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Model))
        {
            throw new ArgumentException("A model name is required.", nameof(request));
        }

        if (request.Messages is null || request.Messages.Count == 0)
        {
            throw new ArgumentException("At least one message is required.", nameof(request));
        }

        var payload = new Dictionary<string, object?>
        {
            ["model"] = request.Model,
            ["messages"] = request.Messages
                .Select(message => new Dictionary<string, string?>
                {
                    ["role"] = message.Role,
                    ["content"] = message.Content
                })
                .ToArray(),
            ["stream"] = false
        };
        var jsonBody = JsonSerializer.Serialize(payload);

        var response = await SendAsync(
            HttpMethod.Post,
            "v1/chat/completions",
            apiKey,
            jsonBody,
            _liveGenerationTimeout,
            cancellationToken).ConfigureAwait(false);

        if (response.Failure is not null)
        {
            return ApiResult<ChatCompletionResponse>.Failure(response.Failure);
        }

        if (response.StatusCode != 200)
        {
            return ApiResult<ChatCompletionResponse>.Failure(
                MapHttpFailure(response.StatusCode, response.Body, apiKey, "chat completion"));
        }

        try
        {
            if (!TryParseChatCompletion(response.Body, out var completion))
            {
                return ApiResult<ChatCompletionResponse>.Failure(MalformedResponse(200, "chat completion"));
            }

            return ApiResult<ChatCompletionResponse>.Success(completion!);
        }
        catch (JsonException)
        {
            return ApiResult<ChatCompletionResponse>.Failure(MalformedResponse(200, "chat completion"));
        }
    }

    private async Task<ApiResult<OpenAiModelList>> RequestModelsAsync(
        SecretValue apiKey,
        CancellationToken cancellationToken)
    {
        var response = await SendAsync(
            HttpMethod.Get,
            "v1/models",
            apiKey,
            jsonBody: null,
            _readOnlyRequestTimeout,
            cancellationToken).ConfigureAwait(false);

        if (response.Failure is not null)
        {
            return ApiResult<OpenAiModelList>.Failure(response.Failure);
        }

        if (response.StatusCode != 200)
        {
            return ApiResult<OpenAiModelList>.Failure(
                MapHttpFailure(response.StatusCode, response.Body, apiKey, "model discovery"));
        }

        try
        {
            if (!TryParseModels(response.Body, out var models))
            {
                return ApiResult<OpenAiModelList>.Failure(MalformedResponse(200, "model discovery"));
            }

            return ApiResult<OpenAiModelList>.Success(models!);
        }
        catch (JsonException)
        {
            return ApiResult<OpenAiModelList>.Failure(MalformedResponse(200, "model discovery"));
        }
    }

    private async Task<OpenAiHttpResponse> SendAsync(
        HttpMethod method,
        string relativePath,
        SecretValue? apiKey,
        string? jsonBody,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var request = new HttpRequestMessage(method, new Uri(_endpoint.BaseUri, relativePath));
        if (apiKey is not null)
        {
            try
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Reveal());
            }
            catch (FormatException)
            {
                return new OpenAiHttpResponse(
                    0,
                    string.Empty,
                    DiagnosticCheck.Failed(
                        DiagnosticFailureKind.InvalidCredentials,
                        "The supplied API key cannot be represented as an HTTP bearer credential.",
                        "Check the API key for control characters or unexpected whitespace."));
            }
        }

        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeoutSource.Token).ConfigureAwait(false);

            var body = response.Content is null
                ? string.Empty
                : await response.Content.ReadAsStringAsync(timeoutSource.Token).ConfigureAwait(false);

            return new OpenAiHttpResponse((int)response.StatusCode, body, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new OpenAiHttpResponse(
                0,
                string.Empty,
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.TimedOut,
                    "The OpenAI-compatible API request did not complete in time.",
                    "Verify that the Go server is responsive and retry when it is ready."));
        }
        catch (HttpRequestException)
        {
            return new OpenAiHttpResponse(
                0,
                string.Empty,
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.ServerUnreachable,
                    "The OpenAI-compatible API could not be reached at the configured endpoint.",
                    "Confirm the server is running at the expected loopback address and port."));
        }
    }

    private static bool TryParseModels(string body, out OpenAiModelList? models)
    {
        models = null;
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !TryGetString(root, "object", out var objectType) ||
            !string.Equals(objectType, "list", StringComparison.Ordinal) ||
            !root.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parsed = new List<OpenAiModel>();
        foreach (var item in data.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !TryGetString(item, "id", out var id) ||
                string.IsNullOrWhiteSpace(id) ||
                !TryGetString(item, "object", out var itemObject) ||
                !TryGetInt64(item, "created", out var created) ||
                !TryGetString(item, "owned_by", out var ownedBy) ||
                !TryGetString(item, "description", out var description))
            {
                return false;
            }

            parsed.Add(new OpenAiModel(id, itemObject, created, ownedBy, description));
        }

        var sorted = parsed
            .OrderBy(model => model.Id, StringComparer.Ordinal)
            .ToArray();
        models = new OpenAiModelList(objectType, sorted);
        return true;
    }

    private static bool TryParseChatCompletion(string body, out ChatCompletionResponse? completion)
    {
        completion = null;
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Object ||
            !TryGetString(root, "id", out var id) ||
            !TryGetString(root, "object", out var objectType) ||
            !TryGetInt64(root, "created", out var created) ||
            !TryGetString(root, "model", out var model) ||
            !root.TryGetProperty("choices", out var choicesElement) ||
            choicesElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var choices = new List<ChatCompletionChoice>();
        foreach (var choice in choicesElement.EnumerateArray())
        {
            if (choice.ValueKind != JsonValueKind.Object ||
                !TryGetInt32(choice, "index", out var index) ||
                !choice.TryGetProperty("message", out var messageElement) ||
                messageElement.ValueKind != JsonValueKind.Object ||
                !TryGetString(messageElement, "role", out var role) ||
                !TryGetOptionalString(messageElement, "content", out var content) ||
                !TryGetOptionalString(messageElement, "reasoning_content", out var reasoningContent) ||
                !TryGetString(choice, "finish_reason", out var finishReason))
            {
                return false;
            }

            choices.Add(new ChatCompletionChoice(
                index,
                new ChatCompletionAssistantMessage(role, content, reasoningContent),
                finishReason));
        }

        ChatCompletionUsage? usage = null;
        if (root.TryGetProperty("usage", out var usageElement) &&
            usageElement.ValueKind != JsonValueKind.Null)
        {
            if (usageElement.ValueKind != JsonValueKind.Object ||
                !TryGetInt64(usageElement, "prompt_tokens", out var promptTokens) ||
                !TryGetInt64(usageElement, "completion_tokens", out var completionTokens) ||
                !TryGetInt64(usageElement, "total_tokens", out var totalTokens))
            {
                return false;
            }

            usage = new ChatCompletionUsage(promptTokens, completionTokens, totalTokens);
        }

        completion = new ChatCompletionResponse(
            id,
            objectType,
            created,
            model,
            choices,
            usage);
        return true;
    }

    private static DiagnosticCheck MapHttpFailure(
        int statusCode,
        string body,
        SecretValue apiKey,
        string operation)
    {
        var detail = ReadSanitizedErrorDetail(body, apiKey);

        return statusCode switch
        {
            401 or 403 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.InvalidCredentials,
                $"The supplied API key was rejected by the {operation}.",
                "Verify the API key against the running Go server configuration.",
                statusCode),
            404 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.UnsupportedVersion,
                $"The OpenAI-compatible {operation} route was not found. This server version may not expose the verified route.",
                $"Confirm the Go server version is {ServerContractCatalog.PinnedVersion} or register the version before using it.",
                404),
            400 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.InvalidRequest,
                AppendDetail(
                    $"The server rejected the {operation} request as invalid.",
                    detail),
                "Verify the model name, message content, and request payload.",
                400),
            429 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.RateLimited,
                AppendDetail(
                    $"The {operation} was rate-limited by the server.",
                    detail),
                "Wait for an in-flight request to finish or reduce concurrency, then retry.",
                429),
            500 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.ServerError,
                AppendDetail(
                    $"The {operation} returned HTTP 500.",
                    detail),
                "Review the Go server logs and retry after the server recovers.",
                500),
            >= 502 and <= 599 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.UpstreamError,
                AppendDetail(
                    "The Go server could not complete the upstream request.",
                    detail),
                "Check upstream connectivity and the Go server logs, then retry later.",
                statusCode),
            _ => DiagnosticCheck.Failed(
                DiagnosticFailureKind.UnexpectedHttpStatus,
                AppendDetail(
                    $"The {operation} returned unexpected HTTP {statusCode}.",
                    detail),
                "Verify the Go server version and server logs.",
                statusCode)
        };
    }

    private static string ReadSanitizedErrorDetail(string body, SecretValue apiKey)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("error", out var errorElement))
            {
                return string.Empty;
            }

            string? message = null;
            if (errorElement.ValueKind == JsonValueKind.String)
            {
                message = errorElement.GetString();
            }
            else if (errorElement.ValueKind == JsonValueKind.Object &&
                     errorElement.TryGetProperty("message", out var messageElement) &&
                     messageElement.ValueKind == JsonValueKind.String)
            {
                message = messageElement.GetString();
            }

            return SensitiveDataRedactor.RedactAndTruncate(message, 200, apiKey);
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private static string AppendDetail(string summary, string detail) =>
        string.IsNullOrWhiteSpace(detail) ? summary : $"{summary} Detail: {detail}";

    private static DiagnosticCheck MalformedResponse(int statusCode, string operation) =>
        DiagnosticCheck.Failed(
            DiagnosticFailureKind.MalformedResponse,
            $"The {operation} response does not match the verified v{ServerContractCatalog.PinnedVersion} contract.",
            "Verify the Go server version and check the server logs for unexpected responses.",
            statusCode);

    private static bool TryGetString(JsonElement parent, string propertyName, out string value)
    {
        value = string.Empty;
        if (!parent.TryGetProperty(propertyName, out var element) ||
            element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = element.GetString() ?? string.Empty;
        return true;
    }

    private static bool TryGetOptionalString(
        JsonElement parent,
        string propertyName,
        out string? value)
    {
        value = null;
        if (!parent.TryGetProperty(propertyName, out var element) ||
            element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = element.GetString();
        return true;
    }

    private static bool TryGetInt32(JsonElement parent, string propertyName, out int value)
    {
        value = 0;
        return parent.TryGetProperty(propertyName, out var element) &&
               element.ValueKind == JsonValueKind.Number &&
               element.TryGetInt32(out value);
    }

    private static bool TryGetInt64(JsonElement parent, string propertyName, out long value)
    {
        value = 0;
        return parent.TryGetProperty(propertyName, out var element) &&
               element.ValueKind == JsonValueKind.Number &&
               element.TryGetInt64(out value);
    }

    private sealed record OpenAiHttpResponse(
        int StatusCode,
        string Body,
        DiagnosticCheck? Failure);
}
