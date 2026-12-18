using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using GeminiWeb2API.Application.Contracts;
using GeminiWeb2API.Application.Models;
using GeminiWeb2API.Application.Services;
using GeminiWeb2API.Domain.Server;

namespace GeminiWeb2API.Infrastructure.Api;

/// <summary>
/// Read-only Admin API adapter. It uses bearer-token authentication without
/// creating a login session or accepting cookies, and never calls the endpoint
/// that returns the live API key.
/// </summary>
public sealed class AdminApiClient : IAdminApiClient
{
    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(5);

    private readonly HttpClient _httpClient;
    private readonly ServerEndpoint _endpoint;
    private readonly TimeSpan _requestTimeout;

    public AdminApiClient(
        HttpClient httpClient,
        ServerEndpoint endpoint,
        TimeSpan? requestTimeout = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _requestTimeout = requestTimeout ?? DefaultRequestTimeout;
        if (_requestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        }
    }

    public async Task<DiagnosticCheck> CheckAuthenticationAsync(
        SecretValue adminToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adminToken);

        var response = await SendAsync("admin/api/config", adminToken, cancellationToken)
            .ConfigureAwait(false);

        if (response.Failure is not null)
        {
            return response.Failure;
        }

        if (response.StatusCode == 200)
        {
            try
            {
                using var document = JsonDocument.Parse(response.Body);
                if (!TryReadAdminAuthFlag(document.RootElement, out var adminAuthEnabled))
                {
                    return MalformedResponse(200);
                }

                return adminAuthEnabled
                    ? DiagnosticCheck.Passed(
                        "Admin authentication is enabled and the supplied admin token was accepted.",
                        "No action is required.",
                        200)
                    : DiagnosticCheck.Warning(
                        DiagnosticFailureKind.AuthenticationDisabled,
                        "The Admin API is reachable, but admin authentication is disabled; the supplied admin token was not verified.",
                        "Configure a non-empty admin_token in the server configuration and restart it before relying on admin checks.",
                        200);
            }
            catch (JsonException)
            {
                return MalformedResponse(200);
            }
        }

