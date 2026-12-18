using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Etl.Parsers;

public sealed record Family35AlignmentStats(
    int TotalVerses,
    int TotalTokens,
    int ExactVerseMatches,
    int SpellingVariantMatches,
    int ElisionMatches,
    int UnambiguousFormMatches,
    int UnambiguousLemmaOnlyMatches,
    int UntaggedVariants)
{
    public int TotalAlignedWithMorph => ExactVerseMatches + SpellingVariantMatches + ElisionMatches + UnambiguousFormMatches;
    public int TotalAlignedWithStrong => TotalAlignedWithMorph + UnambiguousLemmaOnlyMatches;
}

public static class Family35ParserAndAligner
{
    // Canonical Koine Greek elision / phonological sandhi equivalence groups (never alter lemma or morphology)
    private static readonly Dictionary<string, string> ElisionCanonicalMap = new(StringComparer.Ordinal)
    {
        ["επ"] = "επι", ["εφ"] = "επι", ["επι"] = "επι",
        ["μετ"] = "μετα", ["μεθ"] = "μετα", ["μετα"] = "μετα",
        ["κατ"] = "κατα", ["καθ"] = "κατα", ["κατα"] = "κατα",
        ["δι"] = "δια", ["δια"] = "δια",
        ["παρ"] = "παρα", ["παρα"] = "παρα",
        ["απ"] = "απο", ["αφ"] = "απο", ["απο"] = "απο",
        ["υπ"] = "υπο", ["υφ"] = "υπο", ["υπο"] = "υπο",
        ["αντ"] = "αντι", ["ανθ"] = "αντι", ["αντι"] = "αντι",
        ["αλλ"] = "αλλα", ["αλλα"] = "αλλα",
        ["δ"] = "δε", ["δε"] = "δε",
        ["ουδ"] = "ουδε", ["ουδε"] = "ουδε",
        ["μηδ"] = "μηδε", ["μηδε"] = "μηδε",
        ["ουχ"] = "ου", ["ουκ"] = "ου", ["ου"] = "ου",
        ["ουκετ"] = "ουκετι", ["ουκετι"] = "ουκετι",
        ["μηκετ"] = "μηκετι", ["μηκετι"] = "μηκετι",
        ["τουτ"] = "τουτο", ["τουτο"] = "τουτο",
        ["ταυτ"] = "ταυτα", ["ταυτα"] = "ταυτα",
        ["ποτ"] = "ποτε", ["ποτε"] = "ποτε"
    };

    public static (List<F35Verse> Verses, List<F35Token> Tokens, Family35AlignmentStats Stats) ParseAndAlignFromZip(
        string zipPath,
        IReadOnlyList<NtToken> tagntTokens)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var xmlEntry = archive.Entries.FirstOrDefault(e =>
                           e.Name.Equals("grcf35_vpl.xml", StringComparison.OrdinalIgnoreCase))
                       ?? archive.Entries.FirstOrDefault(e =>
                           e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !e.Name.Contains("metadata", StringComparison.OrdinalIgnoreCase))
                       ?? throw new InvalidOperationException($"grcf35_vpl.xml não encontrado dentro de {zipPath}");

