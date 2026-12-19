using System.Security.Cryptography;
using System.Text;

namespace BiblicalExegesisMcp.Server.Auth;

public sealed class OAuthOptions
{
    public bool Enabled { get; init; }
    public string Issuer { get; init; } = "http://localhost:8080";
    public string RegistrationMode { get; init; } = "open"; // open | invite_only | closed
    public byte[] SigningKey { get; init; } = [];
    public int AccessTokenMinutes { get; init; } = 60;
    public int RefreshTokenDays { get; init; } = 30;
    public string? BootstrapInviteCode { get; init; }
    public string? BootstrapAdminEmail { get; init; }
    public string? BootstrapAdminPassword { get; init; }

    public bool AllowsRegistration => RegistrationMode is "open" or "invite_only";
    public bool RequiresInvite => RegistrationMode == "invite_only";

    public static OAuthOptions FromConfiguration(IConfiguration configuration)
    {
        string? Get(string key) => configuration[key] ?? Environment.GetEnvironmentVariable(key);

        var enabledRaw = Get("OAUTH_ENABLED");
        bool enabled = string.Equals(enabledRaw?.Trim(), "true", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(enabledRaw?.Trim(), "1", StringComparison.Ordinal);

        var domain = Get("MCP_DOMAIN");
        var issuerRaw = Get("OAUTH_ISSUER");
        string issuer;
        if (!string.IsNullOrWhiteSpace(issuerRaw))
        {
            issuer = issuerRaw.Trim().TrimEnd('/');
        }
        else if (!string.IsNullOrWhiteSpace(domain) && !domain.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            issuer = $"https://{domain.Trim().TrimEnd('/')}";
        }
        else
        {
            issuer = "http://localhost:8080";
        }

        var regMode = (Get("OAUTH_REGISTRATION_MODE") ?? "open").Trim().ToLowerInvariant();
        if (regMode is not ("open" or "invite_only" or "closed"))
            regMode = "open";

        var secretRaw = Get("OAUTH_SIGNING_SECRET");
        if (string.IsNullOrWhiteSpace(secretRaw))
            secretRaw = Get("MCP_API_KEY");
        if (string.IsNullOrWhiteSpace(secretRaw))
            secretRaw = "dev-ephemeral-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

        // Derive a dedicated 32-byte HS256 signing key using domain separation
        var signingKey = SHA256.HashData(Encoding.UTF8.GetBytes($"biblical-exegesis-mcp-oauth-hs256:{secretRaw}"));

        int accessMin = int.TryParse(Get("OAUTH_ACCESS_TOKEN_MINUTES"), out var am) && am > 0 ? am : 60;
        int refreshDays = int.TryParse(Get("OAUTH_REFRESH_TOKEN_DAYS"), out var rd) && rd > 0 ? rd : 30;

        return new OAuthOptions
        {
            Enabled = enabled,
            Issuer = issuer,
            RegistrationMode = regMode,
            SigningKey = signingKey,
            AccessTokenMinutes = accessMin,
            RefreshTokenDays = refreshDays,
            BootstrapInviteCode = string.IsNullOrWhiteSpace(Get("OAUTH_INVITE_CODE")) ? null : Get("OAUTH_INVITE_CODE")!.Trim(),
            BootstrapAdminEmail = string.IsNullOrWhiteSpace(Get("OAUTH_ADMIN_EMAIL")) ? null : Get("OAUTH_ADMIN_EMAIL")!.Trim(),
            BootstrapAdminPassword = string.IsNullOrWhiteSpace(Get("OAUTH_ADMIN_PASSWORD")) ? null : Get("OAUTH_ADMIN_PASSWORD")!.Trim()
        };
    }

    public string ResolveIssuerForRequest(HttpRequest request)
    {
        if (!Issuer.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
            return Issuer;

        if (request.Host.HasValue)
            return $"{request.Scheme}://{request.Host.Value}".TrimEnd('/');
        return Issuer;
    }
}
