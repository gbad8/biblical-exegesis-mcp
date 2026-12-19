using System.Security.Cryptography;
using System.Text;
using BiblicalExegesisMcp.Infrastructure.Repositories;
using BiblicalExegesisMcp.Server.Auth;
using BiblicalExegesisMcp.Server.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BiblicalExegesisMcp.Tests;

public sealed class Bloco4OAuthTests
{
    [Fact]
    public void OAuthCrypto_HashesAndVerifiesPasswordsPkceJwtAndCsrf()
    {
        // Password PBKDF2-SHA256
        var hash = OAuthCrypto.HashPassword("SolaScriptura#2026");
        Assert.StartsWith("pbkdf2_sha256$100000$", hash);
        Assert.True(OAuthCrypto.VerifyPassword("SolaScriptura#2026", hash));
        Assert.False(OAuthCrypto.VerifyPassword("WrongPassword123", hash));

        // PKCE S256
        var verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk-extra-entropy-12345";
        var challenge = OAuthCrypto.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        Assert.True(OAuthCrypto.VerifyPkceS256(verifier, challenge));
        Assert.False(OAuthCrypto.VerifyPkceS256(verifier + "x", challenge));
        Assert.False(OAuthCrypto.VerifyPkceS256("too-short", challenge));

        // JWT HS256
        var key = SHA256.HashData(Encoding.UTF8.GetBytes("unit-test-signing-key"));
        var userId = Guid.NewGuid();
        var jwt = OAuthCrypto.IssueAccessToken(
            key, "https://mcp-exegesis.duckdns.org", "https://mcp-exegesis.duckdns.org/mcp",
            userId, "user@example.com", "Teste", "user", "mcp_client1", "mcp:read", 60);

        var validated = OAuthCrypto.ValidateAccessToken(key, "https://mcp-exegesis.duckdns.org", jwt);
        Assert.NotNull(validated);
        Assert.Equal(userId, validated!.UserId);
        Assert.Equal("user@example.com", validated.Email);
        Assert.Equal("mcp_client1", validated.ClientId);

        // Tampered token or wrong issuer must fail
        Assert.Null(OAuthCrypto.ValidateAccessToken(key, "https://evil.example.com", jwt));
        Assert.Null(OAuthCrypto.ValidateAccessToken(key, "https://mcp-exegesis.duckdns.org", jwt + "a"));

        // Stateless CSRF token
        var csrf = OAuthCrypto.CreateCsrfToken(key, "mcp_client1", "https://oauth-redirect.googleusercontent.com/r/abc", challenge);
        Assert.True(OAuthCrypto.VerifyCsrfToken(key, csrf, "mcp_client1", "https://oauth-redirect.googleusercontent.com/r/abc", challenge));
        Assert.False(OAuthCrypto.VerifyCsrfToken(key, csrf, "other_client", "https://oauth-redirect.googleusercontent.com/r/abc", challenge));
    }

