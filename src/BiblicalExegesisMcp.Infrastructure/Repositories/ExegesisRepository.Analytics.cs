using System.Text;
using Dapper;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Morphology;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;
using Npgsql;

namespace BiblicalExegesisMcp.Infrastructure.Repositories;

internal sealed class VocabSummaryRow
{
    public int Total { get; set; }
    public int DistinctLemmas { get; set; }
}

public sealed partial class ExegesisRepository
{
    private static readonly Dictionary<string, string> DiffElisionMap = new(StringComparer.Ordinal)
    {
        ["επ"] = "επι", ["εφ"] = "επι", ["μετ"] = "μετα", ["μεθ"] = "μετα",
        ["κατ"] = "κατα", ["καθ"] = "κατα", ["δι"] = "δια", ["παρ"] = "παρα",
        ["απ"] = "απο", ["αφ"] = "απο", ["υπ"] = "υπο", ["υφ"] = "υπο",
        ["αντ"] = "αντι", ["ανθ"] = "αντι", ["αλλ"] = "αλλα", ["δ"] = "δε",
        ["ουδ"] = "ουδε", ["μηδ"] = "μηδε", ["ουχ"] = "ου", ["ουκ"] = "ου",
        ["ουκετ"] = "ουκετι", ["μηκετ"] = "μηκετι"
    };

    public async Task<EditionDiffResult> DiffEditionsAsync(
        BibleScope scope,
        BibleEdition editionA,
        BibleEdition editionB,
        bool ignoreOrthography = true,
        int limit = 50,
        int offset = 0,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        offset = Math.Max(0, offset);

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        var tokensA = await LoadScopeTokensForEditionAsync(conn, scope, editionA);
        var tokensB = await LoadScopeTokensForEditionAsync(conn, scope, editionB);

        var mapA = tokensA.GroupBy(t => (t.Chapter, t.Verse)).ToDictionary(g => g.Key, g => g.ToList());
        var mapB = tokensB.GroupBy(t => (t.Chapter, t.Verse)).ToDictionary(g => g.Key, g => g.ToList());

        var allKeys = mapA.Keys.Union(mapB.Keys).OrderBy(k => k.Chapter).ThenBy(k => k.Verse).ToList();
        var divergent = new List<EditionDiffVerse>();

        foreach (var (ch, v) in allKeys)
        {
            var listA = mapA.GetValueOrDefault((ch, v)) ?? [];
            var listB = mapB.GetValueOrDefault((ch, v)) ?? [];

            var sigA = listA.Select(t => CanonicalCompareToken(t, scope.Book.IsOldTestament, ignoreOrthography)).ToList();
            var sigB = listB.Select(t => CanonicalCompareToken(t, scope.Book.IsOldTestament, ignoreOrthography)).ToList();

            if (sigA.SequenceEqual(sigB, StringComparer.Ordinal))
                continue;

            var textA = listA.Count == 0
                ? "*(versículo ausente)*"
                : scope.Book.IsOldTestament ? ReconstructHebrew(listA) : ReconstructGreek(listA);
            var textB = listB.Count == 0
                ? "*(versículo ausente)*"
                : scope.Book.IsOldTestament ? ReconstructHebrew(listB) : ReconstructGreek(listB);

            var diffSummary = BuildWordDiffSummary(listA, listB, sigA, sigB, editionA, editionB);
            divergent.Add(new EditionDiffVerse(ch, v, textA, textB, diffSummary));
        }

        var page = divergent.Skip(offset).Take(limit).ToList();
        return new EditionDiffResult(
            scope, editionA, editionB, ignoreOrthography,
            TotalVersesAnalyzed: allKeys.Count,
            TotalDivergentVerses: divergent.Count,
            DivergentVerses: page);
    }

