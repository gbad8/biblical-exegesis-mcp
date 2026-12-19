using System.Text.Json;
using BiblicalExegesisMcp.Infrastructure.Repositories;

namespace BiblicalExegesisMcp.Server.Auth;

public static class OAuthEndpoints
{
    public static void MapOAuthEndpoints(this WebApplication app)
    {
        // 1. RFC 9728 — OAuth 2.0 Protected Resource Metadata (root + /mcp suffix)
        app.MapGet("/.well-known/oauth-protected-resource", BuildProtectedResourceMetadata)
            .RequireCors("oauth-cors")
            .DisableRateLimiting();
        app.MapGet("/.well-known/oauth-protected-resource/mcp", BuildProtectedResourceMetadata)
            .RequireCors("oauth-cors")
            .DisableRateLimiting();

        // 2. RFC 8414 — OAuth 2.0 Authorization Server Metadata (+ OIDC discovery alias)
        app.MapGet("/.well-known/oauth-authorization-server", BuildAuthServerMetadata)
            .RequireCors("oauth-cors")
            .DisableRateLimiting();
        app.MapGet("/.well-known/openid-configuration", BuildAuthServerMetadata)
            .RequireCors("oauth-cors")
            .DisableRateLimiting();

        // 3. RFC 7591 — Dynamic Client Registration (required by Gemini Web & MCP clients)
        app.MapPost("/oauth/register", HandleDynamicClientRegistrationAsync)
            .RequireCors("oauth-cors")
            .RequireRateLimiting("oauth-strict");

        // 4. OAuth 2.1 Authorization Endpoint (GET login/signup form, POST authenticate & redirect)
        app.MapGet("/oauth/authorize", HandleAuthorizeGetAsync)
            .RequireRateLimiting("mcp-fixed");
        app.MapPost("/oauth/authorize", HandleAuthorizePostAsync)
            .RequireRateLimiting("oauth-strict");

        // 5. OAuth 2.1 Token Endpoint (authorization_code + PKCE S256, and refresh_token rotation)
        app.MapPost("/oauth/token", HandleTokenAsync)
            .RequireCors("oauth-cors")
            .RequireRateLimiting("oauth-strict");

        // 6. RFC 7009 — Token Revocation
        app.MapPost("/oauth/revoke", HandleRevokeAsync)
            .RequireCors("oauth-cors")
            .RequireRateLimiting("oauth-strict");
    }

    private static IResult BuildProtectedResourceMetadata(HttpRequest request, OAuthOptions options)
    {
        var issuer = options.ResolveIssuerForRequest(request);
        return Results.Json(new
        {
            resource = $"{issuer}/mcp",
            authorization_servers = new[] { issuer },
            scopes_supported = new[] { "mcp:read" },
            bearer_methods_supported = new[] { "header" }
        });
    }

    private static IResult BuildAuthServerMetadata(HttpRequest request, OAuthOptions options)
    {
        var issuer = options.ResolveIssuerForRequest(request);
        return Results.Json(new
        {
            issuer,
            authorization_endpoint = $"{issuer}/oauth/authorize",
            token_endpoint = $"{issuer}/oauth/token",
            registration_endpoint = $"{issuer}/oauth/register",
            revocation_endpoint = $"{issuer}/oauth/revoke",
            response_types_supported = new[] { "code" },
            response_modes_supported = new[] { "query" },
            grant_types_supported = new[] { "authorization_code", "refresh_token" },
            token_endpoint_auth_methods_supported = new[] { "none", "client_secret_post", "client_secret_basic" },
            code_challenge_methods_supported = new[] { "S256" },
            scopes_supported = new[] { "mcp:read" }
        });
    }