    [Fact]
    public async Task AuthMiddleware_EmitsRfc9728ChallengeAndValidatesOAuthJwtAndRevocation()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MCP_API_KEY"] = "static-admin-key",
                ["OAUTH_ENABLED"] = "true",
                ["OAUTH_ISSUER"] = "https://mcp-exegesis.duckdns.org",
                ["OAUTH_SIGNING_SECRET"] = "test-signing-secret"
            })
            .Build();

        var opts = OAuthOptions.FromConfiguration(config);
        var activeUserId = Guid.NewGuid();
        var disabledUserId = Guid.NewGuid();
        var fakeRepo = new FakeOAuthRepository(new Dictionary<Guid, bool>
        {
            [activeUserId] = true,
            [disabledUserId] = false
        });

        bool nextCalled = false;
        var mw = new ApiKeyAuthMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }, config, opts, fakeRepo);

        // 1. Unauthenticated /mcp -> 401 + WWW-Authenticate RFC 9728
        var ctx401 = new DefaultHttpContext();
        ctx401.Request.Path = "/mcp";
        ctx401.Response.Body = new MemoryStream();
        await mw.InvokeAsync(ctx401);
        Assert.False(nextCalled);
        Assert.Equal(401, ctx401.Response.StatusCode);
        var wwwAuth = ctx401.Response.Headers.WWWAuthenticate.ToString();
        Assert.Contains("resource_metadata=\"https://mcp-exegesis.duckdns.org/.well-known/oauth-protected-resource/mcp\"", wwwAuth);

        // 2. Discovery /.well-known/* stays open
        var ctxWellKnown = new DefaultHttpContext();
        ctxWellKnown.Request.Path = "/.well-known/oauth-protected-resource/mcp";
        await mw.InvokeAsync(ctxWellKnown);
        Assert.True(nextCalled);

        // 3. Valid OAuth JWT for active user -> allowed + user identity attached
        nextCalled = false;
        var activeJwt = OAuthCrypto.IssueAccessToken(
            opts.SigningKey, opts.Issuer, $"{opts.Issuer}/mcp",
            activeUserId, "leitor@igreja.org", "Leitor", "user", "mcp_gemini", "mcp:read", 60);

        var ctxActive = new DefaultHttpContext();
        ctxActive.Request.Path = "/mcp";
        ctxActive.Request.Headers.Authorization = $"Bearer {activeJwt}";
        await mw.InvokeAsync(ctxActive);
        Assert.True(nextCalled);
        Assert.Equal("leitor@igreja.org", ctxActive.Items["AuthUserEmail"]);

        // 4. Valid JWT for disabled user -> 401
        nextCalled = false;
        var disabledJwt = OAuthCrypto.IssueAccessToken(
            opts.SigningKey, opts.Issuer, $"{opts.Issuer}/mcp",
            disabledUserId, "bloqueado@igreja.org", "Bloqueado", "user", "mcp_gemini", "mcp:read", 60);

        var ctxDisabled = new DefaultHttpContext();
        ctxDisabled.Request.Path = "/mcp";
        ctxDisabled.Request.Headers.Authorization = $"Bearer {disabledJwt}";
        ctxDisabled.Response.Body = new MemoryStream();
        await mw.InvokeAsync(ctxDisabled);
        Assert.False(nextCalled);
        Assert.Equal(401, ctxDisabled.Response.StatusCode);

        // 5. Static MCP_API_KEY still works in parallel
        nextCalled = false;
        var ctxApiKey = new DefaultHttpContext();
        ctxApiKey.Request.Path = "/mcp";
        ctxApiKey.Request.Headers.Authorization = "Bearer static-admin-key";
        await mw.InvokeAsync(ctxApiKey);
        Assert.True(nextCalled);
        Assert.Equal("api_key_admin", ctxApiKey.Items["AuthUserEmail"]);
    }

    private sealed class FakeOAuthRepository(Dictionary<Guid, bool> activeMap) : IOAuthRepository
    {
        public Task EnsureSchemaAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task EnsureBootstrapAdminAsync(string email, string displayName, string passwordHash, CancellationToken ct = default) => Task.CompletedTask;
        public Task EnsureBootstrapInviteAsync(string code, string label, int maxUses = 100, CancellationToken ct = default) => Task.CompletedTask;
        public Task<OAuthClientRow> RegisterClientAsync(string clientId, string clientName, string[] redirectUris, string authMethod, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<OAuthClientRow?> GetClientAsync(string clientId, CancellationToken ct = default) => Task.FromResult<OAuthClientRow?>(null);
        public Task<OAuthUserRow?> GetUserByEmailAsync(string email, CancellationToken ct = default) => Task.FromResult<OAuthUserRow?>(null);
        public Task<OAuthUserRow?> GetUserByIdAsync(Guid userId, CancellationToken ct = default) => Task.FromResult<OAuthUserRow?>(null);
        public Task<bool> IsUserActiveAsync(Guid userId, CancellationToken ct = default) => Task.FromResult(activeMap.GetValueOrDefault(userId, false));
        public Task<(OAuthUserRow? User, string? Error)> RegisterUserAsync(string email, string displayName, string passwordHash, string? inviteCode, bool requireInvite, CancellationToken ct = default) => throw new NotImplementedException();
        public Task StoreAuthCodeAsync(OAuthAuthCodeRow row, CancellationToken ct = default) => Task.CompletedTask;
        public Task<OAuthAuthCodeRow?> ConsumeAuthCodeAsync(string codeHash, CancellationToken ct = default) => Task.FromResult<OAuthAuthCodeRow?>(null);
        public Task StoreRefreshTokenAsync(OAuthRefreshTokenRow row, CancellationToken ct = default) => Task.CompletedTask;
        public Task<OAuthRefreshTokenRow?> ConsumeRefreshTokenAsync(string tokenHash, CancellationToken ct = default) => Task.FromResult<OAuthRefreshTokenRow?>(null);
        public Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken ct = default) => Task.CompletedTask;
        public Task LogUsageAsync(Guid? userId, string actorLabel, string? clientId, string httpMethod, string path, string? mcpMethod, int statusCode, CancellationToken ct = default) => Task.CompletedTask;
    }
}
