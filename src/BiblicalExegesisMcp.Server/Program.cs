using System.Threading.RateLimiting;
using BiblicalExegesisMcp.Infrastructure.Database;
using BiblicalExegesisMcp.Infrastructure.Repositories;
using BiblicalExegesisMcp.Server.Auth;
using BiblicalExegesisMcp.Server.Middleware;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Server;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var dataSource = PostgresConnectionFactory.CreateDataSource(
    builder.Configuration.GetConnectionString("Postgres"));

var oauthOptions = OAuthOptions.FromConfiguration(builder.Configuration);

builder.Services.AddSingleton<NpgsqlDataSource>(dataSource);
builder.Services.AddSingleton<ExegesisRepository>();
builder.Services.AddSingleton(oauthOptions);
builder.Services.AddSingleton<IOAuthRepository, OAuthRepository>();

// Trust reverse-proxy headers from Nginx / Caddy / Cloudflare on internal Docker network
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// CORS for OAuth 2.1 discovery & token endpoints (browser/inspector MCP clients)
builder.Services.AddCors(options =>
{
    options.AddPolicy("oauth-cors", policy =>
        policy.AllowAnyOrigin()
              .WithMethods("GET", "POST", "OPTIONS")
              .AllowAnyHeader());
});

// Built-in ASP.NET Core 10 per-IP rate limiting (zero external dependencies, negligible RAM)
var rateLimitRaw = builder.Configuration["RATE_LIMIT_PER_MINUTE"]
                   ?? Environment.GetEnvironmentVariable("RATE_LIMIT_PER_MINUTE");
int rateLimitPerMinute = int.TryParse(rateLimitRaw, out var parsedLimit) ? parsedLimit : 60;

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsync(
            """{"error":"Too Many Requests: rate limit exceeded. Try again in 60 seconds."}""",
            token);
    };

    options.AddPolicy("mcp-fixed", httpContext =>
    {
        if (rateLimitPerMinute <= 0)
            return RateLimitPartition.GetNoLimiter("disabled");

        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(clientIp, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = rateLimitPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        });
    });

    options.AddPolicy("oauth-strict", httpContext =>
    {
        if (rateLimitPerMinute <= 0)
            return RateLimitPartition.GetNoLimiter("disabled");

        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter($"oauth:{clientIp}", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Min(20, Math.Max(10, rateLimitPerMinute)),
            Window = TimeSpan.FromMinutes(1),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        });
    });
});

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new()
        {
            Name = "biblical-exegesis-mcp",
            Version = "2.4.0"
        };
    })
    .WithHttpTransport(options =>
    {
        options.Stateless = true;
    })
    .WithToolsFromAssembly()
    .WithPromptsFromAssembly();

var app = builder.Build();

// Ensure OAuth & usage audit tables exist on startup (idempotent — zero re-ETL needed!)
try
{
    var oauthRepo = app.Services.GetRequiredService<IOAuthRepository>();
    await oauthRepo.EnsureSchemaAsync();

    if (!string.IsNullOrWhiteSpace(oauthOptions.BootstrapAdminEmail) &&
        !string.IsNullOrWhiteSpace(oauthOptions.BootstrapAdminPassword))
    {
        var adminHash = OAuthCrypto.HashPassword(oauthOptions.BootstrapAdminPassword);
        await oauthRepo.EnsureBootstrapAdminAsync(oauthOptions.BootstrapAdminEmail, "Administrador", adminHash);
    }

    if (!string.IsNullOrWhiteSpace(oauthOptions.BootstrapInviteCode))
    {
        await oauthRepo.EnsureBootstrapInviteAsync(oauthOptions.BootstrapInviteCode, "Convite inicial (.env)");
    }
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Aviso ao inicializar tabelas OAuth no startup (tentará novamente nas requisições).");
}

app.UseForwardedHeaders();
app.UseCors();
app.UseRateLimiter();
app.UseMiddleware<ApiKeyAuthMiddleware>();

app.MapOAuthEndpoints();

app.MapGet("/health/live", async (ExegesisRepository repo, CancellationToken ct) =>
{
    try
    {
        var ok = await repo.PingAsync(ct);
        return Results.Json(new
        {
            status = ok ? "alive" : "unhealthy",
            database = ok
        }, statusCode: ok ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex)
    {
        return Results.Json(new
        {
            status = "unhealthy",
            error = ex.Message
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).DisableRateLimiting();

app.MapGet("/health", async (ExegesisRepository repo, CancellationToken ct) =>
{
    try
    {
        var status = await repo.CheckHealthAsync(ct);
        var ready = status.LexiconCount > 0 && status.TagntTokenCount > 0 && status.OtTokenCount > 0;
        return Results.Json(new
        {
            status = ready ? "healthy" : "degraded_incomplete_data",
            database = status.DatabaseConnected,
            oauthEnabled = oauthOptions.Enabled,
            oauthRegistrationMode = oauthOptions.RegistrationMode,
            counts = new
            {
                lexiconEntries = status.LexiconCount,
                abbottSmithEntries = status.AbbottSmithCount,
                lsjEntries = status.LsjCount,
                bdbEntries = status.BdbCount,
                tagntTokens = status.TagntTokenCount,
                f35Tokens = status.F35TokenCount,
                otTokens = status.OtTokenCount,
                crossReferences = status.CrossReferencesCount,
                biblicalEntities = status.BiblicalEntitiesCount,
                lxxVerses = status.LxxVersesCount,
                versificationMappings = status.VersificationMappingsCount
            },
            sources = status.Sources
        }, statusCode: ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex)
    {
        return Results.Json(new
        {
            status = "unhealthy",
            error = ex.Message
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).RequireRateLimiting("mcp-fixed");

app.MapMcp("/mcp").RequireRateLimiting("mcp-fixed");

app.Run();