    private static async Task<IResult> HandleDynamicClientRegistrationAsync(
        HttpRequest request,
        IOAuthRepository repo,
        CancellationToken ct)
    {
        using var doc = await ParseJsonBodyAsync(request, ct);
        if (doc is null)
            return OAuthError("invalid_client_metadata", "JSON inválido no corpo da requisição.");

        var root = doc.RootElement;
        var clientName = root.TryGetProperty("client_name", out var cn) && cn.ValueKind == JsonValueKind.String
            ? cn.GetString()?.Trim()
            : null;
        if (string.IsNullOrWhiteSpace(clientName))
            clientName = "Cliente MCP";
        if (clientName.Length > 200)
            clientName = clientName[..200];

        var redirectUris = new List<string>();
        if (root.TryGetProperty("redirect_uris", out var ruEl) && ruEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in ruEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                    continue;
                var uriStr = item.GetString()?.Trim();
                if (!IsValidRedirectUri(uriStr))
                    return OAuthError("invalid_redirect_uri", $"redirect_uri não permitida: '{uriStr}'. Use https:// ou http://localhost.");
                redirectUris.Add(uriStr!);
            }
        }

        if (redirectUris.Count == 0 || redirectUris.Count > 20)
            return OAuthError("invalid_redirect_uri", "Informe entre 1 e 20 redirect_uris válidas.");

        var authMethod = root.TryGetProperty("token_endpoint_auth_method", out var am) && am.ValueKind == JsonValueKind.String
            ? am.GetString()?.Trim() ?? "none"
            : "none";

        var clientId = "mcp_" + OAuthCrypto.GenerateOpaqueToken(16);
        var saved = await repo.RegisterClientAsync(clientId, clientName, redirectUris.ToArray(), authMethod, ct);

