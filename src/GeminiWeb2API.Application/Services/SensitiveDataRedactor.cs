using System.Text.RegularExpressions;
using GeminiWeb2API.Application.Models;

namespace GeminiWeb2API.Application.Services;

/// <summary>
/// Removes known secret values and common credential patterns from text that may
/// be shown in diagnostics or logs. Redaction happens before truncation.
/// </summary>
public static partial class SensitiveDataRedactor
{
    public const string Replacement = "[redacted]";

    public static string Redact(string? value, params SecretValue?[] secrets)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var redacted = value;
        foreach (var secret in secrets)
        {
            if (secret is null)
            {
                continue;
            }

            var raw = secret.Reveal();
            if (!string.IsNullOrEmpty(raw))
            {
                redacted = redacted.Replace(raw, Replacement, StringComparison.Ordinal);
            }
        }

        redacted = BearerPattern().Replace(redacted, $"Bearer {Replacement}");
        redacted = GeminiApiKeyPattern().Replace(redacted, Replacement);
        redacted = QueryParameterPattern().Replace(redacted, match => $"{match.Groups[1].Value}{Replacement}");
        redacted = CookiePattern().Replace(redacted, match => $"{match.Groups[1].Value}{Replacement}");
        return redacted;
    }

    public static string RedactAndTruncate(
        string? value,
        int maxLength,
        params SecretValue?[] secrets)
    {
        if (maxLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLength));
        }

        var redacted = Redact(value, secrets);
        return redacted.Length <= maxLength ? redacted : redacted[..maxLength];
    }

    [GeneratedRegex(@"\bBearer\s+[^\s,;]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    [GeneratedRegex(@"\bsk-gemini-[A-Za-z0-9_-]+", RegexOptions.CultureInvariant)]
    private static partial Regex GeminiApiKeyPattern();

    [GeneratedRegex(
        @"((?:^|[?&\s])(?:token|key|api_key|admin_token)=)[^&\s]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QueryParameterPattern();

    [GeneratedRegex(
        @"((?:gemini_admin_session|__Secure-[A-Za-z0-9_-]+|SID|HSID|SSID|APISID|SAPISID)=)[^;\s]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CookiePattern();
}
