using System.Net;

namespace GeminiWeb2API.UnitTests.TestSupport;

internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri RequestUri,
    string? Authorization,
    string? Cookie,
    string? Body);

internal sealed class RecordingHttpMessageHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _responses = new();
    private readonly List<RecordedRequest> _requests = new();

    public IReadOnlyList<RecordedRequest> Requests => _requests;

    public RecordingHttpMessageHandler Enqueue(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responseFactory)
    {
        _responses.Enqueue(responseFactory);
        return this;
    }

    public RecordingHttpMessageHandler EnqueueResponse(
        HttpStatusCode statusCode,
        string body,
        string? contentType = "application/json")
    {
        return Enqueue((_, _) =>
        {
            var content = new StringContent(body);
            if (contentType is not null)
            {
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            }

            return Task.FromResult(new HttpResponseMessage(statusCode) { Content = content });
        });
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);
        var cookie = request.Headers.TryGetValues("Cookie", out var cookies)
            ? string.Join("; ", cookies)
            : null;

        _requests.Add(new RecordedRequest(
            request.Method,
            request.RequestUri!,
            request.Headers.Authorization?.ToString(),
            cookie,
            body));

        if (_responses.Count == 0)
        {
            throw new InvalidOperationException("The test handler received an unexpected HTTP request.");
        }

        return await _responses.Dequeue()(request, cancellationToken);
    }
}
