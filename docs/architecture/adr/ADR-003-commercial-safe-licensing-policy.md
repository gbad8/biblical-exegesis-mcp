# ADR-003 — Política Estrita de Licenciamento Commercial-Safe para Datasets

- **Status:** Aceita
- **Data:** 2026-12-18

## Contexto

Durante a expansão do servidor para o Antigo Testamento, Septuaginta, Referências Cruzadas e Entidades Bíblicas, diversos datasets bíblicos populares disponíveis no GitHub apresentam restrições jurídicas sérias (cláusulas **NonCommercial — `NC`**, licenças virais **`GPL-3.0`** ou textos bíblicos modernos com copyright restritivo como a ESV). O projeto pode evoluir futuramente para produto comercial ou SaaS, exigindo segurança jurídica desde a ingestão.

## Decisão

Estabelecer uma política inegociável de que **100% dos datasets ingeridos** devem estar sob **Domínio Público**, **CC0** ou **CC BY 4.0** (com atribuição explícita no `README.md` e em `ETL_AND_DATASETS.md`):
- **LXX:** adotar **Septuaginta Grega de Brenton (`eBible grcbrent_vpl.zip`, Domínio Público)** + mapeamento de versificação **STEPBible `TVTMS` (`CC BY 4.0`)**, rejeitando Rahlfs 1935 (`CC BY-NC-SA` / DBG) e Swete (`GPL-3.0`).
- **Referências Cruzadas:** adotar **OpenBible.info (`CC BY 4.0`)** ingerindo exclusivamente o grafo de pares + votos (sem texto ESV).
- **Léxico Hebraico:** descartar definições de terceiros dentro do `TBESH` (usando apenas metadados CC BY 4.0) e ingerir o **Brown-Driver-Briggs** integral de Domínio Público da `OpenScriptures`.
- **Entidades:** adotar **STEPBible `TIPNR` (`CC BY 4.0`)**.

## Alternativas Consideradas

- **Ingerir Rahlfs 1935 ou Swete-1930 com morfologia pronta:** daria morfologia direta na LXX, mas contaminaria juridicamente o banco com `NC` ou `GPL-3.0`, impedindo uso comercial futuro.

## Consequências

- **Positivas:** liberdade jurídica total para hospedagem pública, integração com serviços comerciais de IA ou licenciamento futuro de interface web, respeitando apenas a atribuição `CC BY 4.0`.
- **Negativas / Trade-offs:** a LXX de Brenton não traz tags morfológicas token a token — mitigado pela busca normalizada (`GIN pg_trgm`) e pela ponte lexical determinística via equivalentes hebraicos do **Abbott-Smith** em `get_lxx_verse`.
