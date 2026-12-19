using System.Net;
using System.Text;

namespace BiblicalExegesisMcp.Server.Auth;

public static class OAuthHtmlRenderer
{
    public static string RenderAuthorizePage(
        string clientName,
        string clientId,
        string redirectUri,
        string codeChallenge,
        string? state,
        string scope,
        string? resource,
        string csrfToken,
        OAuthOptions options,
        string activeTab = "login",
        string? errorMessage = null,
        string? prefillEmail = null,
        string? prefillName = null)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        var allowReg = options.AllowsRegistration;
        var requireInvite = options.RequiresInvite;
        var isRegisterTab = allowReg && string.Equals(activeTab, "register", StringComparison.OrdinalIgnoreCase);

        var hiddenFields = new StringBuilder();
        hiddenFields.AppendLine($"""<input type="hidden" name="client_id" value="{H(clientId)}">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="redirect_uri" value="{H(redirectUri)}">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="code_challenge" value="{H(codeChallenge)}">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="code_challenge_method" value="S256">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="state" value="{H(state)}">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="scope" value="{H(scope)}">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="resource" value="{H(resource)}">""");
        hiddenFields.AppendLine($"""<input type="hidden" name="csrf_token" value="{H(csrfToken)}">""");
        var hidden = hiddenFields.ToString();

        var errorHtml = string.IsNullOrWhiteSpace(errorMessage)
            ? string.Empty
            : $"""<div class="alert" role="alert">{H(errorMessage)}</div>""";

        var tabsHtml = allowReg
            ? $"""
              <div class="tabs">
                <button type="button" id="tab-login" class="tab {(isRegisterTab ? "" : "active")}" onclick="showTab('login')">Entrar</button>
                <button type="button" id="tab-register" class="tab {(isRegisterTab ? "active" : "")}" onclick="showTab('register')">Criar Conta</button>
              </div>
              """
            : string.Empty;

        var inviteFieldHtml = requireInvite
            ? """
              <label for="reg-invite">Código de Convite</label>
              <input id="reg-invite" name="invite_code" type="text" required autocomplete="off" placeholder="Digite o código recebido">
              """
            : string.Empty;

        var registerFormHtml = allowReg
            ? $"""
              <form id="form-register" method="post" action="/oauth/authorize" style="display:{(isRegisterTab ? "block" : "none")}">
                {hidden}
                <input type="hidden" name="action" value="register">
                <label for="reg-name">Nome completo</label>
                <input id="reg-name" name="display_name" type="text" required maxlength="120" value="{H(prefillName)}" placeholder="Seu nome">
                <label for="reg-email">E-mail</label>
                <input id="reg-email" name="email" type="email" required maxlength="255" value="{H(prefillEmail)}" placeholder="voce@exemplo.com">
                <label for="reg-pass">Senha (mínimo 8 caracteres)</label>
                <input id="reg-pass" name="password" type="password" required minlength="8" maxlength="128" autocomplete="new-password" placeholder="Crie uma senha forte">
                {inviteFieldHtml}
                <button type="submit" class="btn">Criar Conta e Autorizar</button>
              </form>
              """
            : string.Empty;

