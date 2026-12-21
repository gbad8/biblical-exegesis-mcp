# ADR-006 — Exposição Dual dos Roteiros Exegéticos (MCP Prompts + Tool `get_study_template`)

- **Status:** Aceita
- **Data:** 2026-12-18

## Contexto

O protocolo MCP define a primitiva **`Prompts`** (`prompts/list` e `prompts/get`) para oferecer fluxos guiados pelo servidor. Contudo, na prática, nem todos os clientes MCP expõem `Prompts` ao usuário final da mesma forma — em especial o **Gemini Web**, que descobre e invoca **Tools** automaticamente durante a conversa, mas nem sempre apresenta um seletor de MCP Prompts nativo.

## Decisão

Centralizar toda a lógica dos **5 roteiros exegéticos** (`exegese_pericope`, `estudo_palavra`, `aparato_critico`, `panorama_entidade`, `preparo_expositivo`) em uma única classe pura de domínio ([`StudyTemplates.cs`](../../../src/BiblicalExegesisMcp.Domain/Prompts/StudyTemplates.cs)) e expô-la por **dois pontos de entrada simultâneos**:
1. **5 `[McpServerPrompt]` nativos** em [`ExegesisPrompts.cs`](../../../src/BiblicalExegesisMcp.Server/Prompts/ExegesisPrompts.cs) para clientes MCP completos (Antigravity, Gemini CLI, IDEs).
2. **13ª Tool `get_study_template`** em [`ExegesisTools.cs`](../../../src/BiblicalExegesisMcp.Server/Tools/ExegesisTools.cs) permitindo que usuários do Gemini Web acionem qualquer roteiro em linguagem natural (ex.: *"Use o roteiro `exegese_pericope` em Isaías 7:14"*).

## Alternativas Consideradas

- **Expor apenas `[McpServerPrompt]`:** deixaria usuários do Gemini Web incapazes de usar os roteiros estruturados.
- **Expor apenas como Tool:** abriria mão da conformidade plena com a especificação de Prompts do protocolo MCP em clientes avançados.

## Consequências

- **Positivas:** zero duplicação de lógica (fonte única em `StudyTemplates.cs`), compatibilidade universal em todos os clientes MCP atuais e roteiros que se adaptam automaticamente ao testamento do alvo (AT vs. NT).
- **Negativas / Trade-offs:** adiciona 1 ferramenta extra na lista de `tools/list` (`13` no total), impacto desprezível no contexto do LLM.
