using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Contracts;

public interface IOpenAiApiClient
{
    Task<ApiResult<OpenAiModelList>> DiscoverModelsAsync(
        SecretValue apiKey,
        CancellationToken cancellationToken = default);

    Task<OpenAiApiKeyCheckResult> CheckApiKeyAsync(
        SecretValue apiKey,
        CancellationToken cancellationToken = default);

    Task<ApiResult<ChatCompletionResponse>> CreateChatCompletionAsync(
        SecretValue apiKey,
        ChatCompletionRequest request,
        CancellationToken cancellationToken = default);
}
