using System.Text;
using Dapper;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;
using Npgsql;

namespace BiblicalExegesisMcp.Infrastructure.Repositories;

internal sealed class LxxLexiconJoinRow
{
    public string StrongCode { get; set; } = string.Empty;
    public string Lemma { get; set; } = string.Empty;
    public string LemmaNormalized { get; set; } = string.Empty;
    public string? ShortGloss { get; set; }
    public string[]? LxxEquivalents { get; set; }
}

internal sealed class EntityRefFlatRow
{
    public int EntityId { get; set; }
    public short BookId { get; set; }
    public short Chapter { get; set; }
    public short Verse { get; set; }
}

internal sealed class LxxSearchDbRow
{
    public short BookId { get; set; }
    public short Chapter { get; set; }
    public short Verse { get; set; }
    public string LxxRef { get; set; } = string.Empty;
    public string VerseText { get; set; } = string.Empty;
    public string Canon { get; set; } = "protocanonical";
    public short? StdBookId { get; set; }
    public short? StdChapter { get; set; }
    public short? StdVerse { get; set; }
}

public sealed partial class ExegesisRepository
{
    private static readonly HashSet<string> LxxLinkStopwords = new(StringComparer.Ordinal)
    {
        "και", "ο", "η", "το", "οι", "αι", "τα", "του", "τησ", "των", "τω", "τη", "τοισ", "ταισ",
        "τον", "την", "τουσ", "τασ", "εν", "εισ", "εκ", "εξ", "επι", "απο", "προσ", "δια", "κατα",
        "μετα", "υπο", "περι", "παρα", "δε", "γαρ", "ουν", "αλλα", "οτι", "ωσ", "ει", "ου", "ουκ",
        "ουχ", "μη", "ουδε", "μηδε", "αυτου", "αυτησ", "αυτων", "αυτω", "αυτη", "αυτον", "αυτην",
        "αυτοισ", "αυτουσ", "αυτο", "αυτα", "μου", "σου", "ημων", "υμων", "μοι", "σοι", "με", "σε",
        "ην", "εστιν", "εστι", "εισιν", "εγενετο", "ειπεν", "ειπε", "λεγων", "αν", "τε", "η", "καθ"
    };

    public async Task<CrossReferenceResult> GetCrossReferencesAsync(
        BibleReference reference,
        int minVotes = 1,
        string direction = "all",
        int limit = 20,
        bool includeOriginalText = true,
        BibleEdition? ntEditionOverride = null,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 60);
        var normDir = string.IsNullOrWhiteSpace(direction) ? "all" : direction.Trim().ToLowerInvariant();
        var dirClause = normDir switch
        {
            "ot_only" or "ot" or "at" => " AND to_book_id BETWEEN 1 AND 39",
            "nt_only" or "nt" => " AND to_book_id BETWEEN 40 AND 66",
            _ => string.Empty
        };

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        var totalFound = await conn.ExecuteScalarAsync<int>(
            $"""
            SELECT COUNT(*)::int
            FROM cross_references
            WHERE from_book_id = @BookId
              AND from_chapter = @Chapter
              AND from_verse BETWEEN @StartVerse AND @EndVerse
              AND votes >= @MinVotes
              {dirClause};
            """,
            new
            {
                reference.Book.BookId,
                reference.Chapter,
                reference.StartVerse,
                reference.EndVerse,
                MinVotes = minVotes
            });

        var rows = (await conn.QueryAsync<CrossReferenceRow>(
            $"""
            SELECT from_book_id, from_chapter, from_verse,
                   to_book_id, to_chapter, to_verse_start, to_verse_end, votes
            FROM cross_references
            WHERE from_book_id = @BookId
              AND from_chapter = @Chapter
              AND from_verse BETWEEN @StartVerse AND @EndVerse
              AND votes >= @MinVotes
              {dirClause}
            ORDER BY votes DESC, to_book_id ASC, to_chapter ASC, to_verse_start ASC
            LIMIT @Limit;
            """,
            new
            {
                reference.Book.BookId,
                reference.Chapter,
                reference.StartVerse,
                reference.EndVerse,
                MinVotes = minVotes,
                Limit = limit
            })).ToList();