        return $$"""
            <!DOCTYPE html>
            <html lang="pt-BR">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Autorizar Acesso — Biblical Exegesis MCP</title>
              <style>
                :root { color-scheme: light dark; --bg: #0f172a; --card: #1e293b; --fg: #f8fafc; --muted: #94a3b8; --border: #334155; --accent: #3b82f6; --accent-hover: #2563eb; --err-bg: #450a0a; --err-fg: #fecaca; }
                @media (prefers-color-scheme: light) {
                  :root { --bg: #f1f5f9; --card: #ffffff; --fg: #0f172a; --muted: #475569; --border: #cbd5e1; --accent: #2563eb; --accent-hover: #1d4ed8; --err-bg: #fee2e2; --err-fg: #991b1b; }
                }
                * { box-sizing: border-box; }
                body { margin: 0; min-height: 100vh; display: flex; align-items: center; justify-content: center; background: var(--bg); color: var(--fg); font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif; padding: 16px; }
                .card { width: 100%; max-width: 420px; background: var(--card); border: 1px solid var(--border); border-radius: 14px; padding: 28px; box-shadow: 0 12px 30px rgba(0,0,0,.22); }
                h1 { margin: 0 0 6px; font-size: 1.25rem; }
                .sub { margin: 0 0 18px; color: var(--muted); font-size: .9rem; line-height: 1.4; }
                .badge { display: inline-block; padding: 4px 10px; border-radius: 999px; font-size: .78rem; border: 1px solid var(--border); color: var(--muted); margin-bottom: 16px; }
                .tabs { display: flex; gap: 8px; margin-bottom: 18px; }
                .tab { flex: 1; padding: 9px; border-radius: 8px; border: 1px solid var(--border); background: transparent; color: var(--muted); font-weight: 600; cursor: pointer; }
                .tab.active { background: var(--accent); border-color: var(--accent); color: #fff; }
                label { display: block; font-size: .85rem; font-weight: 600; margin: 12px 0 5px; }
                input[type="text"], input[type="email"], input[type="password"] { width: 100%; padding: 10px 12px; border-radius: 8px; border: 1px solid var(--border); background: var(--bg); color: var(--fg); font-size: .95rem; }
                .btn { width: 100%; margin-top: 18px; padding: 11px; border: none; border-radius: 8px; background: var(--accent); color: #fff; font-size: .95rem; font-weight: 600; cursor: pointer; }
                .btn:hover { background: var(--accent-hover); }
                .alert { background: var(--err-bg); color: var(--err-fg); padding: 10px 12px; border-radius: 8px; font-size: .88rem; margin-bottom: 14px; }
                .foot { margin-top: 18px; font-size: .78rem; color: var(--muted); text-align: center; line-height: 1.4; }
              </style>
            </head>
            <body>
              <main class="card">
                <h1>Biblical Exegesis MCP</h1>
                <p class="sub"><strong>{{H(clientName)}}</strong> solicita acesso de leitura às ferramentas de exegese bíblica (AT Massorético, LXX e NT Grego).</p>
                <div class="badge">Escopo: {{H(scope)}} • OAuth 2.1 + PKCE</div>
                {{errorHtml}}
                {{tabsHtml}}
                <form id="form-login" method="post" action="/oauth/authorize" style="display:{{(isRegisterTab ? "none" : "block")}}">
                  {{hidden}}
                  <input type="hidden" name="action" value="login">
                  <label for="login-email">E-mail</label>
                  <input id="login-email" name="email" type="email" required maxlength="255" value="{{H(prefillEmail)}}" autocomplete="email" placeholder="voce@exemplo.com">
                  <label for="login-pass">Senha</label>
                  <input id="login-pass" name="password" type="password" required maxlength="128" autocomplete="current-password" placeholder="Sua senha">
                  <button type="submit" class="btn">Entrar e Autorizar</button>
                </form>
                {{registerFormHtml}}
                <p class="foot">Conexão segura OAuth 2.1. Você pode revogar este acesso a qualquer momento.</p>
              </main>
              <script>
                function showTab(name) {
                  var fl = document.getElementById('form-login');
                  var fr = document.getElementById('form-register');
                  var tl = document.getElementById('tab-login');
                  var tr = document.getElementById('tab-register');
                  if (!fr) return;
                  var isReg = name === 'register';
                  fl.style.display = isReg ? 'none' : 'block';
                  fr.style.display = isReg ? 'block' : 'none';
                  tl.className = 'tab' + (isReg ? '' : ' active');
                  tr.className = 'tab' + (isReg ? ' active' : '');
                }
              </script>
            </body>
            </html>
            """;
    }

    public static string RenderErrorPage(string title, string detail)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);
        return $$"""
            <!DOCTYPE html>
            <html lang="pt-BR">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>{{H(title)}} — Biblical Exegesis MCP</title>
              <style>
                body { font-family: system-ui, sans-serif; background: #0f172a; color: #f8fafc; display: flex; align-items: center; justify-content: center; min-height: 100vh; margin: 0; padding: 16px; }
                .box { max-width: 460px; background: #1e293b; border: 1px solid #334155; border-radius: 12px; padding: 24px; }
                h1 { margin: 0 0 10px; font-size: 1.2rem; color: #fca5a5; }
                p { margin: 0; color: #cbd5e1; line-height: 1.5; }
              </style>
            </head>
            <body>
              <div class="box">
                <h1>{{H(title)}}</h1>
                <p>{{H(detail)}}</p>
              </div>
            </body>
            </html>
            """;
    }
}
