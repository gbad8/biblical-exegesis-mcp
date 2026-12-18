using System.Security.Cryptography;
using System.Text;

namespace BiblicalExegesisMcp.Server.Middleware;

public sealed class ApiKeyAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string? _apiKey;
    private readonly bool _requireApiKey;
    private readonly bool _allowQueryApiKey;
    private readonly bool _protectHealth;

    public ApiKeyAuthMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _apiKey = configuration["MCP_API_KEY"] ?? Environment.GetEnvironmentVariable("MCP_API_KEY");
        _requireApiKey = ParseBool(configuration["REQUIRE_API_KEY"] ?? Environment.GetEnvironmentVariable("REQUIRE_API_KEY"));
        _allowQueryApiKey = ParseBool(configuration["ALLOW_QUERY_API_KEY"] ?? Environment.GetEnvironmentVariable("ALLOW_QUERY_API_KEY"));
        _protectHealth = ParseBool(configuration["PROTECT_HEALTH"] ?? Environment.GetEnvironmentVariable("PROTECT_HEALTH"));

        if (_requireApiKey && string.IsNullOrWhiteSpace(_apiKey))
            throw new InvalidOperationException(
                "REQUIRE_API_KEY=true, mas MCP_API_KEY não foi definida no ambiente.");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // /health/live always stays accessible for Docker/OCI probes
        if (context.Request.Path.Equals("/health/live", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (!_protectHealth && context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            await _next(context);
            return;
        }

        var authHeader = context.Request.Headers.Authorization.ToString();
        string? provided = null;

        if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            provided = authHeader["Bearer ".Length..].Trim();
        else if (context.Request.Headers.TryGetValue("X-API-Key", out var headerKey))
            provided = headerKey.ToString().Trim();
        else if (_allowQueryApiKey && context.Request.Query.TryGetValue("api_key", out var queryKey))
            provided = queryKey.ToString().Trim();

        if (string.IsNullOrEmpty(provided) || !FixedTimeEquals(provided, _apiKey))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync("""{"error":"Unauthorized: valid Bearer token required."}""");
            return;
        }

        await _next(context);
    }

    private static bool ParseBool(string? raw)
        => string.Equals(raw?.Trim(), "true", StringComparison.OrdinalIgnoreCase)
           || string.Equals(raw?.Trim(), "1", StringComparison.Ordinal);

    private static bool FixedTimeEquals(string a, string b)
    {
        var bytesA = Encoding.UTF8.GetBytes(a);
        var bytesB = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(bytesA, bytesB);
    }
}
