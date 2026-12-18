using System.Text;
using BiblicalExegesisMcp.Domain.Models;

namespace BiblicalExegesisMcp.Server.Formatting;

public static partial class MarkdownFormatter
{
    public static string FormatCrossReferences(CrossReferenceResult result)
    {
        var sb = new StringBuilder(2048);
        sb.AppendLine($"# Referências Cruzadas — {result.SourceReference.DisplayPt}");

        var dirLabel = result.Direction switch
        {
            "ot_only" or "ot" or "at" => "Somente Antigo Testamento",
            "nt_only" or "nt" => "Somente Novo Testamento",
            _ => "Toda a Bíblia (AT + NT)"
        };

        sb.AppendLine($"- **Filtro:** {dirLabel} | **Votos mínimos:** {result.MinVotes}");
        sb.AppendLine($"- **Total encontrado:** **{result.TotalFound:N0}** | **Exibindo:** {result.Items.Count}");
        sb.AppendLine("- **Fonte:** OpenBible.info Cross-References (TSK + ponderação comunitária, CC BY 4.0)");
        sb.AppendLine();

        if (result.Items.Count == 0)
        {
            sb.AppendLine("_Nenhuma referência cruzada encontrada com os filtros atuais. Tente reduzir `min_votes` para `0` ou usar `direction=\"all\"`._");
            return sb.ToString();
        }

        int idx = 1;
        foreach (var item in result.Items)
        {
            var srcTag = result.SourceReference.StartVerse != result.SourceReference.EndVerse
                ? $" *(de {item.SourceRefPt})*"
                : string.Empty;

            sb.AppendLine($"### {idx}. {item.TargetRefPt} [{item.TargetTestament}] — relevância: **{item.Votes}** votos{srcTag}");
            if (!string.IsNullOrWhiteSpace(item.OriginalText))
                sb.AppendLine($"> **[{item.EditionLabel}]** {item.OriginalText}");
            sb.AppendLine();
            idx++;
        }

        return sb.ToString();
    }