        var ntEd = ntEditionOverride is BibleEdition.Tr or BibleEdition.Byz or BibleEdition.Na28 or BibleEdition.Sbl
            ? ntEditionOverride.Value
            : BibleEdition.F35;

        var items = new List<CrossReferenceItem>(rows.Count);
        foreach (var r in rows)
        {
            var srcBook = BibleBookCatalog.FindById(r.FromBookId);
            var dstBook = BibleBookCatalog.FindById(r.ToBookId);
            if (srcBook is null || dstBook is null)
                continue;

            var srcRefPt = $"{srcBook.NamePt} {r.FromChapter}:{r.FromVerse}";
            var dstRefPt = r.ToVerseStart == r.ToVerseEnd
                ? $"{dstBook.NamePt} {r.ToChapter}:{r.ToVerseStart}"
                : $"{dstBook.NamePt} {r.ToChapter}:{r.ToVerseStart}-{r.ToVerseEnd}";

            string? origText = null;
            string? edLabel = null;

            if (includeOriginalText)
            {
                // Cap range reconstruction to 3 verses per cross-ref item so output stays crisp
                short cappedEnd = (short)Math.Min(r.ToVerseEnd, r.ToVerseStart + 2);
                if (dstBook.IsOldTestament)
                {
                    var otTokens = (await conn.QueryAsync<VerseTokenView>(
                        """
                        SELECT book_id, chapter, verse, word_position, surface_form, punctuation_after
                        FROM ot_tokens
                        WHERE book_id = @BookId AND chapter = @Chapter
                          AND verse BETWEEN @V1 AND @V2 AND in_mt = TRUE
                        ORDER BY verse ASC, word_position ASC, sub_position ASC;
                        """,
                        new { BookId = r.ToBookId, Chapter = r.ToChapter, V1 = r.ToVerseStart, V2 = cappedEnd })).ToList();

                    if (otTokens.Count > 0)
                    {
                        origText = string.Join(" ", otTokens.GroupBy(t => t.Verse).Select(g => ReconstructHebrew(g.ToList())));
                        if (r.ToVerseEnd > cappedEnd) origText += " […]";
                        edLabel = "TM";
                    }
                }
                else if (ntEd == BibleEdition.F35)
                {
                    var f35Texts = (await conn.QueryAsync<string>(
                        """
                        SELECT verse_text
                        FROM f35_verses
                        WHERE book_id = @BookId AND chapter = @Chapter
                          AND verse BETWEEN @V1 AND @V2
                        ORDER BY verse ASC;
                        """,
                        new { BookId = r.ToBookId, Chapter = r.ToChapter, V1 = r.ToVerseStart, V2 = cappedEnd })).ToList();

                    if (f35Texts.Count > 0)
                    {
                        origText = string.Join(" ", f35Texts);
                        if (r.ToVerseEnd > cappedEnd) origText += " […]";
                        edLabel = "F35";
                    }
                }
                else
                {
                    var edFilter = NtEditionFilterSql("t", ntEd);
                    var ntTokens = (await conn.QueryAsync<VerseTokenView>(
                        $"""
                        SELECT book_id, chapter, verse, word_position, surface_form,
                               punctuation_before, punctuation_after
                        FROM nt_tokens t
                        WHERE t.book_id = @BookId AND t.chapter = @Chapter
                          AND t.verse BETWEEN @V1 AND @V2{edFilter}
                        ORDER BY t.verse ASC, t.word_position ASC, t.sub_position ASC;
                        """,
                        new { BookId = r.ToBookId, Chapter = r.ToChapter, V1 = r.ToVerseStart, V2 = cappedEnd })).ToList();

                    if (ntTokens.Count > 0)
                    {
                        origText = string.Join(" ", ntTokens.GroupBy(t => t.Verse).Select(g => ReconstructGreek(g.ToList())));
                        if (r.ToVerseEnd > cappedEnd) origText += " […]";
                        edLabel = ntEd.ToString().ToUpperInvariant();
                    }
                }
            }

            items.Add(new CrossReferenceItem(
                srcRefPt,
                dstRefPt,
                dstBook.Testament,
                r.Votes,
                origText,
                edLabel));
        }

