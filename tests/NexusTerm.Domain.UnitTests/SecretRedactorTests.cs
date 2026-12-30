using NexusTerm.Domain.Security;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public class SecretRedactorTests
{
    [Fact]
    public void Redact_NullOrEmpty_ReturnsInputAsIs()
    {
        Assert.Null(SecretRedactor.Redact(null!));
        Assert.Equal(string.Empty, SecretRedactor.Redact(string.Empty));
    }

    [Fact]
    public void Redact_SafeText_LeavesUntouched()
    {
        const string input = "Connected to prod-web-01.example.com:22 as deploy (uptime 42 days, load 0.15)";
        Assert.Equal(input, SecretRedactor.Redact(input));
    }

    [Theory]
    [InlineData("password=supersecret", "password=[REDACTED]")]
    [InlineData("PASSWORD = myPass123", "PASSWORD = [REDACTED]")]
    [InlineData("passwd: rootpass", "passwd: [REDACTED]")]
    [InlineData("pwd=toor", "pwd=[REDACTED]")]
    [InlineData("secret=top_secret_val", "secret=[REDACTED]")]
    [InlineData("token=abc123def456", "token=[REDACTED]")]
    [InlineData("api_key=sk_live_987654321", "api_key=[REDACTED]")]
    [InlineData("apikey: my-key-123", "apikey: [REDACTED]")]
    [InlineData("sudo_password=hunter2", "sudo_password=[REDACTED]")]
    [InlineData("passphrase=correct-horse-battery-staple", "passphrase=[REDACTED]")]
    public void Redact_KeyValueUnquoted_MasksValueAndPreservesKey(string input, string expected)
    {
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }

    [Theory]
    [InlineData("password=\"my secret value\"", "password=\"[REDACTED]\"")]
    [InlineData("password='single quoted'", "password='[REDACTED]'")]
    [InlineData("\"api_key\": \"abc-123-xyz\"", "\"api_key\": \"[REDACTED]\"")]
    [InlineData("'token': 'xyz-987'", "'token': '[REDACTED]'")]
    [InlineData("password=\"it's a secret\"", "password=\"[REDACTED]\"")]
    public void Redact_KeyValueQuoted_MasksValueAndPreservesQuotes(string input, string expected)
    {
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_QueryStringAndJson_PreservesSurroundingContext()
    {
        const string query = "GET https://example.com/api?api_key=secret123&page=2 HTTP/1.1";
        Assert.Equal(
            "GET https://example.com/api?api_key=[REDACTED]&page=2 HTTP/1.1",
            SecretRedactor.Redact(query));

        const string json = "{\"user\":\"admin\",\"password\":\"p@ssw0rd\",\"port\":22}";
        Assert.Equal(
            "{\"user\":\"admin\",\"password\":\"[REDACTED]\",\"port\":22}",
            SecretRedactor.Redact(json));
    }

    [Theory]
    [InlineData("Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.payload.sig", "Authorization: Bearer [REDACTED]")]
    [InlineData("authorization: basic dXNlcjpwYXNzd29yZA==", "authorization: basic [REDACTED]")]
    [InlineData("\"Authorization\": \"Bearer my-token-value\"", "\"Authorization\": \"Bearer [REDACTED]\"")]
    public void Redact_AuthorizationHeaders_MasksTokenAndPreservesScheme(string input, string expected)
    {
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_PrivateKeyBlock_MasksEntireBlock()
    {
        const string input =
            "Before\n" +
            "-----BEGIN RSA PRIVATE KEY-----\n" +
            "MIIEowIBAAKCAQEAtestkeymaterial123456\n" +
            "line2ofprivatekeymaterial\n" +
            "-----END RSA PRIVATE KEY-----\n" +
            "After";

        Assert.Equal("Before\n[REDACTED]\nAfter", SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_OpenSshPrivateKeyBlock_MasksEntireBlock()
    {
        const string input =
            "-----BEGIN OPENSSH PRIVATE KEY-----\r\n" +
            "b3BlbnNzaC1rZXktdjEAAAAABG5vbmU=\r\n" +
            "-----END OPENSSH PRIVATE KEY-----";

        Assert.Equal("[REDACTED]", SecretRedactor.Redact(input));
    }

    [Theory]
    [InlineData("aws=AKIAIOSFODNN7EXAMPLE", "aws=[REDACTED]")]
    [InlineData("key AKIA1234567890ABCDEF found", "key [REDACTED] found")]
    [InlineData("ghp_1234567890abcdefghij", "[REDACTED]")]
    [InlineData("github_pat_11ABCDEFG0_1234567890abcdef", "[REDACTED]")]
    public void Redact_TokenPrefixes_MasksKnownTokens(string input, string expected)
    {
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_MultipleSecretsInSingleLine_MasksAll()
    {
        const string input = "user=alice password=s3cr3t Authorization: Bearer tok123 AKIAIOSFODNN7EXAMPLE";
        const string expected = "user=alice password=[REDACTED] Authorization: Bearer [REDACTED] [REDACTED]";
        Assert.Equal(expected, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_SimilarNonSecretWords_LeavesUntouched()
    {
        const string input = "tokenizer: v2 passwordless: true secretariat: open";
        Assert.Equal(input, SecretRedactor.Redact(input));
    }

    [Fact]
    public void Redact_AlreadyRedacted_IsIdempotent()
    {
        const string input = "password=[REDACTED] Authorization: Bearer [REDACTED]";
        Assert.Equal(input, SecretRedactor.Redact(input));
    }
}
