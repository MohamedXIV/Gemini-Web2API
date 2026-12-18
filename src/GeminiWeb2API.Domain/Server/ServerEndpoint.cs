namespace GeminiWeb2API.Domain.Server;

public sealed record ServerEndpoint
{
    private ServerEndpoint(Uri baseUri)
    {
        BaseUri = baseUri;
    }

    public Uri BaseUri { get; }

    public bool IsLoopback => BaseUri.IsLoopback;

    public static ServerEndpoint Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A server endpoint is required.", nameof(value));
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("The server endpoint must be an absolute URI.", nameof(value));
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Only HTTP and HTTPS endpoints are supported.", nameof(value));
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new ArgumentException("Credentials must not be embedded in the server endpoint.", nameof(value));
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("Query strings and fragments are not valid in a server base endpoint.", nameof(value));
        }

        var normalized = uri.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
            ? uri
            : new Uri(uri.AbsoluteUri + "/", UriKind.Absolute);

        return new ServerEndpoint(normalized);
    }

    public override string ToString() => BaseUri.ToString().TrimEnd('/');
}