        return new CrossReferenceResult(reference, minVotes, normDir, totalFound, items);
    }

    public async Task<EntityLookupResult> LookupEntityAsync(
        string? query,
        string category = "all",
        BibleReference? verseReference = null,
        bool includeReferences = true,
        int refLimit = 25,
        int maxEntities = 12,
        CancellationToken ct = default)
    {
        refLimit = Math.Clamp(refLimit, 1, 60);
        maxEntities = Math.Clamp(maxEntities, 1, 25);

        var normCat = string.IsNullOrWhiteSpace(category) ? "all" : category.Trim().ToUpperInvariant();
        var catClause = normCat switch
        {
            "PERSON" or "PESSOA" or "PESSOAS" => " AND e.category = 'PERSON'",
            "PLACE" or "LUGAR" or "LUGARES" => " AND e.category = 'PLACE'",
            "OTHER" or "OUTRO" or "OUTROS" => " AND e.category = 'OTHER'",
            _ => string.Empty
        };

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        List<BiblicalEntity> entities;
        string queryDesc;
        string? aliasNote = null;

        if (verseReference is not null)
        {
            queryDesc = $"Entidades em {verseReference.DisplayPt}";
            entities = (await conn.QueryAsync<BiblicalEntity>(
                $"""
                SELECT DISTINCT e.*
                FROM entity_references r
                JOIN biblical_entities e ON e.entity_id = r.entity_id
                WHERE r.book_id = @BookId
                  AND r.chapter = @Chapter
                  AND r.verse BETWEEN @StartVerse AND @EndVerse
                  {catClause}
                ORDER BY e.category ASC, e.total_refs DESC, e.display_name ASC
                LIMIT @MaxEntities;
                """,
                new
                {
                    verseReference.Book.BookId,
                    verseReference.Chapter,
                    verseReference.StartVerse,
                    verseReference.EndVerse,
                    MaxEntities = maxEntities
                })).ToList();
        }
        else
        {
            var raw = (query ?? string.Empty).Trim();
            queryDesc = raw;

            var parsedStrong = StrongCodeNormalizer.TryNormalize(raw);
            if (parsedStrong is not null)
            {
                entities = (await conn.QueryAsync<BiblicalEntity>(
                    $"""
                    SELECT e.*
                    FROM biblical_entities e
                    WHERE (@Exact = ANY(e.all_strongs) OR @Base = ANY(e.all_strongs))
                      {catClause}
                    ORDER BY
                        CASE WHEN e.unified_strong = @Exact OR e.unified_strong = @Base THEN 0 ELSE 1 END,
                        e.total_refs DESC, e.display_name ASC
                    LIMIT @MaxEntities;
                    """,
                    new
                    {
                        Exact = parsedStrong.StrongCode,
                        Base = parsedStrong.BaseStrongCode,
                        MaxEntities = maxEntities
                    })).ToList();
            }
            else if (HebrewNormalizer.ContainsHebrew(raw) || GreekNormalizer.ContainsGreek(raw))
            {
                var normForm = HebrewNormalizer.ContainsHebrew(raw)
                    ? HebrewNormalizer.NormalizeHebrew(raw)
                    : GreekNormalizer.NormalizeGreek(raw);

                entities = (await conn.QueryAsync<BiblicalEntity>(
                    $"""
                    SELECT e.*
                    FROM biblical_entities e
                    WHERE (@Raw = ANY(e.original_forms) OR @Norm = ANY(e.original_forms))
                      {catClause}
                    ORDER BY e.total_refs DESC, e.display_name ASC
                    LIMIT @MaxEntities;
                    """,
                    new { Raw = raw.Normalize(NormalizationForm.FormC), Norm = normForm, MaxEntities = maxEntities })).ToList();
            }
            else
            {
                var ptMapped = PortugueseEntityAliases.TryResolveToEnglish(raw);
                if (ptMapped is not null && !ptMapped.Equals(raw, StringComparison.OrdinalIgnoreCase))
                    aliasNote = $"Alias PT → EN aplicado: `{raw}` → `{ptMapped}`";

                var searchTerm = GreekNormalizer.NormalizeLatin(ptMapped ?? raw);
                var origTerm = GreekNormalizer.NormalizeLatin(raw);

                entities = (await conn.QueryAsync<BiblicalEntity>(
                    $"""
                    SELECT e.*
                    FROM biblical_entities e
                    WHERE (
                        e.display_name_norm = @Term
                        OR e.display_name_norm = @OrigTerm
                        OR e.display_name_norm LIKE @Prefix
                        OR similarity(e.display_name_norm, @Term) >= 0.42
                    )
                    {catClause}
                    ORDER BY
                        CASE
                            WHEN e.display_name_norm = @Term OR e.display_name_norm = @OrigTerm THEN 0
                            WHEN e.display_name_norm LIKE @Prefix THEN 1
                            ELSE 2
                        END,
                        similarity(e.display_name_norm, @Term) DESC,
                        e.total_refs DESC,
                        e.display_name ASC
                    LIMIT @MaxEntities;
                    """,
                    new
                    {
                        Term = searchTerm,
                        OrigTerm = origTerm,
                        Prefix = searchTerm + "%",
                        MaxEntities = maxEntities
                    })).ToList();
            }
        }

        var details = new List<EntityDetailView>(entities.Count);
        if (entities.Count > 0)
        {
            var refsByEntity = new Dictionary<int, List<string>>();
            if (includeReferences)
            {
                // Fetch sample references for up to the first 6 entities to keep payloads compact
                var ids = entities.Take(6).Select(e => e.EntityId).ToArray();
                var refRows = (await conn.QueryAsync<EntityRefFlatRow>(
                    """
                    SELECT entity_id, book_id, chapter, verse
                    FROM (
                        SELECT entity_id, book_id, chapter, verse,
                               ROW_NUMBER() OVER (PARTITION BY entity_id ORDER BY book_id ASC, chapter ASC, verse ASC) AS rn
                        FROM entity_references
                        WHERE entity_id = ANY(@Ids)
                    ) ranked
                    WHERE rn <= @RefLimit
                    ORDER BY entity_id, book_id, chapter, verse;
                    """,
                    new { Ids = ids, RefLimit = refLimit })).ToList();

                foreach (var rr in refRows)
                {
                    var book = BibleBookCatalog.FindById(rr.BookId);
                    if (book is null)
                        continue;
                    if (!refsByEntity.TryGetValue(rr.EntityId, out var list))
                    {
                        list = [];
                        refsByEntity[rr.EntityId] = list;
                    }
                    list.Add($"{book.NamePt} {rr.Chapter}:{rr.Verse}");
                }
            }

            foreach (var e in entities)
            {
                refsByEntity.TryGetValue(e.EntityId, out var sampleRefs);
                details.Add(new EntityDetailView(e, sampleRefs ?? []));
            }
        }

        return new EntityLookupResult(queryDesc, aliasNote, entities.Count, details);
    }

    public async Task<LxxComparisonResult> GetLxxVerseAsync(
        BibleReference reference,
        bool compareMt = true,
        bool includeLexiconLinks = true,
        CancellationToken ct = default)
    {
        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        var shifts = (await conn.QueryAsync<VersificationMapEntry>(
            """
            SELECT std_book_id, std_chapter, std_verse,
                   lxx_book_id, lxx_chapter, lxx_verse, note
            FROM versification_map
            WHERE std_book_id = @BookId
              AND std_chapter = @Chapter
              AND std_verse BETWEEN @StartVerse AND @EndVerse;
            """,
            new
            {
                reference.Book.BookId,
                reference.Chapter,
                reference.StartVerse,
                reference.EndVerse
            }))
            .GroupBy(x => x.StdVerse)
            .ToDictionary(g => g.Key, g => g.First());

        Dictionary<short, List<VerseTokenView>>? mtByVerse = null;
        if (compareMt && !reference.Book.IsDeuterocanonical)
        {
            var otTokens = (await conn.QueryAsync<VerseTokenView>(
                """
                SELECT book_id, chapter, verse, word_position, surface_form, punctuation_after
                FROM ot_tokens
                WHERE book_id = @BookId AND chapter = @Chapter
                  AND verse BETWEEN @StartVerse AND @EndVerse
                  AND in_mt = TRUE
                ORDER BY verse ASC, word_position ASC, sub_position ASC;
                """,
                new
                {
                    reference.Book.BookId,
                    reference.Chapter,
                    reference.StartVerse,
                    reference.EndVerse
                })).ToList();

            mtByVerse = otTokens.GroupBy(t => t.Verse).ToDictionary(g => g.Key, g => g.ToList());
        }

        var verses = new List<LxxComparisonVerse>();

        for (short v = reference.StartVerse; v <= reference.EndVerse; v++)
        {
            bool hasShift = shifts.TryGetValue(v, out var shift);
            short lxxBookId = hasShift ? shift!.LxxBookId : reference.Book.BookId;
            short lxxChapter = hasShift ? shift!.LxxChapter : reference.Chapter;
            short lxxVerseNum = hasShift ? shift!.LxxVerse : v;

            var lxxRow = await conn.QueryFirstOrDefaultAsync<LxxVerse>(
                """
                SELECT book_id, chapter, verse, lxx_ref, verse_text, text_normalized, canon
                FROM lxx_verses
                WHERE book_id = @BookId AND chapter = @Chapter AND verse = @Verse;
                """,
                new { BookId = lxxBookId, Chapter = lxxChapter, Verse = lxxVerseNum });

            var stdRefPt = $"{reference.Book.NamePt} {reference.Chapter}:{v}";
            string? lxxRefDisplay = null;
            if (lxxRow is not null)
            {
                var lxxBook = BibleBookCatalog.FindById(lxxRow.BookId) ?? reference.Book;
                lxxRefDisplay = $"{lxxBook.NamePt} {lxxRow.Chapter}:{lxxRow.Verse} ({lxxRow.LxxRef})";
            }

            string? mtText = null;
            if (mtByVerse is not null && mtByVerse.TryGetValue(v, out var mtTokens) && mtTokens.Count > 0)
                mtText = ReconstructHebrew(mtTokens);

            var links = new List<LxxLexiconLink>();
            if (includeLexiconLinks && lxxRow is not null)
            {
                links = await ResolveLxxLexiconLinksAsync(conn, lxxRow.VerseText);
            }

            verses.Add(new LxxComparisonVerse(
                reference.Chapter,
                v,
                stdRefPt,
                lxxRefDisplay,
                hasShift,
                shift?.Note,
                lxxRow?.VerseText,
                mtText,
                links));
        }

        return new LxxComparisonResult(reference, compareMt && !reference.Book.IsDeuterocanonical, verses);
    }

    private static async Task<List<LxxLexiconLink>> ResolveLxxLexiconLinksAsync(NpgsqlConnection conn, string lxxGreekText)
    {
        var surfaceByNorm = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rawWord in lxxGreekText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var (_, core, _) = GreekNormalizer.SplitPunctuation(rawWord);
            var norm = GreekNormalizer.NormalizeGreek(core);
            if (norm.Length < 3 || LxxLinkStopwords.Contains(norm))
                continue;
            surfaceByNorm.TryAdd(norm, core);
        }

        if (surfaceByNorm.Count == 0)
            return [];

        var normWords = surfaceByNorm.Keys.ToArray();

        // Match exact normalized lemma (and common nominative/inflected stems that exist in f35_tokens/nt_tokens)
        var rows = (await conn.QueryAsync<LxxLexiconJoinRow>(
            """
            SELECT DISTINCT ON (l.base_strong_code)
                l.base_strong_code AS strong_code,
                l.lemma,
                l.lemma_normalized,
                l.short_gloss,
                a.lxx_equivalents
            FROM lexicon_entries l
            LEFT JOIN lexicon_abbott_smith a ON a.strong_code = l.base_strong_code
            WHERE l.language = 'grc'
              AND l.is_extended = FALSE
              AND l.lemma_normalized = ANY(@Words)
            ORDER BY l.base_strong_code, l.strong_number ASC
            LIMIT 12;
            """,
            new { Words = normWords })).ToList();

        // Also resolve inflected Greek words seen unambiguously in NT TAGNT (surface_normalized -> base_strong_code)
        var matchedNorms = rows.Select(r => r.LemmaNormalized).ToHashSet(StringComparer.Ordinal);
        var unmatchedNorms = normWords.Where(w => !matchedNorms.Contains(w)).ToArray();

        if (unmatchedNorms.Length > 0 && rows.Count < 12)
        {
            var inflectedRows = (await conn.QueryAsync<LxxLexiconJoinRow>(
                """
                WITH uniq_surface AS (
                    SELECT surface_normalized, MIN(base_strong_code) AS base_strong_code
                    FROM nt_tokens
                    WHERE surface_normalized = ANY(@Unmatched)
                      AND base_strong_code IS NOT NULL
                    GROUP BY surface_normalized
                    HAVING COUNT(DISTINCT base_strong_code) = 1
                )
                SELECT DISTINCT ON (l.base_strong_code)
                    l.base_strong_code AS strong_code,
                    l.lemma,
                    u.surface_normalized AS lemma_normalized,
                    l.short_gloss,
                    a.lxx_equivalents
                FROM uniq_surface u
                JOIN lexicon_entries l ON l.strong_code = u.base_strong_code
                LEFT JOIN lexicon_abbott_smith a ON a.strong_code = l.base_strong_code
                WHERE l.language = 'grc'
                ORDER BY l.base_strong_code
                LIMIT @Remaining;
                """,
                new { Unmatched = unmatchedNorms, Remaining = 12 - rows.Count })).ToList();

            var seenStrongs = rows.Select(r => r.StrongCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var ir in inflectedRows)
            {
                if (seenStrongs.Add(ir.StrongCode))
                    rows.Add(ir);
            }
        }

        return rows.Select(r => new LxxLexiconLink(
            surfaceByNorm.GetValueOrDefault(r.LemmaNormalized, r.Lemma),
            r.StrongCode,
            r.Lemma,
            r.ShortGloss,
            r.LxxEquivalents is { Length: > 0 } ? string.Join(", ", r.LxxEquivalents.Take(5)) : null
        )).ToList();
    }

    public async Task<LxxSearchResult> SearchLxxAsync(
        string query,
        BibleBook? bookFilter = null,
        bool includeDeuterocanonical = false,
        int limit = 25,
        int offset = 0,
        CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 60);
        offset = Math.Max(0, offset);

        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(GreekNormalizer.NormalizeGreek)
            .Where(w => w.Length > 0)
            .ToArray();

        var normQuery = string.Join(' ', words);
        if (string.IsNullOrEmpty(normQuery))
            return new LxxSearchResult(query, string.Empty, includeDeuterocanonical, 0, [], []);

        // Automatically allow deuterocanonical if user explicitly picked a deuterocanonical book
        bool effectiveIncludeDeutero = includeDeuterocanonical || (bookFilter?.IsDeuterocanonical ?? false);

        var whereParts = new List<string>
        {
            "v.text_normalized ILIKE @LikePattern",
            "v.text_normalized ~ @WordRegex"
        };
        if (!effectiveIncludeDeutero)
            whereParts.Add("v.canon = 'protocanonical'");
        if (bookFilter is not null)
            whereParts.Add("v.book_id = @BookId");

        var whereSql = string.Join(" AND ", whereParts);
        var param = new
        {
            LikePattern = $"%{normQuery}%",
            WordRegex = $@"\m{System.Text.RegularExpressions.Regex.Escape(normQuery)}\M",
            BookId = bookFilter?.BookId,
            Limit = limit,
            Offset = offset
        };

        await using var conn = await _dataSource.OpenConnectionAsync(ct);

        var total = await conn.ExecuteScalarAsync<int>(
            $"SELECT COUNT(*)::int FROM lxx_verses v WHERE {whereSql};", param);

        var dist = (await conn.QueryAsync<BookCountRow>(
            $"""
            SELECT b.name_pt AS book_name_pt, COUNT(*)::int AS count
            FROM lxx_verses v
            JOIN bible_books b ON b.book_id = v.book_id
            WHERE {whereSql}
            GROUP BY b.book_id, b.name_pt
            ORDER BY count DESC, b.book_id ASC;
            """, param)).ToList();

        var rows = (await conn.QueryAsync<LxxSearchDbRow>(
            $"""
            SELECT v.book_id, v.chapter, v.verse, v.lxx_ref, v.verse_text, v.canon,
                   vm.std_book_id, vm.std_chapter, vm.std_verse
            FROM lxx_verses v
            LEFT JOIN LATERAL (
                SELECT std_book_id, std_chapter, std_verse
                FROM versification_map
                WHERE lxx_book_id = v.book_id AND lxx_chapter = v.chapter AND lxx_verse = v.verse
                LIMIT 1
            ) vm ON TRUE
            WHERE {whereSql}
            ORDER BY v.book_id ASC, v.chapter ASC, v.verse ASC
            LIMIT @Limit OFFSET @Offset;
            """, param)).ToList();

        var queryWordSet = words.ToHashSet(StringComparer.Ordinal);
        var matches = new List<LxxSearchMatch>(rows.Count);
        foreach (var r in rows)
        {
            var lxxBook = BibleBookCatalog.FindById(r.BookId);
            var lxxRefPt = lxxBook is not null ? $"{lxxBook.NamePt} {r.Chapter}:{r.Verse}" : r.LxxRef;

            string? stdRefPt = null;
            if (r.StdBookId.HasValue && r.StdChapter.HasValue && r.StdVerse.HasValue)
            {
                var stdBook = BibleBookCatalog.FindById(r.StdBookId.Value);
                if (stdBook is not null)
                    stdRefPt = $"{stdBook.NamePt} {r.StdChapter.Value}:{r.StdVerse.Value}";
            }

            var highlighted = HighlightGreekMatches(r.VerseText, queryWordSet);
            matches.Add(new LxxSearchMatch(lxxRefPt, stdRefPt, r.Canon, highlighted));
        }

        return new LxxSearchResult(query, normQuery, effectiveIncludeDeutero, total, dist, matches);
    }

    private static string HighlightGreekMatches(string greekText, HashSet<string> targetWords)
    {
        var parts = greekText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            var norm = GreekNormalizer.NormalizeGreek(parts[i]);
            if (targetWords.Contains(norm))
                parts[i] = $"**{parts[i]}**";
        }
        return string.Join(' ', parts);
    }
}
