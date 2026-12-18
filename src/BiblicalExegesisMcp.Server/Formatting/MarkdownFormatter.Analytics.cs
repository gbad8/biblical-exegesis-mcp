using System.Text;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Morphology;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Server.Formatting;

public static partial class MarkdownFormatter
{
    public static string FormatEditionDiff(EditionDiffResult result, int limit, int offset)
    {
        var sb = new StringBuilder();
        var edA = ReferenceParser.EditionDisplayName(result.EditionA);
        var edB = ReferenceParser.EditionDisplayName(result.EditionB);

        sb.AppendLine($"# Comparação Textual — {result.Scope.DisplayPt}");
        sb.AppendLine($"- **Edição A:** {edA}");
        sb.AppendLine($"- **Edição B:** {edB}");
        sb.AppendLine($"- **Ignorar ortografia/nu móvel:** {(result.IgnoreOrthography ? "sim" : "não")}");
        sb.AppendLine($"- **Versículos analisados:** {result.TotalVersesAnalyzed} | **Versículos divergentes:** **{result.TotalDivergentVerses}**");

        if (result.TotalDivergentVerses > 0)
        {
            var start = offset + 1;
            var end = Math.Min(offset + result.DivergentVerses.Count, result.TotalDivergentVerses);
            sb.AppendLine($"- **Exibindo divergências:** {start}–{end}{(end < result.TotalDivergentVerses ? $" (use `offset={offset + limit}` para continuar)" : "")}");
        }

        sb.AppendLine();

        if (result.DivergentVerses.Count == 0)
        {
            sb.AppendLine("Nenhuma divergência textual encontrada entre as duas edições neste escopo.");
            return sb.ToString();
        }

        var tagA = result.EditionA.ToString().ToUpperInvariant();
        var tagB = result.EditionB.ToString().ToUpperInvariant();

        foreach (var d in result.DivergentVerses)
        {
            sb.AppendLine($"### {result.Scope.Book.NamePt} {d.Chapter}:{d.Verse}");
            sb.AppendLine($"- **{tagA}:** {d.TextA}");
            sb.AppendLine($"- **{tagB}:** {d.TextB}");
            sb.AppendLine($"- **Diferença:** {d.DiffSummary}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    public static string FormatCooccurrences(CooccurrenceResult result, int limit, int offset)
    {
        var sb = new StringBuilder();
        var termsDesc = string.Join(" + ", result.Terms.Select(t => t.DisplayLabel));
        var winDesc = result.WindowVerses == 0 ? "mesmo versículo" : $"janela de ±{result.WindowVerses} versículo(s)";

        sb.AppendLine($"# Busca por Co-ocorrência — {termsDesc}");
        sb.AppendLine($"- **Edição:** {ReferenceParser.EditionDisplayName(result.Edition)}");
        sb.AppendLine($"- **Escopo de proximidade:** {winDesc}");
        sb.AppendLine($"- **Total de passagens encontradas:** **{result.TotalMatches}**");

        if (result.TotalMatches > 0)
        {
            var start = offset + 1;
            var end = Math.Min(offset + result.Matches.Count, result.TotalMatches);
            sb.AppendLine($"- **Exibindo:** {start}–{end}{(end < result.TotalMatches ? $" (use `offset={offset + limit}` para próxima página)" : "")}");
        }

        if (result.BookDistribution.Count > 0)
        {
            var dist = string.Join(", ", result.BookDistribution.Select(b => $"{b.BookNamePt} ({b.Count})"));
            sb.AppendLine($"- **Distribuição por livro:** {dist}");
        }

        sb.AppendLine();

        if (result.Matches.Count == 0)
        {
            sb.AppendLine("Nenhuma co-ocorrência encontrada com esses critérios. Experimente aumentar `window_verses` (ex.: `1` ou `2`).");
            return sb.ToString();
        }

        int idx = offset + 1;
        foreach (var m in result.Matches)
        {
            var refStr = m.StartVerse == m.EndVerse
                ? $"{m.BookNamePt} {m.Chapter}:{m.StartVerse}"
                : $"{m.BookNamePt} {m.Chapter}:{m.StartVerse}-{m.EndVerse}";

            sb.AppendLine($"### {idx}. {refStr}");
            sb.AppendLine($"> {m.HighlightedPassage}");
            sb.AppendLine($"- **Termos casados:** {string.Join(" | ", m.MatchedDetails)}");
            sb.AppendLine();
            idx++;
        }

        return sb.ToString();
    }

    public static string FormatMorphSearch(MorphSearchResult result, int limit, int offset)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Busca Morfológica — `{result.OriginalPattern}`");
        sb.AppendLine($"- **Filtro aplicado:** {result.FilterExplanation}");
        if (!string.IsNullOrWhiteSpace(result.ResolvedStrongLabel))
            sb.AppendLine($"- **Lema/Strong filtrado:** {result.ResolvedStrongLabel}");
        sb.AppendLine($"- **Edição:** {ReferenceParser.EditionDisplayName(result.Edition)}");
        sb.AppendLine($"- **Total de ocorrências:** **{result.TotalMatches}**");

        if (result.TotalMatches > 0)
        {
            var start = offset + 1;
            var end = Math.Min(offset + result.Items.Count, result.TotalMatches);
            sb.AppendLine($"- **Exibindo:** {start}–{end}{(end < result.TotalMatches ? $" (use `offset={offset + limit}` para próxima página)" : "")}");
        }

        if (result.BookDistribution.Count > 0)
        {
            var dist = string.Join(", ", result.BookDistribution.Select(b => $"{b.BookNamePt} ({b.Count})"));
            sb.AppendLine($"- **Distribuição por livro:** {dist}");
        }

        sb.AppendLine();

        if (result.Items.Count == 0)
        {
            sb.AppendLine("Nenhuma forma encontrada para este padrão morfológico.");
            return sb.ToString();
        }

        int idx = offset + 1;
        foreach (var item in result.Items)
        {
            var h = item.Hit;
            var morph = result.IsOldTestament
                ? OshmMorphDecoder.FormatWithCode(h.MorphCode)
                : RobinsonMorphDecoder.FormatWithCode(h.MorphCode);
            var gloss = string.IsNullOrWhiteSpace(h.ContextualGloss) ? "—" : h.ContextualGloss;

            sb.AppendLine($"### {idx}. {h.BookNamePt} {h.Chapter}:{h.Verse}");
            sb.AppendLine($"> {item.HighlightedVerse}");
            sb.AppendLine($"- **Forma:** `{h.SurfaceForm}` | **Strong:** `{h.StrongCode ?? "—"}` | **Morfologia:** {morph} | **Glosa:** {gloss}");
            sb.AppendLine();
            idx++;
        }

        return sb.ToString();
    }

    public static string FormatVocabularyStats(VocabularyStatsResult result)
    {
        var sb = new StringBuilder();
        var modeTitle = result.Mode switch
        {
            "hapax_testament" => "Hapax Legomena (1 única ocorrência em todo o Testamento)",
            "hapax_book" => "Vocabulário Único no Escopo (1 ocorrência no livro/capítulo)",
            _ => "Vocabulário Mais Frequente"
        };

        var density = result.TotalTokens > 0 ? 100.0 * result.DistinctLemmas / result.TotalTokens : 0;

        sb.AppendLine($"# Estatísticas Lexicais — {result.Scope.DisplayPt}");
        sb.AppendLine($"- **Modo:** {modeTitle}");
        sb.AppendLine($"- **Edição:** {ReferenceParser.EditionDisplayName(result.Edition)}");
        sb.AppendLine($"- **Total de palavras no escopo:** **{result.TotalTokens:N0}** | **Lemas distintos:** **{result.DistinctLemmas:N0}** | **Densidade lexical:** {density:F1}%");
        if (result.Mode == "top")
            sb.AppendLine($"- **Palavras funcionais (artigos/conjunções/preposições):** {(result.ExcludeFunctionWords ? "excluídas" : "incluídas")}");
        sb.AppendLine($"- **Itens retornados:** {result.Entries.Count}");
        sb.AppendLine();

        if (result.Entries.Count == 0)
        {
            sb.AppendLine("Nenhum lema encontrado para os critérios selecionados.");
            return sb.ToString();
        }

        var testLabel = result.Scope.Book.IsOldTestament ? "Ocorr. AT (TM)" : $"Ocorr. NT ({result.Edition.ToString().ToUpperInvariant()})";
        sb.AppendLine($"| # | Strong | Lema | Transliteração | Classe | Glosa | No Escopo | {testLabel} |");
        sb.AppendLine("| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :---: |");

        int rank = 1;
        foreach (var e in result.Entries)
        {
            sb.AppendLine(
                $"| {rank} | `{e.StrongCode}` | {EscapePipe(e.Lemma)} | `{EscapePipe(e.Transliteration ?? "—")}` | `{EscapePipe(e.PosCode ?? "—")}` | {EscapePipe(e.ShortGloss ?? "—")} | **{e.ScopeCount}** | {e.TestamentCount} |");
            rank++;
        }

        return sb.ToString();
    }
}
