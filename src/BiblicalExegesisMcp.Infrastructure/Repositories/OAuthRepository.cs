using Dapper;
using Npgsql;

namespace BiblicalExegesisMcp.Infrastructure.Repositories;

public sealed class OAuthUserRow
{
    public Guid UserId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "user";
    public bool IsActive { get; set; } = true;
    public string? InviteCodeUsed { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
}

public sealed class OAuthClientRow
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string[] RedirectUris { get; set; } = [];
    public string TokenEndpointAuthMethod { get; set; } = "none";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class OAuthAuthCodeRow
{
    public string CodeHash { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public string RedirectUri { get; set; } = string.Empty;
    public string CodeChallenge { get; set; } = string.Empty;
    public string Scope { get; set; } = "mcp:read";
    public string? Resource { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Used { get; set; }
}

public sealed class OAuthRefreshTokenRow
{
    public string TokenHash { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public string Scope { get; set; } = "mcp:read";
    public string? Resource { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public bool Revoked { get; set; }
}

public interface IOAuthRepository
{
    Task EnsureSchemaAsync(CancellationToken ct = default);
    Task EnsureBootstrapAdminAsync(string email, string displayName, string passwordHash, CancellationToken ct = default);
    Task EnsureBootstrapInviteAsync(string code, string label, int maxUses = 100, CancellationToken ct = default);

    Task<OAuthClientRow> RegisterClientAsync(string clientId, string clientName, string[] redirectUris, string authMethod, CancellationToken ct = default);
    Task<OAuthClientRow?> GetClientAsync(string clientId, CancellationToken ct = default);

    Task<OAuthUserRow?> GetUserByEmailAsync(string email, CancellationToken ct = default);
    Task<OAuthUserRow?> GetUserByIdAsync(Guid userId, CancellationToken ct = default);
    Task<bool> IsUserActiveAsync(Guid userId, CancellationToken ct = default);
    Task<(OAuthUserRow? User, string? Error)> RegisterUserAsync(
        string email,
        string displayName,
        string passwordHash,
        string? inviteCode,
        bool requireInvite,
        CancellationToken ct = default);

    Task StoreAuthCodeAsync(OAuthAuthCodeRow row, CancellationToken ct = default);
    Task<OAuthAuthCodeRow?> ConsumeAuthCodeAsync(string codeHash, CancellationToken ct = default);

    Task StoreRefreshTokenAsync(OAuthRefreshTokenRow row, CancellationToken ct = default);
    Task<OAuthRefreshTokenRow?> ConsumeRefreshTokenAsync(string tokenHash, CancellationToken ct = default);
    Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken ct = default);

    Task LogUsageAsync(Guid? userId, string actorLabel, string? clientId, string httpMethod, string path, string? mcpMethod, int statusCode, CancellationToken ct = default);
}

public sealed class OAuthRepository : IOAuthRepository
{
    private readonly NpgsqlDataSource _dataSource;

    static OAuthRepository()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    public OAuthRepository(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            """
            CREATE TABLE IF NOT EXISTS oauth_users (
                user_id          UUID         PRIMARY KEY,
                email            VARCHAR(255) NOT NULL UNIQUE,
                display_name     VARCHAR(120) NOT NULL,
                password_hash    TEXT         NOT NULL,
                role             VARCHAR(16)  NOT NULL DEFAULT 'user',
                is_active        BOOLEAN      NOT NULL DEFAULT TRUE,
                invite_code_used VARCHAR(64),
                created_at       TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
                last_seen_at     TIMESTAMPTZ
            );

            CREATE TABLE IF NOT EXISTS oauth_invites (
                code        VARCHAR(64)  PRIMARY KEY,
                label       VARCHAR(120),
                max_uses    INTEGER      NOT NULL DEFAULT 1,
                uses_count  INTEGER      NOT NULL DEFAULT 0,
                expires_at  TIMESTAMPTZ,
                is_active   BOOLEAN      NOT NULL DEFAULT TRUE,
                created_at  TIMESTAMPTZ  NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS oauth_clients (
                client_id                  VARCHAR(64)  PRIMARY KEY,
                client_name                VARCHAR(200) NOT NULL,
                redirect_uris              TEXT[]       NOT NULL,
                token_endpoint_auth_method VARCHAR(32)  NOT NULL DEFAULT 'none',
                created_at                 TIMESTAMPTZ  NOT NULL DEFAULT NOW()
            );

            CREATE TABLE IF NOT EXISTS oauth_auth_codes (
                code_hash       VARCHAR(64)  PRIMARY KEY,
                client_id       VARCHAR(64)  NOT NULL REFERENCES oauth_clients(client_id) ON DELETE CASCADE,
                user_id         UUID         NOT NULL REFERENCES oauth_users(user_id) ON DELETE CASCADE,
                redirect_uri    TEXT         NOT NULL,
                code_challenge  VARCHAR(128) NOT NULL,
                scope           VARCHAR(128) NOT NULL DEFAULT 'mcp:read',
                resource        TEXT,
                expires_at      TIMESTAMPTZ  NOT NULL,
                used            BOOLEAN      NOT NULL DEFAULT FALSE
            );

            CREATE INDEX IF NOT EXISTS idx_oauth_auth_codes_exp ON oauth_auth_codes (expires_at);

            CREATE TABLE IF NOT EXISTS oauth_refresh_tokens (
                token_hash  VARCHAR(64)  PRIMARY KEY,
                client_id   VARCHAR(64)  NOT NULL REFERENCES oauth_clients(client_id) ON DELETE CASCADE,
                user_id     UUID         NOT NULL REFERENCES oauth_users(user_id) ON DELETE CASCADE,
                scope       VARCHAR(128) NOT NULL DEFAULT 'mcp:read',
                resource    TEXT,
                expires_at  TIMESTAMPTZ  NOT NULL,
                revoked     BOOLEAN      NOT NULL DEFAULT FALSE,
                created_at  TIMESTAMPTZ  NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS idx_oauth_refresh_user ON oauth_refresh_tokens (user_id) WHERE revoked = FALSE;

            CREATE TABLE IF NOT EXISTS oauth_usage_logs (
                id          BIGSERIAL    PRIMARY KEY,
                user_id     UUID         REFERENCES oauth_users(user_id) ON DELETE SET NULL,
                actor_label VARCHAR(120) NOT NULL,
                client_id   VARCHAR(64),
                http_method VARCHAR(10)  NOT NULL,
                path        VARCHAR(128) NOT NULL,
                mcp_method  VARCHAR(128),
                status_code SMALLINT     NOT NULL,
                created_at  TIMESTAMPTZ  NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS idx_oauth_usage_user_time ON oauth_usage_logs (user_id, created_at DESC);
            CREATE INDEX IF NOT EXISTS idx_oauth_usage_time      ON oauth_usage_logs (created_at DESC);
            """);
    }

    public async Task EnsureBootstrapAdminAsync(string email, string displayName, string passwordHash, CancellationToken ct = default)
    {
        var normEmail = email.Trim().ToLowerInvariant();
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            """
            INSERT INTO oauth_users (user_id, email, display_name, password_hash, role, is_active)
            VALUES (@UserId, @Email, @DisplayName, @PasswordHash, 'admin', TRUE)
            ON CONFLICT (email) DO NOTHING;
            """,
            new { UserId = Guid.NewGuid(), Email = normEmail, DisplayName = displayName, PasswordHash = passwordHash });
    }

    public async Task EnsureBootstrapInviteAsync(string code, string label, int maxUses = 100, CancellationToken ct = default)
    {
        var cleanCode = code.Trim();
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            """
            INSERT INTO oauth_invites (code, label, max_uses, is_active)
            VALUES (@Code, @Label, @MaxUses, TRUE)
            ON CONFLICT (code) DO NOTHING;
            """,
            new { Code = cleanCode, Label = label, MaxUses = maxUses });
    }

    public async Task<OAuthClientRow> RegisterClientAsync(
        string clientId, string clientName, string[] redirectUris, string authMethod, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        return await conn.QuerySingleAsync<OAuthClientRow>(
            """
            INSERT INTO oauth_clients (client_id, client_name, redirect_uris, token_endpoint_auth_method)
            VALUES (@ClientId, @ClientName, @RedirectUris, @AuthMethod)
            RETURNING client_id, client_name, redirect_uris, token_endpoint_auth_method, created_at;
            """,
            new { ClientId = clientId, ClientName = clientName, RedirectUris = redirectUris, AuthMethod = authMethod });
    }

    public async Task<OAuthClientRow?> GetClientAsync(string clientId, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        return await conn.QueryFirstOrDefaultAsync<OAuthClientRow>(
            """
            SELECT client_id, client_name, redirect_uris, token_endpoint_auth_method, created_at
            FROM oauth_clients
            WHERE client_id = @ClientId;
            """,
            new { ClientId = clientId });
    }

    public async Task<OAuthUserRow?> GetUserByEmailAsync(string email, CancellationToken ct = default)
    {
        var normEmail = email.Trim().ToLowerInvariant();
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        return await conn.QueryFirstOrDefaultAsync<OAuthUserRow>(
            """
            SELECT user_id, email, display_name, password_hash, role, is_active, invite_code_used, created_at, last_seen_at
            FROM oauth_users
            WHERE email = @Email;
            """,
            new { Email = normEmail });
    }

    public async Task<OAuthUserRow?> GetUserByIdAsync(Guid userId, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        return await conn.QueryFirstOrDefaultAsync<OAuthUserRow>(
            """
            SELECT user_id, email, display_name, password_hash, role, is_active, invite_code_used, created_at, last_seen_at
            FROM oauth_users
            WHERE user_id = @UserId;
            """,
            new { UserId = userId });
    }

    public async Task<bool> IsUserActiveAsync(Guid userId, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        var active = await conn.ExecuteScalarAsync<bool?>(
            "SELECT is_active FROM oauth_users WHERE user_id = @UserId;",
            new { UserId = userId });
        return active == true;
    }

    public async Task<(OAuthUserRow? User, string? Error)> RegisterUserAsync(
        string email,
        string displayName,
        string passwordHash,
        string? inviteCode,
        bool requireInvite,
        CancellationToken ct = default)
    {
        var normEmail = email.Trim().ToLowerInvariant();
        var cleanName = displayName.Trim();
        var cleanInvite = string.IsNullOrWhiteSpace(inviteCode) ? null : inviteCode.Trim();

        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        var exists = await conn.ExecuteScalarAsync<int>(
            "SELECT COUNT(*)::int FROM oauth_users WHERE email = @Email;",
            new { Email = normEmail }, tx);
        if (exists > 0)
            return (null, "Este e-mail já está cadastrado. Use a aba 'Entrar'.");

        if (requireInvite)
        {
            if (string.IsNullOrEmpty(cleanInvite))
                return (null, "Código de convite obrigatório para criar conta.");

            var updated = await conn.ExecuteAsync(
                """
                UPDATE oauth_invites
                SET uses_count = uses_count + 1
                WHERE code = @Code
                  AND is_active = TRUE
                  AND uses_count < max_uses
                  AND (expires_at IS NULL OR expires_at > NOW());
                """,
                new { Code = cleanInvite }, tx);

            if (updated == 0)
                return (null, "Código de convite inválido, expirado ou esgotado.");
        }

        var user = await conn.QuerySingleAsync<OAuthUserRow>(
            """
            INSERT INTO oauth_users (user_id, email, display_name, password_hash, role, is_active, invite_code_used)
            VALUES (@UserId, @Email, @DisplayName, @PasswordHash, 'user', TRUE, @InviteCode)
            RETURNING user_id, email, display_name, password_hash, role, is_active, invite_code_used, created_at, last_seen_at;
            """,
            new
            {
                UserId = Guid.NewGuid(),
                Email = normEmail,
                DisplayName = cleanName,
                PasswordHash = passwordHash,
                InviteCode = cleanInvite
            }, tx);

        await tx.CommitAsync(ct);
        return (user, null);
    }

    public async Task StoreAuthCodeAsync(OAuthAuthCodeRow row, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            """
            DELETE FROM oauth_auth_codes WHERE expires_at < NOW() - INTERVAL '10 minutes';
            INSERT INTO oauth_auth_codes (code_hash, client_id, user_id, redirect_uri, code_challenge, scope, resource, expires_at, used)
            VALUES (@CodeHash, @ClientId, @UserId, @RedirectUri, @CodeChallenge, @Scope, @Resource, @ExpiresAt, FALSE);
            """,
            row);
    }