    private static async Task<List<VerseTokenView>> LoadScopeTokensForEditionAsync(
        NpgsqlConnection conn,
        BibleScope scope,
        BibleEdition edition)
    {
        var filterSql = BuildScopeWhere("t", scope);
        var param = new
        {
            BookId = scope.Book.BookId,
            scope.Chapter,
            scope.StartVerse,
            scope.EndVerse
        };

        if (scope.Book.IsOldTestament)
        {
            var edClause = edition switch
            {
                BibleEdition.Ketiv => " AND t.in_ketiv = TRUE",
                BibleEdition.All => string.Empty,
                _ => " AND t.in_mt = TRUE"
            };

            return (await conn.QueryAsync<VerseTokenView>(
                $"""
                SELECT book_id, chapter, verse, word_position, surface_form, surface_normalized,
                       punctuation_after, strong_code, base_strong_code, morph_code, language
                FROM ot_tokens t
                WHERE {filterSql}{edClause}
                ORDER BY t.chapter ASC, t.verse ASC, t.word_position ASC, t.sub_position ASC;
                """, param)).ToList();
        }

        if (edition == BibleEdition.F35)
        {
            return (await conn.QueryAsync<VerseTokenView>(
                $"""
                SELECT book_id, chapter, verse, word_position, surface_form, surface_normalized,
                       punctuation_before, punctuation_after, strong_code, base_strong_code, morph_code,
                       'grc'::text AS language
                FROM f35_tokens t
                WHERE {filterSql}
                ORDER BY t.chapter ASC, t.verse ASC, t.word_position ASC;
                """, param)).ToList();
        }

        var ntEdClause = NtEditionFilterSql("t", edition);
        return (await conn.QueryAsync<VerseTokenView>(
            $"""
            SELECT book_id, chapter, verse, word_position, surface_form, surface_normalized,
                   punctuation_before, punctuation_after, strong_code, base_strong_code, morph_code,
                   'grc'::text AS language
            FROM nt_tokens t
            WHERE {filterSql}{ntEdClause}
            ORDER BY t.chapter ASC, t.verse ASC, t.word_position ASC, t.sub_position ASC;
            """, param)).ToList();
    }

    private static string CanonicalCompareToken(VerseTokenView t, bool isOt, bool ignoreOrthography)
    {
        if (!ignoreOrthography)
            return t.SurfaceForm;

        var norm = t.SurfaceNormalized;
        if (isOt)
            return norm;

        if (DiffElisionMap.TryGetValue(norm, out var elided))
            norm = elided;

        // Strip trailing movable-nu on verbs/datives > 3 chars for pure lexical comparison
        if (norm.Length > 3 && norm.EndsWith("εν", StringComparison.Ordinal))
            return norm[..^1];
        if (norm.Length > 4 && norm.EndsWith("σιν", StringComparison.Ordinal))
            return norm[..^1];

        return norm;
    }

    private static string BuildWordDiffSummary(
        List<VerseTokenView> listA,
        List<VerseTokenView> listB,
        List<string> sigA,
        List<string> sigB,
        BibleEdition edA,
        BibleEdition edB)
    {
        var countA = sigA.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        var countB = sigB.GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());

        var onlyInA = new List<string>();
        var seenA = new Dictionary<string, int>();
        for (int i = 0; i < sigA.Count; i++)
        {
            var s = sigA[i];
            seenA[s] = seenA.GetValueOrDefault(s) + 1;
            if (seenA[s] > countB.GetValueOrDefault(s))
                onlyInA.Add(listA[i].SurfaceForm);
        }

        var onlyInB = new List<string>();
        var seenB = new Dictionary<string, int>();
        for (int i = 0; i < sigB.Count; i++)
        {
            var s = sigB[i];
            seenB[s] = seenB.GetValueOrDefault(s) + 1;
            if (seenB[s] > countA.GetValueOrDefault(s))
                onlyInB.Add(listB[i].SurfaceForm);
        }

        if (onlyInA.Count == 0 && onlyInB.Count == 0)
            return "Diferença de ordem de palavras";