        using var stream = xmlEntry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        var doc = XDocument.Load(reader);
        return ParseAndAlignDocument(doc, tagntTokens);
    }

    public static (List<F35Verse> Verses, List<F35Token> Tokens, Family35AlignmentStats Stats) ParseAndAlignDocument(
        XDocument doc,
        IReadOnlyList<NtToken> tagntTokens)
    {
        // Build lookup of TAGNT verse tokens (prioritizing Byz, then TR, then all TAGNT including materialized variants)
        var byzByVerse = tagntTokens
            .Where(t => t.InByz)
            .GroupBy(t => (t.BookId, t.Chapter, t.Verse))
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.WordPosition).ThenBy(t => t.SubPosition).ToList());

        var trByVerse = tagntTokens
            .Where(t => t.InTr)
            .GroupBy(t => (t.BookId, t.Chapter, t.Verse))
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.WordPosition).ThenBy(t => t.SubPosition).ToList());

        var allByVerse = tagntTokens
            .GroupBy(t => (t.BookId, t.Chapter, t.Verse))
            .ToDictionary(g => g.Key, g => g.OrderBy(t => t.WordPosition).ThenBy(t => t.SubPosition).ToList());

        // Level 2A: exact polytonic surface form with unique (BaseStrongCode, MorphCode ignoring -T title suffix)
        // Level 2B: exact polytonic surface form with unique BaseStrongCode (lemma-only, morph stays NULL!)
        var (unambiguousFormMap, unambiguousLemmaMap) = BuildConservativeCorpusMaps(tagntTokens);

        var verses = new List<F35Verse>(8000);
        var f35Tokens = new List<F35Token>(142000);

        int exactMatches = 0;
        int spellingMatches = 0;
        int elisionMatches = 0;
        int formMatches = 0;
        int lemmaOnlyMatches = 0;
        int untaggedCount = 0;

        foreach (var vEl in doc.Descendants().Where(e => e.Name.LocalName == "v"))
        {
            var bookCode = vEl.Attribute("b")?.Value?.Trim();
            var chRaw = vEl.Attribute("c")?.Value?.Trim();
            var vRaw = vEl.Attribute("v")?.Value?.Trim();
            var verseText = vEl.Value.Trim().Normalize(NormalizationForm.FormC);

            if (string.IsNullOrEmpty(bookCode) || string.IsNullOrEmpty(verseText))
                continue;

            var book = BibleBookCatalog.FindByOsisOrUsfm(bookCode);
            if (book is null)
                continue;

            if (!short.TryParse(chRaw, out var chapter) || !short.TryParse(vRaw, out var verse))
                continue;

            verses.Add(new F35Verse
            {
                BookId = book.BookId,
                Chapter = chapter,
                Verse = verse,
                VerseText = verseText
            });

            var rawWords = SplitF35Words(verseText);
            var key = (book.BookId, chapter, verse);

            var primaryPool = byzByVerse.GetValueOrDefault(key) ?? [];
            var secondaryPool = trByVerse.GetValueOrDefault(key) ?? [];
            var tertiaryPool = allByVerse.GetValueOrDefault(key) ?? [];

            var usedPrimary = new bool[primaryPool.Count];
            var usedSecondary = new bool[secondaryPool.Count];
            var usedTertiary = new bool[tertiaryPool.Count];

            int primaryCursor = 0;
            short wordPos = 0;

            foreach (var rawWord in rawWords)
            {
                var (puncBefore, core, puncAfter) = GreekNormalizer.SplitPunctuation(rawWord);
                if (string.IsNullOrWhiteSpace(core) || !GreekNormalizer.ContainsGreek(core))
                    continue;

                wordPos++;
                var norm = GreekNormalizer.NormalizeGreek(core);

                NtToken? matched = null;
                string alignmentStatus;
                bool keepMorph = true;
                bool keepContextualGloss = false;

                // Level 1A: Exact normalized match (+ movable-nu) in verse
                matched = TryMatchInPool(primaryPool, usedPrimary, norm, MatchExactOrNu, ref primaryCursor)
                          ?? TryMatchAnywhere(secondaryPool, usedSecondary, norm, MatchExactOrNu)
                          ?? TryMatchAnywhere(tertiaryPool, usedTertiary, norm, MatchExactOrNu);

                if (matched is not null)
                {
                    alignmentStatus = "exact_verse_match";
                    keepContextualGloss = true;
                    exactMatches++;
                }
                else
                {
                    // Level 1B: Exact match against TAGNT Column 7 Spelling variants in the SAME verse
                    matched = TryMatchAnywhere(primaryPool, usedPrimary, norm, MatchSpellingVariant)
                              ?? TryMatchAnywhere(secondaryPool, usedSecondary, norm, MatchSpellingVariant)
                              ?? TryMatchAnywhere(tertiaryPool, usedTertiary, norm, MatchSpellingVariant);

                    if (matched is not null)
                    {
                        alignmentStatus = "exact_spelling_variant_match";
                        keepContextualGloss = true;
                        spellingMatches++;
                    }
                    else
                    {
                        // Level 1C: Deterministic Greek elision match in the SAME verse (e.g. ἐπ᾿ <-> ἐπί)
                        matched = TryMatchAnywhere(primaryPool, usedPrimary, norm, MatchElision)
                                  ?? TryMatchAnywhere(secondaryPool, usedSecondary, norm, MatchElision)
                                  ?? TryMatchAnywhere(tertiaryPool, usedTertiary, norm, MatchElision);

                        if (matched is not null)
                        {
                            alignmentStatus = "elision_verse_match";
                            keepContextualGloss = true;
                            elisionMatches++;
                        }
                        else if (unambiguousFormMap.TryGetValue(core, out var uniqueFormToken))
                        {
                            // Level 2A: 100% unambiguous polytonic form across the entire NT
                            matched = uniqueFormToken;
                            alignmentStatus = "unambiguous_form_match";
                            formMatches++;
                        }
                        else if (unambiguousLemmaMap.TryGetValue(core, out var uniqueLemmaToken))
                        {
                            // Level 2B: 100% unambiguous Strong/Lemma (e.g. τοῦ -> G3588), morph stays NULL (zero hallucination)
                            matched = uniqueLemmaToken;
                            alignmentStatus = "unambiguous_lemma_only";
                            keepMorph = false;
                            lemmaOnlyMatches++;
                        }
                        else
                        {
                            alignmentStatus = "untagged_f35_variant";
                            keepMorph = false;
                            untaggedCount++;
                        }
                    }
                }

                f35Tokens.Add(new F35Token
                {
                    BookId = book.BookId,
                    Chapter = chapter,
                    Verse = verse,
                    WordPosition = wordPos,
                    SurfaceForm = core,
                    SurfaceNormalized = norm,
                    PunctuationBefore = puncBefore,
                    PunctuationAfter = puncAfter,
                    Transliteration = matched?.Transliteration,
                    ContextualGloss = keepContextualGloss ? matched?.ContextualGloss : null,
                    StrongCode = matched?.StrongCode,
                    BaseStrongCode = matched?.BaseStrongCode,
                    SecondaryStrongCodes = keepMorph && matched is not null ? matched.SecondaryStrongCodes : [],
                    Lemma = matched?.Lemma,
                    LemmaNormalized = matched?.LemmaNormalized,
                    MorphCode = keepMorph ? matched?.MorphCode : null,
                    AlignmentStatus = alignmentStatus
                });
            }
        }

        var stats = new Family35AlignmentStats(
            verses.Count,
            f35Tokens.Count,
            exactMatches,
            spellingMatches,
            elisionMatches,
            formMatches,
            lemmaOnlyMatches,
            untaggedCount);

        return (verses, f35Tokens, stats);
    }

    private static NtToken? TryMatchInPool(
        List<NtToken> pool,
        bool[] used,
        string norm,
        Func<NtToken, string, bool> predicate,
        ref int cursor)
    {
        int windowEnd = Math.Min(pool.Count, cursor + 8);
        for (int i = cursor; i < windowEnd; i++)
        {
            if (!used[i] && predicate(pool[i], norm))
            {
                used[i] = true;
                cursor = i + 1;
                return pool[i];
            }
        }

        for (int i = 0; i < pool.Count; i++)
        {
            if (!used[i] && predicate(pool[i], norm))
            {
                used[i] = true;
                return pool[i];
            }
        }

        return null;
    }

    private static NtToken? TryMatchAnywhere(
        List<NtToken> pool,
        bool[] used,
        string norm,
        Func<NtToken, string, bool> predicate)
    {
        for (int i = 0; i < pool.Count; i++)
        {
            if (!used[i] && predicate(pool[i], norm))
            {
                used[i] = true;
                return pool[i];
            }
        }
        return null;
    }

    private static bool MatchExactOrNu(NtToken tok, string norm) => IsEquivalentGreek(tok.SurfaceNormalized, norm);

    private static bool MatchSpellingVariant(NtToken tok, string norm)
    {
        if (tok.SpellingVariants.Count == 0)
            return false;

        foreach (var v in tok.SpellingVariants)
        {
            if (IsEquivalentGreek(v, norm))
                return true;
        }
        return false;
    }

    private static bool MatchElision(NtToken tok, string norm)
    {
        if (ElisionCanonicalMap.TryGetValue(norm, out var canonA) &&
            ElisionCanonicalMap.TryGetValue(tok.SurfaceNormalized, out var canonB))
        {
            return canonA == canonB;
        }
        return false;
    }

    private static bool IsEquivalentGreek(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
            return true;

        if (a.Length == b.Length + 1 && a.EndsWith('ν') && a.AsSpan(0, b.Length).SequenceEqual(b))
            return true;
        if (b.Length == a.Length + 1 && b.EndsWith('ν') && b.AsSpan(0, a.Length).SequenceEqual(a))
            return true;

        return false;
    }

    private static (Dictionary<string, NtToken> FormMap, Dictionary<string, NtToken> LemmaOnlyMap)
        BuildConservativeCorpusMaps(IReadOnlyList<NtToken> tagntTokens)
    {
        var formGroups = new Dictionary<string, (NtToken First, string BaseMorph, bool Ambiguous)>(StringComparer.Ordinal);
        var lemmaGroups = new Dictionary<string, (NtToken First, bool Ambiguous)>(StringComparer.Ordinal);

        foreach (var tok in tagntTokens)
        {
            if (string.IsNullOrEmpty(tok.SurfaceForm) || string.IsNullOrEmpty(tok.BaseStrongCode))
                continue;

            // Track unique Strong/Lemma (Level 2B)
            if (!lemmaGroups.TryGetValue(tok.SurfaceForm, out var lExisting))
            {
                lemmaGroups[tok.SurfaceForm] = (tok, false);
            }
            else if (!lExisting.Ambiguous && lExisting.First.BaseStrongCode != tok.BaseStrongCode)
            {
                lemmaGroups[tok.SurfaceForm] = (lExisting.First, true);
            }

            if (string.IsNullOrEmpty(tok.MorphCode))
                continue;

            // Ignore purely semantic title suffix (-T, -P, -L) when checking grammatical morphology uniqueness
            var baseMorph = StripSemanticSuffix(tok.MorphCode);
            if (!formGroups.TryGetValue(tok.SurfaceForm, out var fExisting))
            {
                formGroups[tok.SurfaceForm] = (tok, baseMorph, false);
            }
            else if (!fExisting.Ambiguous)
            {
                if (fExisting.First.BaseStrongCode != tok.BaseStrongCode || fExisting.BaseMorph != baseMorph)
                    formGroups[tok.SurfaceForm] = (fExisting.First, fExisting.BaseMorph, true);
            }
        }

        var formMap = new Dictionary<string, NtToken>(StringComparer.Ordinal);
        foreach (var (form, (tok, _, ambiguous)) in formGroups)
        {
            if (!ambiguous)
                formMap[form] = tok;
        }

        var lemmaMap = new Dictionary<string, NtToken>(StringComparer.Ordinal);
        foreach (var (form, (tok, ambiguous)) in lemmaGroups)
        {
            if (!ambiguous && !formMap.ContainsKey(form))
                lemmaMap[form] = tok;
        }

        return (formMap, lemmaMap);
    }

    private static List<string> SplitF35Words(string verseText)
    {
        var result = new List<string>();
        var chunks = verseText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        foreach (var chunk in chunks)
        {
            // Family 35 frequently joins adjacent words with an em-dash or en-dash without spaces
            // (e.g. "Χριστός—οὐκ", "ἁμαρτίας»—τότε"). Split after internal dashes while preserving
            // the dash as trailing punctuation on the first token.
            int start = 0;
            for (int i = 0; i < chunk.Length; i++)
            {
                if (chunk[i] is '—' or '–' && i > start && i < chunk.Length - 1)
                {
                    var left = chunk[start..(i + 1)];
                    var right = chunk[(i + 1)..];
                    if (GreekNormalizer.ContainsGreek(left) && GreekNormalizer.ContainsGreek(right))
                    {
                        result.Add(left);
                        start = i + 1;
                    }
                }
            }

            if (start < chunk.Length)
                result.Add(chunk[start..]);
        }

        return result;
    }

    private static string StripSemanticSuffix(string morph)
    {
        if (morph.EndsWith("-T", StringComparison.Ordinal) ||
            morph.EndsWith("-P", StringComparison.Ordinal) ||
            morph.EndsWith("-L", StringComparison.Ordinal))
        {
            return morph[..^2];
        }
        return morph;
    }
}