    public async Task<OAuthAuthCodeRow?> ConsumeAuthCodeAsync(string codeHash, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        return await conn.QueryFirstOrDefaultAsync<OAuthAuthCodeRow>(
            """
            UPDATE oauth_auth_codes
            SET used = TRUE
            WHERE code_hash = @CodeHash
              AND used = FALSE
              AND expires_at > NOW()
            RETURNING code_hash, client_id, user_id, redirect_uri, code_challenge, scope, resource, expires_at, used;
            """,
            new { CodeHash = codeHash });
    }

    public async Task StoreRefreshTokenAsync(OAuthRefreshTokenRow row, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            """
            INSERT INTO oauth_refresh_tokens (token_hash, client_id, user_id, scope, resource, expires_at, revoked)
            VALUES (@TokenHash, @ClientId, @UserId, @Scope, @Resource, @ExpiresAt, FALSE);
            """,
            row);
    }

    public async Task<OAuthRefreshTokenRow?> ConsumeRefreshTokenAsync(string tokenHash, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        return await conn.QueryFirstOrDefaultAsync<OAuthRefreshTokenRow>(
            """
            UPDATE oauth_refresh_tokens
            SET revoked = TRUE
            WHERE token_hash = @TokenHash
              AND revoked = FALSE
              AND expires_at > NOW()
            RETURNING token_hash, client_id, user_id, scope, resource, expires_at, revoked;
            """,
            new { TokenHash = tokenHash });
    }

    public async Task RevokeRefreshTokenAsync(string tokenHash, CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            "UPDATE oauth_refresh_tokens SET revoked = TRUE WHERE token_hash = @TokenHash;",
            new { TokenHash = tokenHash });
    }

    public async Task LogUsageAsync(
        Guid? userId,
        string actorLabel,
        string? clientId,
        string httpMethod,
        string path,
        string? mcpMethod,
        int statusCode,
        CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            """
            INSERT INTO oauth_usage_logs (user_id, actor_label, client_id, http_method, path, mcp_method, status_code)
            VALUES (@UserId, @ActorLabel, @ClientId, @HttpMethod, @Path, @McpMethod, @StatusCode);
            """,
            new
            {
                UserId = userId,
                ActorLabel = actorLabel.Length > 120 ? actorLabel[..120] : actorLabel,
                ClientId = clientId,
                HttpMethod = httpMethod,
                Path = path.Length > 128 ? path[..128] : path,
                McpMethod = mcpMethod is not null && mcpMethod.Length > 128 ? mcpMethod[..128] : mcpMethod,
                StatusCode = (short)statusCode
            });

        if (userId.HasValue)
        {
            await conn.ExecuteAsync(
                "UPDATE oauth_users SET last_seen_at = NOW() WHERE user_id = @UserId;",
                new { UserId = userId.Value });
        }
    }
}
