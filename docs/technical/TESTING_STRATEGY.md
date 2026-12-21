# Estratégia de Testes e Garantia de Qualidade

A confiabilidade acadêmica (**zero alucinação**) e a segurança de produção do **Biblical Exegesis MCP Server** são verificadas por uma pirâmide de testes automatizados (unitários xUnit em container) combinada a um protocolo de validação End-to-End pós-ETL e pós-deploy.

---

## 1. Execução da Suíte Automatizada (Container Isolado)

Todo o ambiente de testes roda via [`Dockerfile.test`](../../Dockerfile.test) sem exigir `.NET SDK` instalado no host:

```bash
docker build -f Dockerfile.test -t biblical-exegesis-mcp-tests . \
  && docker run --rm biblical-exegesis-mcp-tests
```

**Critério de aprovação (Gate obrigatório):** **`94 / 94` testes aprovados**, `0` erros e `0` warnings críticos de compilação.

---

## 2. Mapa das 8 Suítes xUnit (`src/BiblicalExegesisMcp.Tests/`)

| Classe de Teste | Escopo Verificado | Exemplos de Cenários Cobertos |
| :--- | :--- | :--- |
| **`DomainTests.cs`** | Normalizadores grego/Strong, `RobinsonMorphDecoder`, `ReferenceParser` e catálogo NT. | Remoção de diacríticos politônicos + `ς→σ`; decodificação Robinson (`V-AAI-3S`, `N-GSF`); aliases PT/EN de livros e limites de faixa (máx. 30 versos). |
| **`OldTestamentTests.cs`** | `HebrewNormalizer`, `OshmMorphDecoder`, Strong `Hxxxx`, `TahotParser`, `BdbLexiconParser`, `TbeshParser`. | Remoção de *niqqud*/cantilação; decodificação de Hebraico e Aramaico Bíblico (*binyanim*, prefixos compostos); materialização de leituras `Q(K)` *Ketiv*; descarte de definições não-CC-BY no `TBESH`. |
| **`AnalyticsAndF35Tests.cs`** | Alinhador Família 35 em 5 níveis, divisão de travessões (`—`/`–`), `MorphPatternTranslator`, `diff_editions` e `vocabulary_stats`. | Quebra de tokens fundidos (`Χριστός—οὐκ`); níveis `exact → lemma_only → untagged` sem chute; tradução de `"imperativo aoristo passivo"`, `"hiphil perfeito"` e `"wayyiqtol"`. |
| **`Bloco2DatasetsTests.cs`** | `CrossReferenceParser`, `TipnrParser`, `LxxBrentonParser`, `TvtmsVersificationParser` e `PortugueseEntityAliases`. | Grafo OpenBible sem texto ESV; parsing de genealogias TIPNR; desambiguação PT→EN (`Tiago → James`, `Arão → Aaron`); ajuste de versificação `Sl 23 ↔ LXX Sl 22`; separação protocanônico vs. deuterocanônico. |
| **`Bloco3PromptsAndSecurityTests.cs`** | `StudyTemplates` (5 workflows + `list`) e `ApiKeyAuthMiddleware` (modo aberto, Bearer key, `X-API-Key`, `?api_key`, `PROTECT_HEALTH`). | Adaptação automática AT vs. NT nos roteiros; rejeição `401` sem credencial válida; proteção opcional de `/health`. |
| **`Bloco4OAuthTests.cs`** | `OAuthCrypto` (`PBKDF2-SHA256`, PKCE `S256`, JWT `HS256`, CSRF HMAC stateless), `OAuthOptions` e validação JWT no `ApiKeyAuthMiddleware`. | Verificação de senha em tempo constante; rejeição de `code_verifier` inválido/curto; expiração e assinatura JWT; cabeçalho `WWW-Authenticate` RFC 9728 em `401`. |
| **`ParserTests.cs`** | `StrongsGreekParser`, `AbbottSmithParser`, `StepBibleLexiconParser`, `TagntParser` e `HtmlToMarkdownConverter`. | Extração de sinônimos e equivalentes LXX do TEI XML; flags `in_tr`/`in_byz`/`in_na28`/`in_sbl`; conversão HTML→Markdown limpa. |
| **`InfrastructureTests.cs`** | Construção de conexão, contratos de repositórios e helpers SQL. | Sanitização de limites/paginação e validações de parâmetros inválidos (`ArgumentException`). |

---

## 3. Protocolo de Verificação End-to-End (Pós-ETL e Pós-Deploy)

Após subir uma nova instância ou executar `--run-etl`, valide os 4 estágios abaixo:

### Estágio 1 — Integridade do Corpus (`/health`)
```bash
curl -s https://<seu-dominio>/health | jq .
```
Confirme:
- `"status": "healthy"` e `"database": true`.
- Exatamente **20 fontes** em `sources[]`.
- Contagens esperadas:
  - `lexiconEntries`: `24305` | `abbottSmithEntries`: `5896` | `lsjEntries`: `10957` | `bdbEntries`: `12297`
  - `tagntTokens`: `145593` | `f35Tokens`: `140258` | `otTokens`: `306943`
  - `crossReferences`: `344799` | `biblicalEntities`: `4288` | `lxxVerses`: `28280` | `versificationMappings`: `4232`

### Estágio 2 — Descoberta OAuth 2.1 (Gemini Web)
```bash
curl -i -X POST https://<seu-dominio>/mcp
# Esperado: HTTP 401 com cabeçalho WWW-Authenticate apontando para /.well-known/oauth-protected-resource/mcp

curl -s https://<seu-dominio>/.well-known/oauth-protected-resource/mcp | jq .
curl -s https://<seu-dominio>/.well-known/oauth-authorization-server | jq .
```

### Estágio 3 — Fluxo MCP Autenticado (`tools/list` + `prompts/list`)
Com `MCP_API_KEY` (ou JWT OAuth emitido):
- Verificar retorno das **13 tools** em `tools/list` e **5 prompts** em `prompts/list`.
- Executar chamadas smoke-test representativas:
  - `parse_verse("Gn 1:1")` (AT Massorético) e `parse_verse("Jo 1:1")` (NT Família 35).
  - `diff_editions("1Jo 5", "f35", "tr")` e `diff_editions("Gn 27", "mt", "ketiv")`.
  - `get_lxx_verse("Sl 23:1")` (confirmar deslocamento `TVTMS → LXX Sl 22:1`).
  - `lookup_entity("Tiago")` (confirmar desambiguação PT→EN).
  - `get_study_template("exegese_pericope", "Is 7:14")`.

### Estágio 4 — Verificação de Qualidade "Zero Alucinação"
- Nenhuma ferramenta deve devolver `null` silencioso ou texto inventado para referências inexistentes (ex.: `Mt 99:1`, `G99999`).
- Tokens `untagged_f35_variant` devem permanecer explicitamente sinalizados sem morfologia fabricada.
- Nenhuma execução de ETL deve alterar registros em `oauth_users` ou `oauth_usage_logs`.
