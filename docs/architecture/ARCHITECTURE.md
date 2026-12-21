# Arquitetura de Software — Biblical Exegesis MCP Server

Este documento descreve a arquitetura técnica do **Biblical Exegesis MCP Server (`v2.4.0`)** seguindo o **Modelo C4** (Contexto, Contêineres e Componentes) e os blocos estruturais do **arc42**, cobrindo fluxos de execução, atributos de qualidade e orçamento real de recursos na Oracle Cloud Always Free.

---

## 1. Visão de Contexto (C4 — Nível 1)

O sistema conecta clientes de Inteligência Artificial a um motor lexicográfico e textual determinístico, ingerindo periodicamente datasets acadêmicos públicos sob licenças commercial-safe.

```mermaid
flowchart LR
    User(["Usuário\n(Estudante / Pastor / Pesquisador)"])
    Admin(["Administrador OCI"])

    subgraph Clients["Clientes MCP"]
        GWeb["Gemini Web\n(OAuth 2.1 + PKCE)"]
        CLI["Antigravity / Gemini CLI\n(Bearer MCP_API_KEY)"]
    end

    System["Biblical Exegesis MCP Server\n(.NET 10 + PostgreSQL 17)"]

    subgraph External["Fontes Acadêmicas Abertas (20 Datasets)"]
        STEP["STEPBible-Data\n(CC BY 4.0)"]
        OS["OpenScriptures\n(BDB / Strong — PD / CC BY)"]
        EB["eBible.org\n(Família 35 / LXX Brenton — PD)"]
        AS["Abbott-Smith & MorphGNT\n(TEI / Strong XML)"]
        OB["OpenBible.info\n(Cross-References — CC BY 4.0)"]
    end

    User --> GWeb
    User --> CLI
    GWeb -->|"HTTPS /mcp + OAuth 2.1"| System
    CLI -->|"HTTPS /mcp + Bearer Key"| System
    Admin -->|"SSH + scripts/*.sh"| System
    External -->|"Download versionado (ETL sob demanda)"| System
```

---

## 2. Arquitetura de Contêineres (C4 — Nível 2)

Todo o sistema opera isolado via **Docker Compose**, suportando duas topologias de borda em produção: **Caddy 2 em container** (`docker-compose.oci.yml`) ou **Nginx existente no host** (`docker-compose.nginx.yml`, expondo `127.0.0.1:8080`).

```mermaid
flowchart LR
    Internet(["Internet — HTTPS :443"]) --> Proxy["Reverse Proxy TLS\n(Nginx Host + Certbot ou Caddy 2)"]

    subgraph Docker["Rede Docker Interna"]
        Proxy -->|"HTTP :8080\n(proxy_buffering off em /mcp)"| Server["mcp-server\n(ASP.NET Core 10 LTS)\nStateless Streamable HTTP"]
        Server -->|"Dapper + NpgsqlDataSource"| DB[("db — PostgreSQL 17 Alpine\npg_trgm + unaccent\n21 tabelas | ~380 MB disco")]
        ETL["etl (profile: etl)\n.NET 10 Console App"] -->|"Streaming Binary COPY"| DB
    end

    VolDB[("Volume pgdata")] --- DB
    VolCache[("Volume etl_cache")] --- ETL
```

### Perfil Real de Consumo em Produção (OCI `VM.Standard.E2.1.Micro` — 1 GB RAM)

| Componente | RAM Medida | Disco | Papel em Tempo de Execução |
| :--- | :---: | :---: | :--- |
| **`db` (PostgreSQL 17)** | `~125 MiB` | `~380 MB` | Armazenamento e consultas indexadas (`GIN pg_trgm`, índices parciais, OAuth) |
| **`mcp-server` (.NET 10)** | `~53 MiB` | Imagem ~120 MB | API HTTP, Rate Limiter, OAuth 2.1, 13 Tools, 5 Prompts, MarkdownFormatter |
| **`caddy` (opcional)** | `~18 MiB` | Mínimo | Terminação TLS automática Let's Encrypt (substituível por Nginx no host) |
| **Total 24/7** | **`~178–196 MiB`** | **`~380 MB` dados** | Opera com folga de >75% na VM gratuita de 1 GB RAM (+ 2 GB swap) |

> O contêiner **`etl`** utiliza `profiles: ["etl"]` e **não fica residente em memória** — só sobe durante carga inicial ou atualização explícita de datasets.

---

## 3. Arquitetura de Componentes (C4 — Nível 3)

A solução (`BiblicalExegesisMcp.sln`) adota **Arquitetura em Camadas com Domínio Puro** (sem dependências de infraestrutura no núcleo de domínio):