        return Results.Json(new
        {
            client_id = saved.ClientId,
            client_id_issued_at = saved.CreatedAt.ToUnixTimeSeconds(),
            client_name = saved.ClientName,
            redirect_uris = saved.RedirectUris,
            grant_types = new[] { "authorization_code", "refresh_token" },
            response_types = new[] { "code" },
            token_endpoint_auth_method = "none"
        }, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> HandleAuthorizeGetAsync(
        HttpRequest request,
        IOAuthRepository repo,
        OAuthOptions options,
        CancellationToken ct)
    {
        var q = request.Query;
        var clientId = q["client_id"].ToString().Trim();
        var redirectUri = q["redirect_uri"].ToString().Trim();
        var responseType = q["response_type"].ToString().Trim();
        var codeChallenge = q["code_challenge"].ToString().Trim();
        var codeChallengeMethod = q["code_challenge_method"].ToString().Trim();
        var state = q["state"].ToString();
        var scope = string.IsNullOrWhiteSpace(q["scope"]) ? "mcp:read" : q["scope"].ToString().Trim();
        var resource = q["resource"].ToString().Trim();

        var (client, validationError) = await ValidateAuthorizeParamsAsync(
            repo, clientId, redirectUri, responseType, codeChallenge, codeChallengeMethod, ct);
        if (validationError is not null || client is null)
            return Results.Content(OAuthHtmlRenderer.RenderErrorPage("Solicitação OAuth inválida", validationError ?? "Parâmetros inválidos."), "text/html; charset=utf-8", statusCode: 400);

        var csrf = OAuthCrypto.CreateCsrfToken(options.SigningKey, clientId, redirectUri, codeChallenge);
        var html = OAuthHtmlRenderer.RenderAuthorizePage(
            client.ClientName, clientId, redirectUri, codeChallenge, state, scope, resource, csrf, options);

        return Results.Content(html, "text/html; charset=utf-8");
    }

    private static async Task<IResult> HandleAuthorizePostAsync(
        HttpRequest request,
        IOAuthRepository repo,
        OAuthOptions options,
        CancellationToken ct)
    {
        if (!request.HasFormContentType)
            return Results.BadRequest("Content-Type application/x-www-form-urlencoded obrigatório.");

        var form = await request.ReadFormAsync(ct);
        var action = form["action"].ToString().Trim().ToLowerInvariant();
        var clientId = form["client_id"].ToString().Trim();
        var redirectUri = form["redirect_uri"].ToString().Trim();
        var codeChallenge = form["code_challenge"].ToString().Trim();
        var codeChallengeMethod = form["code_challenge_method"].ToString().Trim();
        var state = form["state"].ToString();
        var scope = string.IsNullOrWhiteSpace(form["scope"]) ? "mcp:read" : form["scope"].ToString().Trim();
        var resource = form["resource"].ToString().Trim();
        var csrf = form["csrf_token"].ToString().Trim();

        var email = form["email"].ToString().Trim();
        var password = form["password"].ToString();
        var displayName = form["display_name"].ToString().Trim();
        var inviteCode = form["invite_code"].ToString().Trim();

        var (client, validationError) = await ValidateAuthorizeParamsAsync(
            repo, clientId, redirectUri, "code", codeChallenge, codeChallengeMethod, ct);
        if (validationError is not null || client is null)
            return Results.Content(OAuthHtmlRenderer.RenderErrorPage("Solicitação OAuth inválida", validationError ?? "Parâmetros inválidos."), "text/html; charset=utf-8", statusCode: 400);

        IResult RenderFormError(string tab, string msg)
        {
            var freshCsrf = OAuthCrypto.CreateCsrfToken(options.SigningKey, clientId, redirectUri, codeChallenge);
            var html = OAuthHtmlRenderer.RenderAuthorizePage(
                client.ClientName, clientId, redirectUri, codeChallenge, state, scope, resource, freshCsrf, options,
                activeTab: tab, errorMessage: msg, prefillEmail: email, prefillName: displayName);
            return Results.Content(html, "text/html; charset=utf-8", statusCode: 400);
        }

        if (!OAuthCrypto.VerifyCsrfToken(options.SigningKey, csrf, clientId, redirectUri, codeChallenge))
            return RenderFormError(action == "register" ? "register" : "login", "Sessão do formulário expirada. Tente novamente.");

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Length > 255)
            return RenderFormError(action == "register" ? "register" : "login", "Informe um endereço de e-mail válido.");

        OAuthUserRow? user;

        if (action == "register")
        {
            if (!options.AllowsRegistration)
                return RenderFormError("login", "Cadastro de novos usuários está desativado neste servidor.");

            if (string.IsNullOrWhiteSpace(displayName) || displayName.Length < 2)
                return RenderFormError("register", "Informe seu nome (mínimo 2 caracteres).");

            if (string.IsNullOrEmpty(password) || password.Length < 8)
                return RenderFormError("register", "A senha deve ter no mínimo 8 caracteres.");

            var hash = OAuthCrypto.HashPassword(password);
            var (created, regErr) = await repo.RegisterUserAsync(
                email, displayName, hash, inviteCode, options.RequiresInvite, ct);

            if (regErr is not null || created is null)
                return RenderFormError("register", regErr ?? "Não foi possível criar a conta.");

            user = created;
        }
        else
        {
            user = await repo.GetUserByEmailAsync(email, ct);
            if (user is null || !OAuthCrypto.VerifyPassword(password, user.PasswordHash))
                return RenderFormError("login", "E-mail ou senha incorretos.");

            if (!user.IsActive)
                return RenderFormError("login", "Esta conta foi desativada pelo administrador.");
        }

        // Issue single-use 120-second authorization code bound to PKCE challenge
        var rawCode = OAuthCrypto.GenerateOpaqueToken(32);
        await repo.StoreAuthCodeAsync(new OAuthAuthCodeRow
        {
            CodeHash = OAuthCrypto.Sha256Hex(rawCode),
            ClientId = client.ClientId,
            UserId = user.UserId,
            RedirectUri = redirectUri,
            CodeChallenge = codeChallenge,
            Scope = scope,
            Resource = string.IsNullOrWhiteSpace(resource) ? null : resource,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(120)
        }, ct);

        var sep = redirectUri.Contains('?') ? "&" : "?";
        var targetUrl = $"{redirectUri}{sep}code={Uri.EscapeDataString(rawCode)}";
        if (!string.IsNullOrEmpty(state))
            targetUrl += $"&state={Uri.EscapeDataString(state)}";

        return Results.Redirect(targetUrl, permanent: false);
    }

