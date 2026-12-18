namespace GeminiWeb2API.Application.Models;

public sealed record OpenAiModel(
    string Id,
    string Object,
    long Created,
    string OwnedBy,
    string Description);

public sealed record OpenAiModelList(
    string Object,
    IReadOnlyList<OpenAiModel> Data);

public sealed record OpenAiApiKeyCheckResult(
    ApiResult<OpenAiModelList> Models,
    DiagnosticCheck Check);

public sealed record ChatCompletionMessage(
    string Role,
    string Content);

public sealed record ChatCompletionRequest(
    string Model,
    IReadOnlyList<ChatCompletionMessage> Messages);

public sealed record ChatCompletionResponse(
    string Id,
    string Object,
    long Created,
    string Model,
    IReadOnlyList<ChatCompletionChoice> Choices,
    ChatCompletionUsage? Usage);

public sealed record ChatCompletionChoice(
    int Index,
    ChatCompletionAssistantMessage Message,
    string FinishReason);

public sealed record ChatCompletionAssistantMessage(
    string Role,
    string? Content,
    string? ReasoningContent);

public sealed record ChatCompletionUsage(
    long PromptTokens,
    long CompletionTokens,
    long TotalTokens);
