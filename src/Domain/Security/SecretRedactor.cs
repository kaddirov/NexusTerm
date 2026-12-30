using System.Text.RegularExpressions;

namespace NexusTerm.Domain.Security;

/// <summary>
/// Redacts sensitive secrets from log messages, crash reports, and session output
/// while preserving surrounding keys and context.
/// </summary>
public static class SecretRedactor
{
    private const string RedactedPlaceholder = "[REDACTED]";

    private static readonly TimeSpan _matchTimeout = TimeSpan.FromMilliseconds(200);

    private static readonly Regex _privateKeyBlockRegex = new(
        @"-----BEGIN [A-Z0-9 ]{0,32}PRIVATE KEY-----[\s\S]*?-----END [A-Z0-9 ]{0,32}PRIVATE KEY-----",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        _matchTimeout);

    private static readonly Regex _authorizationHeaderRegex = new(
        @"(\bAuthorization[""']?\s*[:=]\s*[""']?(?:Bearer|Basic)\s+)[^\s""',;]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        _matchTimeout);

    private static readonly Regex _keyValueSecretRegex = new(
        @"(?<prefix>\b(?:sudo_password|password|passwd|pwd|passphrase|api_key|apikey|secret|token)\b[""']?\s*[:=]\s*)(?:(?<dq>""(?:\\.|[^""\\])*"")|(?<sq>'(?:\\.|[^'\\])*')|\[REDACTED\]|[^\s""',;&}\]]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        _matchTimeout);

    private static readonly Regex _tokenPrefixRegex = new(
        @"\b(?:AKIA[0-9A-Z]{16}|ghp_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,})\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant,
        _matchTimeout);

    /// <summary>
    /// Masks known secret patterns in <paramref name="input"/> with <c>[REDACTED]</c>
    /// while preserving keys and non-sensitive context.
    /// </summary>
    /// <param name="input">The text to sanitize.</param>
    /// <returns>
    /// The original value if <paramref name="input"/> is null or empty; otherwise the redacted string.
    /// </returns>
    public static string Redact(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        string result = _privateKeyBlockRegex.Replace(input, RedactedPlaceholder);
        result = _authorizationHeaderRegex.Replace(result, "$1" + RedactedPlaceholder);
        result = _keyValueSecretRegex.Replace(result, ReplaceKeyValueMatch);
        result = _tokenPrefixRegex.Replace(result, RedactedPlaceholder);

        return result;
    }

    private static string ReplaceKeyValueMatch(Match match)
    {
        string prefix = match.Groups["prefix"].Value;

        if (match.Groups["dq"].Success)
        {
            return prefix + "\"" + RedactedPlaceholder + "\"";
        }

        if (match.Groups["sq"].Success)
        {
            return prefix + "'" + RedactedPlaceholder + "'";
        }

        return prefix + RedactedPlaceholder;
    }
}