    private static async Task<IResult> HandleTokenAsync(
        HttpRequest request,
        IOAuthRepository repo,
        OAuthOptions options,
        CancellationToken ct)
    {
        var p = await ReadTokenParamsAsync(request, ct);
        var grantType = p.GetValueOrDefault("grant_type")?.Trim();
        var issuer = options.ResolveIssuerForRequest(request);

        if (grantType == "authorization_code")
        {
            var code = p.GetValueOrDefault("code")?.Trim();
            var clientId = p.GetValueOrDefault("client_id")?.Trim();
            var redirectUri = p.GetValueOrDefault("redirect_uri")?.Trim();
            var codeVerifier = p.GetValueOrDefault("code_verifier")?.Trim();
            var resource = p.GetValueOrDefault("resource")?.Trim();

            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(codeVerifier))
                return OAuthError("invalid_request", "Parâmetros 'code' e 'code_verifier' são obrigatórios.");

            var authCode = await repo.ConsumeAuthCodeAsync(OAuthCrypto.Sha256Hex(code), ct);
            if (authCode is null)
                return OAuthError("invalid_grant", "Código de autorização inválido, expirado ou já utilizado.");

            if (!string.IsNullOrEmpty(clientId) && !string.Equals(authCode.ClientId, clientId, StringComparison.Ordinal))
                return OAuthError("invalid_grant", "client_id não corresponde ao código emitido.");

            if (!string.IsNullOrEmpty(redirectUri) && !string.Equals(authCode.RedirectUri, redirectUri, StringComparison.Ordinal))
                return OAuthError("invalid_grant", "redirect_uri não corresponde ao código emitido.");

            if (!OAuthCrypto.VerifyPkceS256(codeVerifier, authCode.CodeChallenge))
                return OAuthError("invalid_grant", "Verificação PKCE (S256) falhou.");

            var user = await repo.GetUserByIdAsync(authCode.UserId, ct);
            if (user is null || !user.IsActive)
                return OAuthError("invalid_grant", "Usuário inativo ou não encontrado.");

            var effectiveResource = !string.IsNullOrWhiteSpace(resource) ? resource
                : !string.IsNullOrWhiteSpace(authCode.Resource) ? authCode.Resource
                : $"{issuer}/mcp";

            return await IssueTokenPairAsync(repo, options, issuer, effectiveResource, authCode.ClientId, authCode.Scope, user, ct);
        }

        if (grantType == "refresh_token")
        {
            var rawRefresh = p.GetValueOrDefault("refresh_token")?.Trim();
            var clientId = p.GetValueOrDefault("client_id")?.Trim();

            if (string.IsNullOrEmpty(rawRefresh))
                return OAuthError("invalid_request", "Parâmetro 'refresh_token' obrigatório.");

            var existing = await repo.ConsumeRefreshTokenAsync(OAuthCrypto.Sha256Hex(rawRefresh), ct);
            if (existing is null)
                return OAuthError("invalid_grant", "Refresh token inválido, expirado ou já revogado.");

            if (!string.IsNullOrEmpty(clientId) && !string.Equals(existing.ClientId, clientId, StringComparison.Ordinal))
                return OAuthError("invalid_grant", "client_id não corresponde ao refresh token.");

            var user = await repo.GetUserByIdAsync(existing.UserId, ct);
            if (user is null || !user.IsActive)
                return OAuthError("invalid_grant", "Conta desativada pelo administrador.");

            var effectiveResource = !string.IsNullOrWhiteSpace(existing.Resource) ? existing.Resource : $"{issuer}/mcp";
            return await IssueTokenPairAsync(repo, options, issuer, effectiveResource, existing.ClientId, existing.Scope, user, ct);
        }