    public static string FormatEntityLookup(EntityLookupResult result)
    {
        var sb = new StringBuilder(2048);
        sb.AppendLine($"# Entidades Bíblicas (TIPNR) — {result.QueryDescription}");
        if (!string.IsNullOrEmpty(result.ResolvedAliasNote))
            sb.AppendLine($"- {result.ResolvedAliasNote}");
        sb.AppendLine($"- **Entidades encontradas:** **{result.TotalMatched}**");
        sb.AppendLine("- **Fonte:** STEPBible TIPNR — Tyndale House, Cambridge (CC BY 4.0)");
        sb.AppendLine();

        if (result.Entities.Count == 0)
        {
            sb.AppendLine("_Nenhuma pessoa, lugar ou entidade encontrada. Tente buscar pelo nome em inglês/português, código Strong (`H0175`, `G2424`), forma hebraica/grega ou por referência de versículo (`verse_reference`)._");
            return sb.ToString();
        }

        // If multiple homonyms (e.g. multiple "James" / "Mary" / "Herod"), show a crisp disambiguation table first
        if (result.Entities.Count > 1)
        {
            sb.AppendLine("## Desambiguação (Homônimos / Correspondências)");
            sb.AppendLine("| # | Identificador TIPNR | Categoria | Strong | Ocorr. | Resumo |");
            sb.AppendLine("| :---: | :--- | :---: | :---: | :---: | :--- |");
            int i = 1;
            foreach (var d in result.Entities)
            {
                var e = d.Entity;
                var summary = e.Brief ?? e.Briefest ?? e.Description ?? "—";
                if (summary.Length > 110) summary = summary[..107] + "...";
                sb.AppendLine($"| {i} | `{e.UniqueName}` | {e.Category} | `{e.UnifiedStrong ?? "—"}` | {e.TotalRefs} | {EscapePipe(summary)} |");
                i++;
            }
            sb.AppendLine();
        }

        // Detailed cards for top entities (up to 6 to keep response focused)
        foreach (var d in result.Entities.Take(6))
        {
            var e = d.Entity;
            sb.AppendLine($"## {e.DisplayName} (`{e.UniqueName}`)");
            sb.AppendLine($"- **Categoria / Tipo:** {e.Category}" + (string.IsNullOrEmpty(e.EntityType) ? "" : $" ({e.EntityType})"));
            if (!string.IsNullOrEmpty(e.UnifiedStrong))
                sb.AppendLine($"- **Strong Unificado:** `{e.UnifiedStrong}`" + (e.AllStrongs.Length > 1 ? $" | **Todos os Strongs:** {string.Join(", ", e.AllStrongs.Take(12).Select(s => $"`{s}`"))}" : ""));
            if (e.OriginalForms.Length > 0)
            {
                // Prefer forms with diacritics/vowels over stripped forms when displaying
                var displayForms = e.OriginalForms.Take(8);
                sb.AppendLine($"- **Formas Originais:** {string.Join(", ", displayForms)}");
            }
            if (!string.IsNullOrEmpty(e.Description))
                sb.AppendLine($"- **Descrição:** {e.Description}");
            if (!string.IsNullOrEmpty(e.TribeOrArea))
                sb.AppendLine($"- **Tribo / Região:** {e.TribeOrArea}");

            if (e.Category == "PERSON")
            {
                if (!string.IsNullOrEmpty(e.Parents)) sb.AppendLine($"- **Pais:** {e.Parents}");
                if (!string.IsNullOrEmpty(e.Siblings)) sb.AppendLine($"- **Irmãos:** {e.Siblings}");
                if (!string.IsNullOrEmpty(e.Partners)) sb.AppendLine($"- **Cônjuge(s):** {e.Partners}");
                if (!string.IsNullOrEmpty(e.Offspring)) sb.AppendLine($"- **Filhos / Descendentes:** {e.Offspring}");
            }
            else if (e.Category == "PLACE")
            {
                if (!string.IsNullOrEmpty(e.FounderOrOrigin)) sb.AppendLine($"- **Fundador / Origem:** {e.FounderOrOrigin}");
                if (!string.IsNullOrEmpty(e.Inhabitants)) sb.AppendLine($"- **Habitantes citados:** {e.Inhabitants}");
                if (!string.IsNullOrEmpty(e.GoogleMapUrl)) sb.AppendLine($"- **Mapa:** {e.GoogleMapUrl}");
            }

            if (!string.IsNullOrEmpty(e.Brief))
                sb.AppendLine($"- **Resumo:** {e.Brief}");
            else if (!string.IsNullOrEmpty(e.ShortBio))
                sb.AppendLine($"- **Resumo:** {e.ShortBio}");

            // Include full encyclopedic article when only 1-2 entities matched
            if (result.Entities.Count <= 2 && !string.IsNullOrEmpty(e.Article))
            {
                sb.AppendLine();
                sb.AppendLine("### Nota Enciclopédica (TIPNR)");
                sb.AppendLine(e.Article);
            }

            if (d.SampleReferencesPt.Count > 0)
            {
                var suffix = e.TotalRefs > d.SampleReferencesPt.Count
                    ? $" *(mostrando {d.SampleReferencesPt.Count} de {e.TotalRefs} referências)*"
                    : $" *({d.SampleReferencesPt.Count} referências)*";
                sb.AppendLine($"- **Referências:** {string.Join("; ", d.SampleReferencesPt)}{suffix}");
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string FormatLxxComparison(LxxComparisonResult result)
    {
        var sb = new StringBuilder(2048);
        sb.AppendLine($"# Septuaginta Grega (LXX) — {result.Reference.DisplayPt}");
        sb.AppendLine("- **Texto LXX:** Septuaginta Grega de Brenton / *Codex Vaticanus* (Domínio Público — eBible.org `grcbrent`)");
        if (result.CompareMt)
            sb.AppendLine("- **Paralelo Hebraico:** Texto Massorético (WLC / Leningrado — STEPBible TAHOT)");
        sb.AppendLine();

        foreach (var v in result.Verses)
        {
            sb.AppendLine($"## {v.StdRefPt}");
            if (v.HasVersificationShift && v.LxxRefDisplay is not null)
            {
                sb.AppendLine($"- **Mapeamento de Versificação (TVTMS):** `{v.StdRefPt}` (TM/PT) ↔ **LXX `{v.LxxRefDisplay}`**"
                              + (string.IsNullOrEmpty(v.VersificationNote) ? "" : $" — {v.VersificationNote}"));
            }
            else if (v.LxxRefDisplay is not null)
            {
                sb.AppendLine($"- **Referência LXX:** `{v.LxxRefDisplay}`");
            }

            if (!string.IsNullOrEmpty(v.LxxGreekText))
                sb.AppendLine($"> **LXX (Grego):** {v.LxxGreekText}");
            else
                sb.AppendLine("> **LXX (Grego):** *(versículo ausente na edição Brenton da Septuaginta)*");

            if (result.CompareMt)
            {
                if (!string.IsNullOrEmpty(v.MtHebrewText))
                    sb.AppendLine($"> **TM (Hebraico):** {v.MtHebrewText}");
                else
                    sb.AppendLine("> **TM (Hebraico):** *(não aplicável / ausente no Texto Massorético)*");
            }

            if (v.LexiconLinks.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("### Ponte Lexical (Grego LXX → Léxico & Equivalentes Hebraicos Abbott-Smith)");
                sb.AppendLine("| Palavra LXX | Strong | Lema | Glosa | Equivalentes Hebraicos LXX (Abbott-Smith) |");
                sb.AppendLine("| :--- | :---: | :--- | :--- | :--- |");
                foreach (var link in v.LexiconLinks)
                {
                    sb.AppendLine($"| **{link.GreekWord}** | `{link.StrongCode}` | {link.Lemma} | {EscapePipe(link.ShortGloss ?? "—")} | {EscapePipe(link.LxxHebrewEquivalents ?? "—")} |");
                }
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string FormatLxxSearch(LxxSearchResult result, int limit, int offset)
    {
        var sb = new StringBuilder(2048);
        sb.AppendLine($"# Busca na Septuaginta Grega (LXX) — `{result.Query}`");
        sb.AppendLine($"- **Termo normalizado:** `{result.NormalizedQuery}` | **Deuterocanônicos incluídos:** {(result.IncludeDeuterocanonical ? "sim" : "não")}");
        sb.AppendLine($"- **Total de versículos encontrados:** **{result.TotalMatches:N0}**");
        if (result.Matches.Count > 0)
        {
            var start = offset + 1;
            var end = offset + result.Matches.Count;
            var nextHint = end < result.TotalMatches ? $" (use `offset={end}` para próxima página)" : "";
            sb.AppendLine($"- **Exibindo:** {start}–{end}{nextHint}");
        }
        if (result.BookDistribution.Count > 0)
        {
            var dist = string.Join(", ", result.BookDistribution.Take(12).Select(d => $"{d.BookNamePt} ({d.Count})"));
            if (result.BookDistribution.Count > 12) dist += ", …";
            sb.AppendLine($"- **Distribuição por livro:** {dist}");
        }
        sb.AppendLine();

        if (result.Matches.Count == 0)
        {
            sb.AppendLine("_Nenhuma ocorrência encontrada na Septuaginta. Tente usar uma forma flexionada ou radical grego sem acentos (ex.: `παρθενος`, `διαθηκη`, `ελεος`) ou ative `include_deuterocanonical=true`._");
            return sb.ToString();
        }

        int idx = offset + 1;
        foreach (var m in result.Matches)
        {
            var stdNote = !string.IsNullOrEmpty(m.StdRefPt) && m.StdRefPt != m.LxxRefPt
                ? $" *(TM/PT: {m.StdRefPt})*"
                : string.Empty;
            var canonTag = m.Canon == "deuterocanonical" ? " `[Deuterocanônico]`" : string.Empty;
            sb.AppendLine($"### {idx}. {m.LxxRefPt}{stdNote}{canonTag}");
            sb.AppendLine($"> {m.HighlightedGreekText}");
            sb.AppendLine();
            idx++;
        }

        return sb.ToString();
    }
}
