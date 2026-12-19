using System.Collections.Concurrent;
using System.Text.Json;
using BiblicalExegesisMcp.Infrastructure.Repositories;
using BiblicalExegesisMcp.Server.Auth;

namespace BiblicalExegesisMcp.Server.Middleware;

public sealed class ApiKeyAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string? _apiKey;
    private readonly bool _requireApiKey;
    private readonly bool _allowQueryApiKey;
    private readonly bool _protectHealth;
    private readonly OAuthOptions _oauthOptions;
    private readonly IOAuthRepository? _oauthRepo;

    // 60-second active-user cache to keep revocation near-instant with negligible DB overhead
    private readonly ConcurrentDictionary<Guid, (bool IsActive, DateTimeOffset ExpiresAt)> _activeUserCache = new();

    public ApiKeyAuthMiddleware(
        RequestDelegate next,
        IConfiguration configuration,
        OAuthOptions? oauthOptions = null,
        IOAuthRepository? oauthRepo = null)
    {
        _next = next;
        _apiKey = configuration["MCP_API_KEY"] ?? Environment.GetEnvironmentVariable("MCP_API_KEY");
        _requireApiKey = ParseBool(configuration["REQUIRE_API_KEY"] ?? Environment.GetEnvironmentVariable("REQUIRE_API_KEY"));
        _allowQueryApiKey = ParseBool(configuration["ALLOW_QUERY_API_KEY"] ?? Environment.GetEnvironmentVariable("ALLOW_QUERY_API_KEY"));
        _protectHealth = ParseBool(configuration["PROTECT_HEALTH"] ?? Environment.GetEnvironmentVariable("PROTECT_HEALTH"));
        _oauthOptions = oauthOptions ?? OAuthOptions.FromConfiguration(configuration);
        _oauthRepo = oauthRepo;

        if (_requireApiKey && !_oauthOptions.Enabled && string.IsNullOrWhiteSpace(_apiKey))
            throw new InvalidOperationException(
                "REQUIRE_API_KEY=true, mas nem MCP_API_KEY nem OAUTH_ENABLED foram configurados no ambiente.");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;

        // Public endpoints: Docker probes, OAuth discovery (.well-known), and OAuth endpoints
        if (path.Equals("/health/live", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/.well-known", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWithSegments("/oauth", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (!_protectHealth && path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        // Open local dev mode when neither OAuth nor static API key is configured
        if (!_oauthOptions.Enabled && string.IsNullOrWhiteSpace(_apiKey))
        {
            await _next(context);
            return;
        }

        var provided = ExtractProvidedToken(context);
        Guid? authUserId = null;
        string? actorLabel = null;
        string? clientId = null;
        bool authenticated = false;

        // 1. Validate OAuth 2.1 JWT access token (if OAuth enabled)
        if (!string.IsNullOrEmpty(provided) && _oauthOptions.Enabled && provided.Contains('.'))
        {
            var issuer = _oauthOptions.ResolveIssuerForRequest(context.Request);
            var validated = OAuthCrypto.ValidateAccessToken(_oauthOptions.SigningKey, issuer, provided);
            if (validated is not null && await CheckUserActiveAsync(validated.UserId, context.RequestAborted))
            {
                authenticated = true;
                authUserId = validated.UserId;
                actorLabel = validated.Email;
                clientId = validated.ClientId;

                context.Items["AuthUserId"] = validated.UserId;
                context.Items["AuthUserEmail"] = validated.Email;
                context.Items["AuthClientId"] = validated.ClientId;
            }
        }

        // 2. Fallback: validate static MCP_API_KEY (Antigravity / Gemini CLI / scripts)
        if (!authenticated &&
            !string.IsNullOrEmpty(provided) &&
            !string.IsNullOrWhiteSpace(_apiKey) &&
            OAuthCrypto.FixedTimeEquals(provided, _apiKey))
        {
            authenticated = true;
            actorLabel = "api_key_admin";
            context.Items["AuthUserEmail"] = actorLabel;
        }

        if (!authenticated)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";

            if (_oauthOptions.Enabled)
            {
                var issuer = _oauthOptions.ResolveIssuerForRequest(context.Request);
                context.Response.Headers.WWWAuthenticate =
                    $"Bearer resource_metadata=\"{issuer}/.well-known/oauth-protected-resource/mcp\", scope=\"mcp:read\"";
            }

            await context.Response.WriteAsync(
                """{"error":"unauthorized","error_description":"Valid OAuth 2.1 Bearer token or API key required."}""");
            return;
        }

        // Peek JSON-RPC method/tool name for audit logs on /mcp POST requests (non-destructive)
        string? mcpMethod = null;
        if (_oauthRepo is not null &&
            path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase) &&
            HttpMethods.IsPost(context.Request.Method))
        {
            mcpMethod = await TryPeekMcpMethodAsync(context.Request);
        }

        await _next(context);

        if (_oauthRepo is not null && path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase))
        {
            var capturedUserId = authUserId;
            var capturedActor = actorLabel ?? "unknown";
            var capturedClient = clientId;
            var capturedHttpMethod = context.Request.Method;
            var capturedPath = path.Value ?? "/mcp";
            var capturedMcpMethod = mcpMethod;
            var capturedStatus = context.Response.StatusCode;

            _ = Task.Run(async () =>
            {
                try
                {
                    await _oauthRepo.LogUsageAsync(
                        capturedUserId, capturedActor, capturedClient,
                        capturedHttpMethod, capturedPath, capturedMcpMethod, capturedStatus);
                }
                catch
                {
                    // Audit logging must never disrupt MCP traffic
                }
            });
        }
    }

    private string? ExtractProvidedToken(HttpContext context)
    {
        var authHeader = context.Request.Headers.Authorization.ToString();
        if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return authHeader["Bearer ".Length..].Trim();

        if (context.Request.Headers.TryGetValue("X-API-Key", out var headerKey))
            return headerKey.ToString().Trim();

        if (_allowQueryApiKey && context.Request.Query.TryGetValue("api_key", out var queryKey))
            return queryKey.ToString().Trim();

        return null;
    }

    private async Task<bool> CheckUserActiveAsync(Guid userId, CancellationToken ct)
    {
        if (_oauthRepo is null)
            return true;

        var now = DateTimeOffset.UtcNow;
        if (_activeUserCache.TryGetValue(userId, out var cached) && cached.ExpiresAt > now)
            return cached.IsActive;

        var isActive = await _oauthRepo.IsUserActiveAsync(userId, ct);
        _activeUserCache[userId] = (isActive, now.AddSeconds(60));
        return isActive;
    }

    private static async Task<string?> TryPeekMcpMethodAsync(HttpRequest request)
    {
        try
        {
            if (request.ContentLength is > 32768)
                return null;

            request.EnableBuffering();
            using var doc = await JsonDocument.ParseAsync(request.Body);
            request.Body.Position = 0;

            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            var method = root.TryGetProperty("method", out var mEl) ? mEl.GetString() : null;
            if (string.IsNullOrEmpty(method))
                return null;

            if (root.TryGetProperty("params", out var pEl) &&
                pEl.ValueKind == JsonValueKind.Object &&
                pEl.TryGetProperty("name", out var nEl) &&
                nEl.ValueKind == JsonValueKind.String)
            {
                return $"{method}:{nEl.GetString()}";
            }

            return method;
        }
        catch
        {
            if (request.Body.CanSeek)
                request.Body.Position = 0;
            return null;
        }
    }

    private static bool ParseBool(string? raw)
        => string.Equals(raw?.Trim(), "true", StringComparison.OrdinalIgnoreCase)
           || string.Equals(raw?.Trim(), "1", StringComparison.Ordinal);
}
