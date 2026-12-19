-- Biblical Exegesis MCP Server — Migration 005: OAuth 2.1 + PKCE, User Accounts & Usage Audit
-- Idempotent and NEVER truncated by the ETL pipeline so user accounts and logs persist across reloads.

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