        var parts = new List<string>();
        var labelA = edA.ToString().ToUpperInvariant();
        var labelB = edB.ToString().ToUpperInvariant();
        if (onlyInA.Count > 0) parts.Add($"só em {labelA}: `{string.Join(" ", onlyInA)}`");
        if (onlyInB.Count > 0) parts.Add($"só em {labelB}: `{string.Join(" ", onlyInB)}`");
        return string.Join(" | ", parts);
    }

    public async Task<CooccurrenceResult> SearchCooccurrencesAsync(
        IReadOnlyList<string> rawTerms,
        string? editionRaw = null,
        string? bookAlias = null,
        int windowVerses = 0,
        int limit = 30,
        int offset = 0,
        CancellationToken ct = default)
    {
        if (rawTerms.Count < 2 || rawTerms.Count > 3)
            throw new ArgumentException("Informe entre 2 e 3 códigos Strong ou lemas separados por vírgula.");

        windowVerses = Math.Clamp(windowVerses, 0, 3);
        limit = Math.Clamp(limit, 1, 50);
        offset = Math.Max(0, offset);

        BibleBook? bookFilter = null;
        if (!string.IsNullOrWhiteSpace(bookAlias))
        {
            bookFilter = BibleBookCatalog.FindByAlias(bookAlias)
                ?? throw new ArgumentException($"Livro bíblico não reconhecido: '{bookAlias}'.");
        }

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        var resolved = new List<ResolvedSearchTerm>(rawTerms.Count);
        foreach (var raw in rawTerms)
        {
            var term = await ResolveSingleSearchTermAsync(conn, raw);
            if (term is null)
                throw new ArgumentException($"Termo ou código Strong não encontrado no léxico: '{raw}'.");
            resolved.Add(term);
        }

        bool anyOt = resolved.Any(r => r.IsHebrew);
        bool anyNt = resolved.Any(r => !r.IsHebrew);
        if (anyOt && anyNt)
            throw new ArgumentException("Misture apenas termos do mesmo testamento na mesma busca de co-ocorrência (todos Hxxxx/AT ou todos Gxxxx/NT).");

        bool isOt = anyOt;
        var edition = isOt
            ? ReferenceParser.ParseEdition(editionRaw, BibleEdition.Mt)
            : ReferenceParser.ParseEdition(editionRaw, BibleEdition.F35);

        if (isOt && edition is not (BibleEdition.Mt or BibleEdition.Ketiv or BibleEdition.All))
            edition = BibleEdition.Mt;

        var (tableName, edClause, secCol) = ResolveTokenTable(isOt, edition);
        var bookClause = bookFilter is not null ? " AND t.book_id = @BookId" : string.Empty;

        // Fetch matching (book_id, chapter, verse) per term (fast using base_strong_code indexes!)
        var termVerseSets = new List<HashSet<(short BookId, short Chapter, short Verse)>>(resolved.Count);
        var termTokenLookup = new List<Dictionary<(short, short, short), List<VerseTokenView>>>(resolved.Count);

        foreach (var term in resolved)
        {
            var matchCond = term.BaseStrongCode is not null
                ? $"(t.base_strong_code = @BaseStrong OR t.strong_code = @ExactStrong OR @BaseStrong = ANY(t.{secCol}))"
                : "(t.lemma_normalized = @LemmaNorm OR t.surface_normalized = @LemmaNorm)";

            var rows = (await conn.QueryAsync<VerseTokenView>(
                $"""
                SELECT t.book_id, t.chapter, t.verse, t.word_position, t.surface_form,
                       t.strong_code, t.base_strong_code, t.morph_code, t.contextual_gloss,
                       {(isOt ? "t.language" : "'grc'::text AS language")}
                FROM {tableName} t
                WHERE {matchCond}{edClause}{bookClause}
                ORDER BY t.book_id, t.chapter, t.verse, t.word_position;
                """,
                new
                {
                    BaseStrong = term.BaseStrongCode,
                    ExactStrong = term.ExactStrongCode,
                    LemmaNorm = term.LemmaNormalized,
                    BookId = bookFilter?.BookId
                })).ToList();

            var dict = rows.GroupBy(r => (r.BookId, r.Chapter, r.Verse)).ToDictionary(g => g.Key, g => g.ToList());
            termTokenLookup.Add(dict);
            termVerseSets.Add(dict.Keys.ToHashSet());
        }

        // Compute co-occurring passages (anchored on Term 0)
        var rawPassages = new List<(short BookId, short Chapter, short StartVerse, short EndVerse)>();
        var anchorSorted = termVerseSets[0].OrderBy(k => k.BookId).ThenBy(k => k.Chapter).ThenBy(k => k.Verse);

        foreach (var (bookId, ch, v0) in anchorSorted)
        {
            short minV = v0;
            short maxV = v0;
            bool allFound = true;

            for (int tIdx = 1; tIdx < termVerseSets.Count; tIdx++)
            {
                short? bestV = null;
                int bestDist = int.MaxValue;
                for (short dv = (short)-windowVerses; dv <= windowVerses; dv++)
                {
                    var cand = (short)(v0 + dv);
                    if (cand <= 0) continue;
                    if (termVerseSets[tIdx].Contains((bookId, ch, cand)) && Math.Abs(dv) < bestDist)
                    {
                        bestDist = Math.Abs(dv);
                        bestV = cand;
                    }
                }

                if (!bestV.HasValue)
                {
                    allFound = false;
                    break;
                }

                minV = Math.Min(minV, bestV.Value);
                maxV = Math.Max(maxV, bestV.Value);
            }

            if (allFound)
                rawPassages.Add((bookId, ch, minV, maxV));
        }

        // Deduplicate identical (BookId, Chapter, StartVerse, EndVerse) spans
        var uniquePassages = rawPassages.Distinct().ToList();

        var distribution = offset == 0 && uniquePassages.Count > 0
            ? uniquePassages
                .GroupBy(p => p.BookId)
                .OrderBy(g => g.Key)
                .Select(g => new BookCountRow
                {
                    BookNamePt = BibleBookCatalog.FindById(g.Key)?.NamePt ?? $"Livro {g.Key}",
                    Count = g.Count()
                }).ToList()
            : [];

        var pagePassages = uniquePassages.Skip(offset).Take(limit).ToList();
        var matches = new List<CooccurrenceMatch>(pagePassages.Count);

        foreach (var (bookId, ch, startV, endV) in pagePassages)
        {
            var bookName = BibleBookCatalog.FindById(bookId)?.NamePt ?? $"Livro {bookId}";
            var matchedPositions = new HashSet<(short Verse, short WordPos)>();
            var details = new List<string>();

            for (int tIdx = 0; tIdx < resolved.Count; tIdx++)
            {
                for (short v = startV; v <= endV; v++)
                {
                    if (termTokenLookup[tIdx].TryGetValue((bookId, ch, v), out var hits))
                    {
                        foreach (var h in hits)
                        {
                            matchedPositions.Add((v, h.WordPosition));
                            var morph = isOt
                                ? OshmMorphDecoder.FormatWithCode(h.MorphCode)
                                : RobinsonMorphDecoder.FormatWithCode(h.MorphCode);
                            var vLabel = startV == endV ? "" : $"v.{v} ";
                            details.Add($"{vLabel}**{h.SurfaceForm}** (`{h.StrongCode ?? resolved[tIdx].BaseStrongCode}`, {morph})");
                        }
                    }
                }
            }

            var passageTokens = (await conn.QueryAsync<VerseTokenView>(
                $"""
                SELECT book_id, chapter, verse, word_position, surface_form, surface_normalized,
                       {(isOt ? "NULL::text AS punctuation_before" : "punctuation_before")},
                       punctuation_after
                FROM {tableName} t
                WHERE t.book_id = @BookId AND t.chapter = @Chapter AND t.verse BETWEEN @StartV AND @EndV {edClause}
                ORDER BY t.verse ASC, t.word_position ASC{(tableName == "f35_tokens" ? "" : ", t.sub_position ASC")};
                """,
                new { BookId = bookId, Chapter = ch, StartV = startV, EndV = endV })).ToList();

            var sb = new StringBuilder();
            foreach (var grp in passageTokens.GroupBy(t => t.Verse))
            {
                if (sb.Length > 0) sb.Append(' ');
                if (startV != endV) sb.Append($"*({grp.Key})* ");
                sb.Append(HighlightMultiTokens(grp.ToList(), matchedPositions, isOt));
            }

            matches.Add(new CooccurrenceMatch(bookName, ch, startV, endV, sb.ToString(), details.Distinct().ToList()));
        }

        return new CooccurrenceResult(resolved, edition, isOt, windowVerses, uniquePassages.Count, distribution, matches);
    }

    public async Task<MorphSearchResult> SearchMorphologyAsync(
        string rawPattern,
        string? strongOrLemma = null,
        string? bookAlias = null,
        string? editionRaw = null,
        int limit = 30,
        int offset = 0,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        offset = Math.Max(0, offset);

        BibleBook? bookFilter = null;
        if (!string.IsNullOrWhiteSpace(bookAlias))
        {
            bookFilter = BibleBookCatalog.FindByAlias(bookAlias)
                ?? throw new ArgumentException($"Livro bíblico não reconhecido: '{bookAlias}'.");
        }

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        ResolvedSearchTerm? term = null;
        if (!string.IsNullOrWhiteSpace(strongOrLemma))
        {
            term = await ResolveSingleSearchTermAsync(conn, strongOrLemma)
                ?? throw new ArgumentException($"Termo ou código Strong não encontrado: '{strongOrLemma}'.");
        }

        bool? forceOt = term is not null
            ? term.IsHebrew
            : bookFilter?.IsOldTestament;

        if (!forceOt.HasValue && !string.IsNullOrWhiteSpace(editionRaw))
        {
            var parsedEd = ReferenceParser.ParseEdition(editionRaw, BibleEdition.F35);
            if (parsedEd is BibleEdition.Mt or BibleEdition.Ketiv)
                forceOt = true;
            else if (parsedEd is BibleEdition.F35 or BibleEdition.Tr or BibleEdition.Byz or BibleEdition.Na28 or BibleEdition.Sbl)
                forceOt = false;
        }

        var (filter, err) = MorphPatternTranslator.Translate(rawPattern, forceOt);
        if (err is not null || filter is null)
            throw new ArgumentException(err ?? "Padrão morfológico inválido.");

        bool isOt = filter.IsOldTestament;
        var edition = isOt
            ? ReferenceParser.ParseEdition(editionRaw, BibleEdition.Mt)
            : ReferenceParser.ParseEdition(editionRaw, BibleEdition.F35);
        if (isOt && edition is not (BibleEdition.Mt or BibleEdition.Ketiv or BibleEdition.All))
            edition = BibleEdition.Mt;

        var (tableName, edClause, secCol) = ResolveTokenTable(isOt, edition);

        var whereParts = new List<string> { "t.morph_code ~ @Regex" };
        if (bookFilter is not null) whereParts.Add("t.book_id = @BookId");
        if (term is not null)
        {
            whereParts.Add(term.BaseStrongCode is not null
                ? $"(t.base_strong_code = @BaseStrong OR t.strong_code = @ExactStrong OR @BaseStrong = ANY(t.{secCol}))"
                : "(t.lemma_normalized = @LemmaNorm OR t.surface_normalized = @LemmaNorm)");
        }

        var whereSql = string.Join(" AND ", whereParts) + edClause;
        var param = new
        {
            Regex = filter.RegexPattern,
            BookId = bookFilter?.BookId,
            BaseStrong = term?.BaseStrongCode,
            ExactStrong = term?.ExactStrongCode,
            LemmaNorm = term?.LemmaNormalized,
            Limit = limit,
            Offset = offset
        };

        var total = await conn.ExecuteScalarAsync<int>($"SELECT COUNT(*)::int FROM {tableName} t WHERE {whereSql};", param);

        var distribution = offset == 0 && total > 0
            ? (await conn.QueryAsync<BookCountRow>(
                $"""
                SELECT b.name_pt AS BookNamePt, COUNT(*)::int AS Count
                FROM {tableName} t
                JOIN bible_books b ON b.book_id = t.book_id
                WHERE {whereSql}
                GROUP BY b.book_id, b.name_pt
                ORDER BY b.book_id ASC;
                """, param)).ToList()
            : [];

        var hits = (await conn.QueryAsync<WordOccurrenceRow>(
            $"""
            SELECT
                t.book_id,
                b.name_pt AS book_name_pt,
                b.osis_code,
                t.chapter,
                t.verse,
                {(isOt ? "t.hebrew_ref" : "NULL::text AS hebrew_ref")},
                t.word_position,
                t.surface_form,
                t.strong_code,
                t.morph_code,
                t.contextual_gloss,
                {(tableName == "f35_tokens" ? "t.alignment_status" : "NULL::text AS alignment_status")},
                {(isOt ? "t.language" : "'grc'::text AS language")}
            FROM {tableName} t
            JOIN bible_books b ON b.book_id = t.book_id
            WHERE {whereSql}
            ORDER BY t.book_id ASC, t.chapter ASC, t.verse ASC, t.word_position ASC{(tableName == "f35_tokens" ? "" : ", t.sub_position ASC")}
            LIMIT @Limit OFFSET @Offset;
            """, param)).ToList();

        var contexts = isOt
            ? await BuildHighlightedOtContextsAsync(conn, hits, edClause)
            : await BuildHighlightedNtContextsAsync(conn, hits, isF35: tableName == "f35_tokens", edition);

        return new MorphSearchResult(
            rawPattern, filter.Explanation, term?.DisplayLabel, edition, isOt, total, distribution, contexts);
    }

    public async Task<VocabularyStatsResult> GetVocabularyStatsAsync(
        BibleScope scope,
        string mode = "top",
        string? editionRaw = null,
        bool excludeFunctionWords = true,
        int limit = 30,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        var normMode = (mode ?? "top").Trim().ToLowerInvariant();
        if (normMode is not ("top" or "hapax_testament" or "hapax_book"))
            throw new ArgumentException($"Modo inválido: '{mode}'. Use 'top', 'hapax_testament' ou 'hapax_book'.");

        bool isOt = scope.Book.IsOldTestament;
        var edition = ReferenceParser.ParseEditionForBook(editionRaw, scope.Book);
        if (isOt && edition is not (BibleEdition.Mt or BibleEdition.Ketiv or BibleEdition.All))
            edition = BibleEdition.Mt;

        var (tableName, edClause, _) = ResolveTokenTable(isOt, edition);
        var scopeWhere = BuildScopeWhere("t", scope);
        var occCol = edition switch
        {
            BibleEdition.Mt or BibleEdition.Ketiv => "l.occurrences_mt",
            BibleEdition.Tr => "l.occurrences_tr",
            BibleEdition.Byz => "l.occurrences_byz",
            BibleEdition.Na28 => "l.occurrences_na28",
            _ => "l.occurrences_f35"
        };

        var funcFilter = excludeFunctionWords && normMode == "top"
            ? (isOt
                ? " AND t.base_strong_code NOT IN ('H0853','H0413','H5921','H4480','H3588','H0834','H3808','H3605','H1931','H2088') AND t.base_strong_code NOT LIKE 'H9%' AND COALESCE(t.morph_code,'') NOT IN ('HC','HR','HTd','HTo','HTn','AC','AR')"
                : " AND COALESCE(t.morph_code,'') !~ '^(T-|CONJ|PREP|PRT|COND|P-|R-|D-)' AND t.base_strong_code NOT IN ('G3588','G2532','G1161','G1722','G1519','G0846','G1510','G3754','G3756','G3361','G1063','G3739','G4314','G1537','G1909','G0575','G1223','G2596','G3326','G0235','G5613','G1487','G3767')")
            : string.Empty;

        var param = new
        {
            BookId = scope.Book.BookId,
            scope.Chapter,
            scope.StartVerse,
            scope.EndVerse,
            Limit = limit
        };

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        var summary = await conn.QuerySingleAsync<VocabSummaryRow>(
            $"""
            SELECT
                COUNT(*)::int AS total,
                COUNT(DISTINCT t.base_strong_code)::int AS distinct_lemmas
            FROM {tableName} t
            WHERE {scopeWhere}{edClause};
            """, param);

        string havingAndWhere = normMode switch
        {
            "hapax_testament" => $"HAVING {occCol} = 1",
            "hapax_book" => "HAVING COUNT(*) = 1",
            _ => string.Empty
        };

        string orderBy = normMode switch
        {
            "hapax_testament" => "ORDER BY l.strong_code ASC",
            "hapax_book" => $"ORDER BY {occCol} ASC, l.strong_code ASC",
            _ => "ORDER BY scope_count DESC, testament_count DESC, l.strong_code ASC"
        };

        var rows = (await conn.QueryAsync<VocabularyEntryRow>(
            $"""
            SELECT
                t.base_strong_code AS strong_code,
                COALESCE(l.lemma, MAX(t.lemma), '') AS lemma,
                l.transliteration,
                l.pos_code,
                l.short_gloss,
                COUNT(*)::int AS scope_count,
                COALESCE({occCol}, 0)::int AS testament_count
            FROM {tableName} t
            LEFT JOIN lexicon_entries l ON l.strong_code = t.base_strong_code
            WHERE {scopeWhere}{edClause}
              AND t.base_strong_code IS NOT NULL
              {funcFilter}
            GROUP BY t.base_strong_code, l.strong_code, l.lemma, l.transliteration, l.pos_code, l.short_gloss, {occCol}
            {havingAndWhere}
            {orderBy}
            LIMIT @Limit;
            """, param)).ToList();

        return new VocabularyStatsResult(
            scope, normMode, edition, excludeFunctionWords && normMode == "top",
            summary.Total, summary.DistinctLemmas, rows);
    }

    private static async Task<ResolvedSearchTerm?> ResolveSingleSearchTermAsync(NpgsqlConnection conn, string raw)
    {
        var trimmed = raw.Trim();
        var strongParts = StrongCodeNormalizer.TryNormalize(trimmed);
        if (strongParts is not null)
        {
            var entry = await conn.QueryFirstOrDefaultAsync<LexiconEntry>(
                """
                SELECT * FROM lexicon_entries
                WHERE strong_code = @Exact OR base_strong_code = @Base
                ORDER BY (strong_code = @Exact) DESC, is_extended ASC
                LIMIT 1;
                """,
                new { Exact = strongParts.StrongCode, Base = strongParts.BaseStrongCode });

            bool isHeb = strongParts.IsHebrew || entry?.Language is "heb" or "arc";
            var label = entry is not null ? $"{entry.Lemma} ({strongParts.StrongCode})" : strongParts.StrongCode;
            return new ResolvedSearchTerm(trimmed, label, strongParts.BaseStrongCode, strongParts.StrongCode, entry?.LemmaNormalized, isHeb);
        }

        bool isHebInput = HebrewNormalizer.ContainsHebrew(trimmed);
        var norm = isHebInput ? HebrewNormalizer.NormalizeHebrew(trimmed) : GreekNormalizer.NormalizeGreek(trimmed);
        var latin = GreekNormalizer.NormalizeLatin(trimmed);

        var matched = await conn.QueryFirstOrDefaultAsync<LexiconEntry>(
            """
            SELECT * FROM lexicon_entries
            WHERE lemma_normalized = @Norm OR transliteration_normalized = @Latin
            ORDER BY is_extended ASC, (occurrences_f35 + occurrences_tr + occurrences_mt) DESC
            LIMIT 1;
            """,
            new { Norm = norm, Latin = latin });

        if (matched is not null)
        {
            bool isHeb = matched.Language is "heb" or "arc";
            return new ResolvedSearchTerm(trimmed, $"{matched.Lemma} ({matched.BaseStrongCode})", matched.BaseStrongCode, matched.StrongCode, matched.LemmaNormalized, isHeb);
        }

        return null;
    }

    private static (string TableName, string EdClause, string SecondaryCol) ResolveTokenTable(bool isOt, BibleEdition edition)
    {
        if (isOt)
        {
            var ed = edition switch
            {
                BibleEdition.Ketiv => " AND t.in_ketiv = TRUE",
                BibleEdition.All => string.Empty,
                _ => " AND t.in_mt = TRUE"
            };
            return ("ot_tokens", ed, "prefix_suffix_strongs");
        }

        if (edition == BibleEdition.F35)
            return ("f35_tokens", string.Empty, "secondary_strong_codes");

        return ("nt_tokens", NtEditionFilterSql("t", edition), "secondary_strong_codes");
    }

    private static string BuildScopeWhere(string alias, BibleScope scope)
    {
        var sb = new StringBuilder($"{alias}.book_id = @BookId");
        if (scope.Chapter.HasValue)
            sb.Append($" AND {alias}.chapter = @Chapter");
        if (scope.StartVerse.HasValue && scope.EndVerse.HasValue)
            sb.Append($" AND {alias}.verse BETWEEN @StartVerse AND @EndVerse");
        return sb.ToString();
    }

    private static string HighlightMultiTokens(
        List<VerseTokenView> tokens,
        HashSet<(short Verse, short WordPos)> highlights,
        bool isOt)
    {
        var sb = new StringBuilder();
        bool prevMaqqef = false;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i > 0 && (!isOt || !prevMaqqef))
                sb.Append(' ');

            var t = tokens[i];
            if (!isOt && !string.IsNullOrEmpty(t.PunctuationBefore))
                sb.Append(t.PunctuationBefore);

            if (highlights.Contains((t.Verse, t.WordPosition)))
                sb.Append("**").Append(t.SurfaceForm).Append("**");
            else
                sb.Append(t.SurfaceForm);

            if (!string.IsNullOrEmpty(t.PunctuationAfter))
            {
                sb.Append(t.PunctuationAfter);
                prevMaqqef = isOt && t.PunctuationAfter.EndsWith('\u05BE');
            }
            else
            {
                prevMaqqef = false;
            }
        }
        return sb.ToString();
    }
}