```mermaid
flowchart TD
    subgraph Server["BiblicalExegesisMcp.Server (ASP.NET Core 10)"]
        Prog["Program.cs\n(DI, ForwardedHeaders, CORS, RateLimiter, /health)"]
        MW["ApiKeyAuthMiddleware\n(JWT OAuth 2.1 + API Key + Audit async)"]
        OAuthEP["Auth/\n(OAuthEndpoints, OAuthCrypto, OAuthHtmlRenderer, OAuthOptions)"]
        Tools["Tools/ExegesisTools.cs\n(13 MCP Tools)"]
        Prompts["Prompts/ExegesisPrompts.cs\n(5 MCP Prompts)"]
        Fmt["Formatting/MarkdownFormatter*.cs\n(Renderização determinística)"]
    end

    subgraph Infra["BiblicalExegesisMcp.Infrastructure"]
        Conn["PostgresConnectionFactory"]
        ExRepo["ExegesisRepository*.cs\n(Core, Analytics, Bloco2)"]
        OAuthRepo["OAuthRepository.cs\n(Users, Invites, Clients, Tokens, Audit)"]
    end

    subgraph Domain["BiblicalExegesisMcp.Domain (Zero Deps)"]
        Models["Models/DomainModels.cs"]
        Norm["Normalization/\n(Greek, Hebrew, Strong)"]
        Morph["Morphology/\n(Robinson, OSHM, MorphPatternTranslator)"]
        Refs["References/\n(BibleBookCatalog, ReferenceParser, PortugueseEntityAliases)"]
        Tpl["Prompts/StudyTemplates.cs"]
    end

    subgraph Etl["BiblicalExegesisMcp.Etl"]
        DL["Download/DatasetDownloader.cs"]
        Parsers["Parsers/ (14 parsers + F35 Aligner)"]
        EtlProg["Program.cs (Binary COPY Streaming)"]
    end

    Prog --> MW
    Prog --> OAuthEP
    MW --> OAuthRepo
    MW --> Tools
    OAuthEP --> OAuthRepo
    Tools --> ExRepo
    Tools --> Fmt
    Tools --> Tpl
    Prompts --> Tpl
    ExRepo --> Conn
    OAuthRepo --> Conn
    ExRepo --> Domain
    Fmt --> Domain
    EtlProg --> DL
    EtlProg --> Parsers
    EtlProg --> Conn
    Parsers --> Domain
```

---

## 4. Fluxos de Execução Principais

### 4.1 Pipeline de uma Requisição MCP (`POST /mcp`)

```mermaid
sequenceDiagram
    participant Client as Cliente IA (Gemini / CLI)
    participant Proxy as Nginx / Caddy (HTTPS)
    participant RL as ASP.NET RateLimiter
    participant Auth as ApiKeyAuthMiddleware
    participant MCP as ExegesisTools + Formatter
    participant DB as PostgreSQL 17

    Client->>Proxy: POST /mcp (Authorization: Bearer <JWT ou API Key>)
    Proxy->>RL: HTTP :8080 (X-Forwarded-For, X-Forwarded-Proto)
    RL->>RL: FixedWindow por IP (60 req/min, QueueLimit=0)
    alt Limite excedido
        RL-->>Client: 429 Too Many Requests (Retry-After: 60)
    end
    RL->>Auth: Encaminha requisição
    Auth->>Auth: Valida JWT HS256 (+ cache is_active 60s) ou MCP_API_KEY
    alt Não autenticado
        Auth-->>Client: 401 Unauthorized + WWW-Authenticate (RFC 9728)
    end
    Auth->>Auth: Peek não destrutivo do JSON-RPC (method:tool_name)
    Auth->>MCP: Executa ferramenta MCP (Stateless)
    MCP->>DB: Consulta SQL parametrizada (Dapper)
    DB-->>MCP: Linhas exatas do banco
    MCP-->>Client: 200 OK (Markdown determinístico)
    Auth--)DB: Task.Run assíncrono → INSERT oauth_usage_logs
```

### 4.2 Fluxo de Vinculação OAuth 2.1 + PKCE (Gemini Web)

```mermaid
sequenceDiagram
    participant Gemini as Gemini Web
    participant User as Navegador do Usuário
    participant OAuth as OAuthEndpoints (.NET 10)
    participant DB as PostgreSQL 17

    Gemini->>OAuth: POST /mcp (sem token)
    OAuth-->>Gemini: 401 + WWW-Authenticate (resource_metadata)
    Gemini->>OAuth: GET /.well-known/oauth-protected-resource/mcp
    Gemini->>OAuth: GET /.well-known/oauth-authorization-server
    Gemini->>OAuth: POST /oauth/register (RFC 7591 DCR)
    OAuth->>DB: INSERT oauth_clients
    OAuth-->>Gemini: client_id gerado
    Gemini->>User: Redireciona para GET /oauth/authorize (PKCE S256)
    User->>OAuth: POST /oauth/authorize (login/signup + CSRF HMAC)
    OAuth->>DB: Valida PBKDF2 / cria oauth_users + INSERT oauth_auth_codes (hash)
    OAuth-->>User: 302 redirect_uri?code=...&state=...
    User->>Gemini: Entrega authorization_code
    Gemini->>OAuth: POST /oauth/token (code + code_verifier)
    OAuth->>DB: Valida PKCE S256, consome code, grava refresh_token (hash)
    OAuth-->>Gemini: JWT Access Token (1h) + Refresh Token (30d)
```

---

## 5. Atributos de Qualidade e Trade-offs

| Atributo | Estratégia Arquitetural | Trade-off Assumido |
| :--- | :--- | :--- |
| **Zero Alucinação** | Toda resposta nasce de consulta SQL determinística e alinhamento conservador (nunca inferência probabilística). | `273` variantes da Família 35 permanecem explicitamente sem tag morfológica em vez de receberem chute. |
| **Baixa Memória (1 GB VM)** | Transporte MCP `Stateless`, sem ORM pesado (Dapper puro), sem Redis externo (rate limit e cache de revogação nativos em memória leve). | Instância única (vertical); se escalar horizontalmente no futuro, o cache de revogação de 60s e o rate limit precisariam de store distribuído. |
| **Independência de Vendor** | OAuth 2.1 + PKCE embutido no próprio servidor usando PostgreSQL existente (sem Auth0/Keycloak/Cognito). | Mantemos nosso próprio código criptográfico (`OAuthCrypto`), mitigado por primitivas nativas do `.NET 10` e cobertura de testes unitários/E2E. |
| **Atualização Segura** | Separação total entre tabelas de corpus (recriáveis via ETL) e tabelas `oauth_*` (preservadas sempre). | Re-ETL demora ~`6 min` na VM de `1/8 OCPU`, porém ocorre raramente e sem derrubar contas de usuários. |
