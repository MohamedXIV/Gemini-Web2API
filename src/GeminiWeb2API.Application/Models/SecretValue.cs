namespace GeminiWeb2API.Application.Models;

/// <summary>
/// Holds a credential value in memory without ever exposing it through ToString.
/// Callers must explicitly use <see cref="Reveal"/> only at the HTTP header boundary.
/// </summary>
public sealed class SecretValue
{
    private readonly string _value;

    public SecretValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A non-empty secret value is required.", nameof(value));
        }

        _value = value;
    }

    public string Reveal() => _value;

    public static SecretValue? FromOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : new SecretValue(value);

    public override string ToString() => "[redacted]";
}