        return MapHttpFailure(response.StatusCode, "Admin API");
    }

    public async Task<ApiResult<AdminStatsSnapshot>> GetStatsAsync(
        SecretValue adminToken,
        int hours = 24,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adminToken);
        if (hours <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(hours));
        }

        var path = $"admin/api/stats?hours={hours.ToString(CultureInfo.InvariantCulture)}";
        var response = await SendAsync(path, adminToken, cancellationToken).ConfigureAwait(false);

        if (response.Failure is not null)
        {
            return ApiResult<AdminStatsSnapshot>.Failure(response.Failure);
        }

        if (response.StatusCode != 200)
        {
            return ApiResult<AdminStatsSnapshot>.Failure(
                MapHttpFailure(response.StatusCode, "Admin stats"));
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            if (!TryParseStats(document.RootElement, adminToken, out var stats))
            {
                return ApiResult<AdminStatsSnapshot>.Failure(MalformedResponse(200));
            }

            return ApiResult<AdminStatsSnapshot>.Success(stats!);
        }
        catch (JsonException)
        {
            return ApiResult<AdminStatsSnapshot>.Failure(MalformedResponse(200));
        }
    }

    public async Task<ApiResult<AdminLogsSnapshot>> GetLogsAsync(
        SecretValue adminToken,
        int tail = 100,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adminToken);
        if (tail is <= 0 or > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(tail), "Tail must be between 1 and 1000.");
        }

        var path = $"admin/api/logs?tail={tail.ToString(CultureInfo.InvariantCulture)}";
        var response = await SendAsync(path, adminToken, cancellationToken).ConfigureAwait(false);

        if (response.Failure is not null)
        {
            return ApiResult<AdminLogsSnapshot>.Failure(response.Failure);
        }

        if (response.StatusCode != 200)
        {
            return ApiResult<AdminLogsSnapshot>.Failure(
                MapHttpFailure(response.StatusCode, "Admin logs"));
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            if (!TryParseLogs(document.RootElement, adminToken, out var logs))
            {
                return ApiResult<AdminLogsSnapshot>.Failure(MalformedResponse(200));
            }

            return ApiResult<AdminLogsSnapshot>.Success(logs!);
        }
        catch (JsonException)
        {
            return ApiResult<AdminLogsSnapshot>.Failure(MalformedResponse(200));
        }
    }

    private async Task<AdminHttpResponse> SendAsync(
        string relativePath,
        SecretValue adminToken,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_endpoint.BaseUri, relativePath));
        try
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken.Reveal());
        }
        catch (FormatException)
        {
            return new AdminHttpResponse(
                0,
                string.Empty,
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.InvalidCredentials,
                    "The supplied admin token cannot be represented as an HTTP bearer credential.",
                    "Check the admin token for control characters or unexpected whitespace."));
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_requestTimeout);

        try
        {
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token).ConfigureAwait(false);

            var body = response.Content is null
                ? string.Empty
                : await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);

            return new AdminHttpResponse((int)response.StatusCode, body, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AdminHttpResponse(
                0,
                string.Empty,
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.TimedOut,
                    "The Admin API request did not complete in time.",
                    "Verify that the Go server is responsive, then retry."));
        }
        catch (HttpRequestException)
        {
            return new AdminHttpResponse(
                0,
                string.Empty,
                DiagnosticCheck.Failed(
                    DiagnosticFailureKind.ServerUnreachable,
                    "The Admin API could not be reached at the configured endpoint.",
                    "Confirm the server is running at the expected loopback address and port."));
        }
    }

    private static bool TryReadAdminAuthFlag(JsonElement root, out bool adminAuthEnabled)
    {
        adminAuthEnabled = false;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("deploy", out var deploy) ||
            deploy.ValueKind != JsonValueKind.Object ||
            !deploy.TryGetProperty("admin_auth", out var flag))
        {
            return false;
        }

        if (flag.ValueKind == JsonValueKind.True)
        {
            adminAuthEnabled = true;
            return true;
        }

        return flag.ValueKind == JsonValueKind.False;
    }

    private static bool TryParseStats(
        JsonElement root,
        SecretValue adminToken,
        out AdminStatsSnapshot? stats)
    {
        stats = null;
        if (root.ValueKind != JsonValueKind.Object ||
            !TryGetInt32(root, "window_hours", out var windowHours) ||
            !TryGetInt64(root, "total_requests", out var totalRequests) ||
            !TryGetInt64(root, "success", out var success) ||
            !TryGetInt64(root, "failures", out var failures) ||
            !TryGetDouble(root, "success_rate", out var successRate) ||
            !TryGetInt64(root, "avg_ms", out var avgMs) ||
            !TryGetInt64(root, "prompt_tokens", out var promptTokens) ||
            !TryGetInt64(root, "output_tokens", out var outputTokens))
        {
            return false;
        }

        if (!TryParseErrorBreakdown(root, adminToken, out var errorBreakdown) ||
            !TryParseByModel(root, out var byModel) ||
            !TryParseByProxy(root, out var byProxy))
        {
            return false;
        }

        stats = new AdminStatsSnapshot(
            windowHours,
            totalRequests,
            success,
            failures,
            successRate,
            avgMs,
            promptTokens,
            outputTokens,
            errorBreakdown,
            byModel,
            byProxy);
        return true;
    }

    private static bool TryParseErrorBreakdown(
        JsonElement root,
        SecretValue adminToken,
        out IReadOnlyList<AdminErrorBreakdown> items)
    {
        items = [];
        if (!TryGetOptionalArray(root, "error_breakdown", out var array))
        {
            return false;
        }

        if (array is null)
        {
            return true;
        }

        var parsed = new List<AdminErrorBreakdown>();
        foreach (var item in array.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !TryGetString(item, "kind", out var kind) ||
                !TryGetInt64(item, "count", out var count) ||
                !TryGetString(item, "sample", out var sample))
            {
                return false;
            }

            parsed.Add(new AdminErrorBreakdown(
                kind,
                count,
                SensitiveDataRedactor.Redact(sample, adminToken)));
        }

        items = parsed;
        return true;
    }

    private static bool TryParseByModel(
        JsonElement root,
        out IReadOnlyList<AdminModelStats> items)
    {
        items = [];
        if (!TryGetOptionalArray(root, "by_model", out var array))
        {
            return false;
        }

        if (array is null)
        {
            return true;
        }

        var parsed = new List<AdminModelStats>();
        foreach (var item in array.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !TryGetString(item, "model", out var model) ||
                !TryGetInt64(item, "requests", out var requests) ||
                !TryGetInt64(item, "success", out var success) ||
                !TryGetInt64(item, "avg_ms", out var avgMs) ||
                !TryGetInt64(item, "prompt_tokens", out var promptTokens) ||
                !TryGetInt64(item, "output_tokens", out var outputTokens))
            {
                return false;
            }

            parsed.Add(new AdminModelStats(
                model,
                requests,
                success,
                avgMs,
                promptTokens,
                outputTokens));
        }

        items = parsed;
        return true;
    }

    private static bool TryParseByProxy(
        JsonElement root,
        out IReadOnlyList<AdminProxyStats> items)
    {
        items = [];
        if (!TryGetOptionalArray(root, "by_proxy", out var array))
        {
            return false;
        }

        if (array is null)
        {
            return true;
        }

        var parsed = new List<AdminProxyStats>();
        foreach (var item in array.Value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !TryGetString(item, "proxy", out var proxy) ||
                !TryGetInt64(item, "requests", out var requests) ||
                !TryGetInt64(item, "success", out var success) ||
                !TryGetInt64(item, "avg_ms", out var avgMs))
            {
                return false;
            }

            parsed.Add(new AdminProxyStats(proxy, requests, success, avgMs));
        }

        items = parsed;
        return true;
    }

    private static bool TryParseLogs(
        JsonElement root,
        SecretValue adminToken,
        out AdminLogsSnapshot? logs)
    {
        logs = null;
        if (root.ValueKind != JsonValueKind.Object ||
            !TryGetInt32(root, "total", out var total) ||
            !root.TryGetProperty("items", out var itemsElement) ||
            itemsElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var parsed = new List<AdminLogEntry>();
        foreach (var item in itemsElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !TryGetInt64(item, "id", out var id) ||
                !TryGetDateTimeOffset(item, "ts", out var timestamp) ||
                !TryGetString(item, "time", out var time) ||
                !TryGetString(item, "level", out var level) ||
                !TryGetString(item, "source", out var source) ||
                !TryGetString(item, "message", out var message) ||
                !TryGetString(item, "raw", out var raw))
            {
                return false;
            }

            parsed.Add(new AdminLogEntry(
                id,
                timestamp,
                time,
                level,
                source,
                SensitiveDataRedactor.Redact(message, adminToken),
                SensitiveDataRedactor.Redact(raw, adminToken)));
        }

        logs = new AdminLogsSnapshot(total, parsed);
        return true;
    }

    private static bool TryGetOptionalArray(
        JsonElement root,
        string propertyName,
        out JsonElement? array)
    {
        array = null;
        if (!root.TryGetProperty(propertyName, out var element))
        {
            return false;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        array = element;
        return true;
    }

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

    private static bool TryGetDouble(JsonElement parent, string propertyName, out double value)
    {
        value = 0;
        return parent.TryGetProperty(propertyName, out var element) &&
               element.ValueKind == JsonValueKind.Number &&
               element.TryGetDouble(out value);
    }

    private static bool TryGetDateTimeOffset(
        JsonElement parent,
        string propertyName,
        out DateTimeOffset value)
    {
        value = default;
        return parent.TryGetProperty(propertyName, out var element) &&
               element.ValueKind == JsonValueKind.String &&
               element.TryGetDateTimeOffset(out value);
    }

    private static DiagnosticCheck MalformedResponse(int statusCode) =>
        DiagnosticCheck.Failed(
            DiagnosticFailureKind.MalformedResponse,
            "The Admin API returned a response that does not match the verified v4.37.0 contract.",
            "Verify the Go server version and check the server logs for unexpected responses.",
            statusCode);

    private static DiagnosticCheck MapHttpFailure(int statusCode, string operation)
    {
        return statusCode switch
        {
            401 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.InvalidCredentials,
                $"The supplied admin token was rejected by the {operation}.",
                "Verify the admin token against the running server configuration.",
                401),
            403 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.InvalidCredentials,
                $"The {operation} refused the supplied admin token.",
                "Verify the admin token against the running server configuration.",
                403),
            404 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.AdminApiUnavailable,
                $"The {operation} route was not found. The Admin API may be disabled or unavailable in this server version.",
                "Confirm admin_enabled is true for the server configuration and that the server version is supported.",
                404),
            429 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.RateLimited,
                $"The {operation} is rate limiting requests.",
                "Wait a moment before retrying.",
                429),
            >= 500 and <= 599 => DiagnosticCheck.Failed(
                DiagnosticFailureKind.ServerError,
                $"The {operation} returned HTTP {statusCode}.",
                "Review the Go server logs and retry after the server recovers.",
                statusCode),
            _ => DiagnosticCheck.Failed(
                DiagnosticFailureKind.UnexpectedHttpStatus,
                $"The {operation} returned unexpected HTTP {statusCode}.",
                "Verify the Go server version and server logs.",
                statusCode)
        };
    }

    private sealed record AdminHttpResponse(
        int StatusCode,
        string Body,
        DiagnosticCheck? Failure);
}