        return OAuthError("unsupported_grant_type", $"grant_type não suportado: '{grantType}'.");
    }

    private static async Task<IResult> HandleRevokeAsync(
        HttpRequest request,
        IOAuthRepository repo,
        CancellationToken ct)
    {
        var p = await ReadTokenParamsAsync(request, ct);
        var token = p.GetValueOrDefault("token")?.Trim();
        if (!string.IsNullOrEmpty(token))
            await repo.RevokeRefreshTokenAsync(OAuthCrypto.Sha256Hex(token), ct);

        return Results.Ok();
    }

    private static async Task<IResult> IssueTokenPairAsync(
        IOAuthRepository repo,
        OAuthOptions options,
        string issuer,
        string audience,
        string clientId,
        string scope,
        OAuthUserRow user,
        CancellationToken ct)
    {
        var accessToken = OAuthCrypto.IssueAccessToken(
            options.SigningKey, issuer, audience,
            user.UserId, user.Email, user.DisplayName, user.Role,
            clientId, scope, options.AccessTokenMinutes);

        var rawRefresh = OAuthCrypto.GenerateOpaqueToken(40);
        await repo.StoreRefreshTokenAsync(new OAuthRefreshTokenRow
        {
            TokenHash = OAuthCrypto.Sha256Hex(rawRefresh),
            ClientId = clientId,
            UserId = user.UserId,
            Scope = scope,
            Resource = audience,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(options.RefreshTokenDays)
        }, ct);

        return Results.Json(new
        {
            access_token = accessToken,
            token_type = "Bearer",
            expires_in = options.AccessTokenMinutes * 60,
            refresh_token = rawRefresh,
            scope
        });
    }

    private static async Task<(OAuthClientRow? Client, string? Error)> ValidateAuthorizeParamsAsync(
        IOAuthRepository repo,
        string clientId,
        string redirectUri,
        string responseType,
        string codeChallenge,
        string codeChallengeMethod,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(clientId))
            return (null, "Parâmetro 'client_id' obrigatório.");

        if (!string.Equals(responseType, "code", StringComparison.Ordinal))
            return (null, "Apenas response_type=code é suportado (OAuth 2.1).");

        if (string.IsNullOrEmpty(codeChallenge) || !string.Equals(codeChallengeMethod, "S256", StringComparison.Ordinal))
            return (null, "PKCE com code_challenge_method=S256 é obrigatório (OAuth 2.1).");

        var client = await repo.GetClientAsync(clientId, ct);
        if (client is null)
            return (null, "Cliente OAuth não registrado. Execute Dynamic Client Registration em /oauth/register.");

        if (string.IsNullOrEmpty(redirectUri) || !client.RedirectUris.Contains(redirectUri, StringComparer.Ordinal))
            return (null, "redirect_uri não registrada para este cliente.");

        return (client, null);
    }

    private static bool IsValidRedirectUri(string? uriStr)
    {
        if (string.IsNullOrWhiteSpace(uriStr) || !Uri.TryCreate(uriStr, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrWhiteSpace(uri.Host);

        if (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase))
            return uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                   || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                   || uri.Host.Equals("[::1]", StringComparison.OrdinalIgnoreCase);

        return false;
    }

    private static async Task<Dictionary<string, string>> ReadTokenParamsAsync(HttpRequest request, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(ct);
            foreach (var kv in form)
                result[kv.Key] = kv.Value.ToString();
        }
        else
        {
            using var doc = await ParseJsonBodyAsync(request, ct);
            if (doc is not null && doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                    result[prop.Name] = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() ?? string.Empty : prop.Value.ToString();
            }
        }

        // Also extract client_id from HTTP Basic auth if client used client_secret_basic
        if (!result.ContainsKey("client_id"))
        {
            var auth = request.Headers.Authorization.ToString();
            if (auth.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(auth["Basic ".Length..].Trim()));
                    var colon = decoded.IndexOf(':');
                    if (colon > 0)
                        result["client_id"] = Uri.UnescapeDataString(decoded[..colon]);
                }
                catch { /* ignore malformed basic header */ }
            }
        }

        return result;
    }

    private static async Task<JsonDocument?> ParseJsonBodyAsync(HttpRequest request, CancellationToken ct)
    {
        try
        {
            return await JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
        }
        catch
        {
            return null;
        }
    }

    private static IResult OAuthError(string error, string description, int statusCode = StatusCodes.Status400BadRequest)
        => Results.Json(new { error, error_description = description }, statusCode: statusCode);
}
