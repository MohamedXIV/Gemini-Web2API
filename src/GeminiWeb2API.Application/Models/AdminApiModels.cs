namespace GeminiWeb2API.Application.Models;

public sealed record AdminStatsSnapshot(
    int WindowHours,
    long TotalRequests,
    long Success,
    long Failures,
    double SuccessRate,
    long AvgMs,
    long PromptTokens,
    long OutputTokens,
    IReadOnlyList<AdminErrorBreakdown> ErrorBreakdown,
    IReadOnlyList<AdminModelStats> ByModel,
    IReadOnlyList<AdminProxyStats> ByProxy);

public sealed record AdminErrorBreakdown(
    string Kind,
    long Count,
    string Sample);

public sealed record AdminModelStats(
    string Model,
    long Requests,
    long Success,
    long AvgMs,
    long PromptTokens,
    long OutputTokens);

public sealed record AdminProxyStats(
    string Proxy,
    long Requests,
    long Success,
    long AvgMs);

public sealed record AdminLogsSnapshot(
    int Total,
    IReadOnlyList<AdminLogEntry> Items);

public sealed record AdminLogEntry(
    long Id,
    DateTimeOffset Timestamp,
    string Time,
    string Level,
    string Source,
    string Message,
    string Raw);
