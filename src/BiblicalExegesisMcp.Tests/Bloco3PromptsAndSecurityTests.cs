using BiblicalExegesisMcp.Domain.Prompts;
using BiblicalExegesisMcp.Server.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BiblicalExegesisMcp.Tests;

public sealed class Bloco3PromptsAndSecurityTests
{
    [Fact]
    public void StudyTemplates_AdaptsExegesePericopeForOldAndNewTestament()
    {
        var ot = StudyTemplates.Build("exegese_pericope", "Is 7:14");
        Assert.Contains("parse_verse(reference=\"Is 7:14\"", ot);
        Assert.Contains("get_lxx_verse(reference=\"Is 7:14\"", ot);
        Assert.Contains("direction=\"nt_only\"", ot);
        Assert.Contains("BDB", ot);

        var nt = StudyTemplates.Build("exegese_pericope", "1Jo 5:6-8");
        Assert.Contains("edition=\"f35\"", nt);
        Assert.Contains("diff_editions", nt);
        Assert.Contains("direction=\"ot_only\"", nt);
        Assert.Contains("Abbott-Smith", nt);

        var deutero = StudyTemplates.Build("exegese_pericope", "Sabedoria 2:12");
        Assert.Contains("compare_mt=false", deutero);
    }

    [Fact]
    public void StudyTemplates_HandlesAllWorkflowsAndUnknownGracefully()
    {
        var list = StudyTemplates.Build("list");
        foreach (var wf in StudyTemplates.SupportedWorkflows)
            Assert.Contains(wf, list);

        var word = StudyTemplates.Build("estudo_palavra", "H2617");
        Assert.Contains("lookup_strong(code=\"H2617\"", word);
        Assert.Contains("edition=\"mt\"", word);

        var critOt = StudyTemplates.Build("aparato_critico", "Gn 27");
        Assert.Contains("edition_a=\"mt\"", critOt);
        Assert.Contains("edition_b=\"ketiv\"", critOt);

        var critNt = StudyTemplates.Build("aparato_critico", "1Jo 5");
        Assert.Contains("edition_a=\"f35\"", critNt);
        Assert.Contains("edition_b=\"tr\"", critNt);

        var entity = StudyTemplates.Build("panorama_entidade", "Tiago");
        Assert.Contains("lookup_entity(query=\"Tiago\"", entity);

        var expo = StudyTemplates.Build("preparo_expositivo", "Ef 2:1-10");
        Assert.Contains("vocabulary_stats(scope=\"Eph 2\"", expo);

        var unknown = StudyTemplates.Build("inexistente");
        Assert.Contains("Roteiro desconhecido", unknown);
        Assert.Contains("exegese_pericope", unknown);
    }

    [Fact]
    public async Task ApiKeyAuthMiddleware_EnforcesBearerAndOptionalQueryKeyCorrectly()
    {
        const string secret = "super-secret-test-key-123";

        // 1. Default: ALLOW_QUERY_API_KEY = false -> Bearer & X-API-Key accepted, ?api_key rejected
        var strictConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MCP_API_KEY"] = secret,
                ["REQUIRE_API_KEY"] = "true",
                ["ALLOW_QUERY_API_KEY"] = "false"
            })
            .Build();

        bool nextCalled = false;
        var strictMw = new ApiKeyAuthMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }, strictConfig);

        // No key -> 401
        var ctxNoKey = new DefaultHttpContext();
        ctxNoKey.Request.Path = "/mcp";
        ctxNoKey.Response.Body = new MemoryStream();
        await strictMw.InvokeAsync(ctxNoKey);
        Assert.False(nextCalled);
        Assert.Equal(401, ctxNoKey.Response.StatusCode);

        // Query key when disabled -> 401
        var ctxQueryBlocked = new DefaultHttpContext();
        ctxQueryBlocked.Request.Path = "/mcp";
        ctxQueryBlocked.Request.QueryString = new QueryString($"?api_key={secret}");
        ctxQueryBlocked.Response.Body = new MemoryStream();
        await strictMw.InvokeAsync(ctxQueryBlocked);
        Assert.False(nextCalled);
        Assert.Equal(401, ctxQueryBlocked.Response.StatusCode);

        // Bearer token -> 200
        var ctxBearer = new DefaultHttpContext();
        ctxBearer.Request.Path = "/mcp";
        ctxBearer.Request.Headers.Authorization = $"Bearer {secret}";
        await strictMw.InvokeAsync(ctxBearer);
        Assert.True(nextCalled);

        // /health/live always open
        nextCalled = false;
        var ctxLive = new DefaultHttpContext();
        ctxLive.Request.Path = "/health/live";
        await strictMw.InvokeAsync(ctxLive);
        Assert.True(nextCalled);

        // 2. Opt-in: ALLOW_QUERY_API_KEY = true -> ?api_key accepted
        var queryConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MCP_API_KEY"] = secret,
                ["ALLOW_QUERY_API_KEY"] = "true"
            })
            .Build();

        nextCalled = false;
        var queryMw = new ApiKeyAuthMiddleware(_ => { nextCalled = true; return Task.CompletedTask; }, queryConfig);
        var ctxQueryAllowed = new DefaultHttpContext();
        ctxQueryAllowed.Request.Path = "/mcp";
        ctxQueryAllowed.Request.QueryString = new QueryString($"?api_key={secret}");
        await queryMw.InvokeAsync(ctxQueryAllowed);
        Assert.True(nextCalled);
    }
}
