namespace GeminiWeb2API.Application.Models;

/// <summary>
/// In-memory credentials supplied for a single diagnostic or API operation.
/// No credential value is persisted by this model.
/// </summary>
public sealed record ServerCredentials(
    SecretValue? AdminToken = null,
    SecretValue? ApiKey = null)
{
    public static ServerCredentials Empty { get; } = new();

    public bool HasAdminToken => AdminToken is not null;

    public bool HasApiKey => ApiKey is not null;

    public override string ToString() =>
        $"ServerCredentials {{ AdminToken = {Redact(AdminToken)}, ApiKey = {Redact(ApiKey)} }}";

    private static string Redact(SecretValue? value) =>
        value is null ? "(not set)" : "[redacted]";
}
