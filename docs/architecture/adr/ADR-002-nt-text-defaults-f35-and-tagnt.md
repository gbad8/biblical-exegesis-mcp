# ADR-002 — Família 35 como Padrão NT + TAGNT + Alinhamento Conservador em 5 Níveis

- **Status:** Aceita
- **Data:** 2026-12-18

## Contexto

O Novo Testamento Grego possui tradições textuais distintas relevantes para a exegese (Família 35 / Texto Bizantino, Textus Receptus, NA28/SBL). O requisito de produto estabeleceu a **Família 35 (Wilbur Pickering)** como edição padrão do NT, mantendo acesso comparativo ao **Textus Receptus (TR)**, **Bizantino (Byz)**, **NA28** e **SBL**. Porém, o arquivo público da Família 35 (`eBible grcf35_vpl.zip`) não traz etiquetas de Strong ou morfologia de Robinson, enquanto o `STEPBible TAGNT` traz anotação completa para TR/Byz/NA28/SBL.

## Decisão

1. Manter **`f35_verses`** e **`f35_tokens`** com o texto grego 100% fiel à Família 35 e configurar `f35` como edição padrão do NT em todas as tools.
2. Ingerir o **`TAGNT`** integral em **`nt_tokens`** com materialização das Colunas 6/7 e flags booleanas por edição (`in_tr`, `in_byz`, `in_na28`, `in_sbl`).
3. Implementar um **alinhador conservador em 5 níveis** (`Family35ParserAndAligner`) com pré-divisão de travessões fundidos (`—`/`–`), que só atribui Strong/lema/morfologia quando o mapeamento é determinístico (`exact → spelling → elision → unambiguous_form → lemma_only`), marcando explicitamente os casos genuinamente ambíguos como `untagged_f35_variant`.

## Alternativas Consideradas

- **Usar NA28 ou TR como único texto:** violaria a preferência teológica/acadêmica pela Família 35 e impediria `diff_editions` entre tradições.
- **Usar heurística probabilística ou LLM para etiquetar os 273 tokens restantes:** violaria o pilar **Zero Alucinação** do projeto.

## Consequências

- **Positivas:** `99,81%` de cobertura em Strong/lema e `99,74%` em morfologia na Família 35 (`140.258` tokens), com transparência absoluta nos `273` tokens não etiquetados e aparato comparativo completo contra TR/Byz/NA28/SBL.
- **Negativas / Trade-offs:** pequenas variantes exclusivas da F35 exibem `alignment_status = untagged_f35_variant` sem código morfológico até eventual publicação de corpus F35 nativamente etiquetado.
