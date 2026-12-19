using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BiblicalExegesisMcp.Server.Auth;

public sealed record ValidatedAccessToken(
    Guid UserId,
    string Email,
    string DisplayName,
    string Role,
    string ClientId,
    string Scope,
    DateTimeOffset ExpiresAt);

public static class OAuthCrypto
{
    private const int Pbkdf2Iterations = 100_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    public static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"pbkdf2_sha256${Pbkdf2Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool VerifyPassword(string password, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(storedHash))
            return false;

        var parts = storedHash.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2_sha256")
            return false;

        if (!int.TryParse(parts[1], out var iterations) || iterations < 10_000)
            return false;

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    public static string GenerateOpaqueToken(int numBytes = 32)
        => Base64UrlEncode(RandomNumberGenerator.GetBytes(numBytes));

    public static string Sha256Hex(string input)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();

    /// <summary>
    /// Verifies OAuth 2.1 PKCE S256: Base64Url(SHA256(ASCII(code_verifier))) == code_challenge.
    /// </summary>
    public static bool VerifyPkceS256(string? codeVerifier, string? expectedChallenge)
    {
        if (string.IsNullOrWhiteSpace(codeVerifier) || string.IsNullOrWhiteSpace(expectedChallenge))
            return false;

        if (codeVerifier.Length < 43 || codeVerifier.Length > 128)
            return false;

        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        var computed = Base64UrlEncode(hash);
        return FixedTimeEquals(computed, expectedChallenge.Trim());
    }

    /// <summary>
    /// Creates a stateless HMAC-SHA256 signed CSRF token bound to the OAuth authorize request parameters
    /// so authentication works reliably even when cookies are blocked inside OAuth popups/webviews.
    /// </summary>
    public static string CreateCsrfToken(byte[] signingKey, string clientId, string redirectUri, string codeChallenge)
    {
        var exp = DateTimeOffset.UtcNow.AddMinutes(20).ToUnixTimeSeconds();
        var payload = $"{exp}|{clientId}|{redirectUri}|{codeChallenge}";
        var sig = ComputeHmacBase64Url(signingKey, $"csrf:{payload}");
        return $"{exp}.{sig}";
    }

    public static bool VerifyCsrfToken(byte[] signingKey, string? token, string clientId, string redirectUri, string codeChallenge)
    {
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var dot = token.IndexOf('.');
        if (dot <= 0)
            return false;

        if (!long.TryParse(token[..dot], out var exp))
            return false;

        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp)
            return false;

        var providedSig = token[(dot + 1)..];
        var payload = $"{exp}|{clientId}|{redirectUri}|{codeChallenge}";
        var expectedSig = ComputeHmacBase64Url(signingKey, $"csrf:{payload}");
        return FixedTimeEquals(providedSig, expectedSig);
    }

    public static string IssueAccessToken(
        byte[] signingKey,
        string issuer,
        string audience,
        Guid userId,
        string email,
        string displayName,
        string role,
        string clientId,
        string scope,
        int lifetimeMinutes)
    {
        var now = DateTimeOffset.UtcNow;
        var exp = now.AddMinutes(lifetimeMinutes);

        var headerJson = """{"alg":"HS256","typ":"JWT"}""";
        var payloadObj = new Dictionary<string, object>
        {
            ["iss"] = issuer,
            ["sub"] = userId.ToString("D"),
            ["aud"] = audience,
            ["email"] = email,
            ["name"] = displayName,
            ["role"] = role,
            ["client_id"] = clientId,
            ["scope"] = scope,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = exp.ToUnixTimeSeconds(),
            ["jti"] = Guid.NewGuid().ToString("N")
        };

        var headerB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson));
        var payloadB64 = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payloadObj));
        var signingInput = $"{headerB64}.{payloadB64}";
        var sigB64 = ComputeHmacBase64Url(signingKey, signingInput);
        return $"{signingInput}.{sigB64}";
    }

    public static ValidatedAccessToken? ValidateAccessToken(byte[] signingKey, string expectedIssuer, string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        var parts = token.Split('.');
        if (parts.Length != 3)
            return null;

        var signingInput = $"{parts[0]}.{parts[1]}";
        var expectedSig = ComputeHmacBase64Url(signingKey, signingInput);
        if (!FixedTimeEquals(parts[2], expectedSig))
            return null;

        try
        {
            var payloadBytes = Base64UrlDecode(parts[1]);
            using var doc = JsonDocument.Parse(payloadBytes);
            var root = doc.RootElement;

            var iss = root.TryGetProperty("iss", out var issEl) ? issEl.GetString() : null;
            if (string.IsNullOrEmpty(iss) || !string.Equals(iss.TrimEnd('/'), expectedIssuer.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                return null;

            if (!root.TryGetProperty("exp", out var expEl) || !expEl.TryGetInt64(out var expUnix))
                return null;

            var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expUnix);
            if (expiresAt <= DateTimeOffset.UtcNow)
                return null;

            var sub = root.TryGetProperty("sub", out var subEl) ? subEl.GetString() : null;
            if (!Guid.TryParse(sub, out var userId))
                return null;

            var email = root.TryGetProperty("email", out var emEl) ? emEl.GetString() ?? string.Empty : string.Empty;
            var name = root.TryGetProperty("name", out var nmEl) ? nmEl.GetString() ?? email : email;
            var role = root.TryGetProperty("role", out var rlEl) ? rlEl.GetString() ?? "user" : "user";
            var clientId = root.TryGetProperty("client_id", out var clEl) ? clEl.GetString() ?? string.Empty : string.Empty;
            var scope = root.TryGetProperty("scope", out var scEl) ? scEl.GetString() ?? "mcp:read" : "mcp:read";

            return new ValidatedAccessToken(userId, email, name, role, clientId, scope, expiresAt);
        }
        catch
        {
            return null;
        }
    }

    public static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Base64UrlDecode(string input)
    {
        var s = input.Replace('-', '+').Replace('_', '/');
        switch (s.Length % 4)
        {
            case 2: s += "=="; break;
            case 3: s += "="; break;
        }
        return Convert.FromBase64String(s);
    }

    public static bool FixedTimeEquals(string a, string b)
    {
        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }

    private static string ComputeHmacBase64Url(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }
}
