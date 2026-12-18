using System.Diagnostics;
using Dapper;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.References;
using BiblicalExegesisMcp.Etl.Download;
using BiblicalExegesisMcp.Etl.Parsers;
using BiblicalExegesisMcp.Infrastructure.Database;
using Npgsql;
using NpgsqlTypes;

var sw = Stopwatch.StartNew();
var forceDownload = args.Contains("--force-download", StringComparer.OrdinalIgnoreCase);

var dataDir = Environment.GetEnvironmentVariable("ETL_DATA_DIR") ?? Path.Combine(AppContext.BaseDirectory, "data", "raw");
var manifestPath = Path.Combine(AppContext.BaseDirectory, "datasets.json");
var schemaDir = Environment.GetEnvironmentVariable("ETL_SCHEMA_DIR") ?? "/app/schema";

Console.WriteLine("=== Biblical Exegesis MCP — Pipeline ETL Completo (AT TM + NT Grego | .NET 10) ===");
Console.WriteLine($"[ETL] Diretório de cache: {dataDir}");

var manifest = DatasetDownloader.LoadManifest(manifestPath);
var downloader = new DatasetDownloader(dataDir);
var downloaded = await downloader.EnsureAllAsync(manifest, forceDownload);

await using var dataSource = PostgresConnectionFactory.CreateDataSource(commandTimeoutSeconds: 600);
await using var conn = await dataSource.OpenConnectionAsync();

// 1. Apply all idempotent SQL migrations in order (001_schema.sql, 002_ot_schema.sql, ...)
if (Directory.Exists(schemaDir))
{
    foreach (var sqlFile in Directory.GetFiles(schemaDir, "*.sql").OrderBy(f => f, StringComparer.Ordinal))
    {
        Console.WriteLine($"[ETL] Aplicando migration idempotente: {Path.GetFileName(sqlFile)}...");
        var schemaSql = await File.ReadAllTextAsync(sqlFile);
        await conn.ExecuteAsync(schemaSql);
    }
}

// 2. Parse Greek + Hebrew/Aramaic lexicons
Console.WriteLine("[ETL] Parseando strongsgreek.xml...");
var strongGreek = StrongsGreekParser.ParseFile(downloaded["strongs_greek"].LocalPath);
Console.WriteLine($"[ETL]   -> {strongGreek.Count:N0} verbetes Strong Grego.");

Console.WriteLine("[ETL] Parseando STEPBible TBESG...");
var tbesgRows = StepBibleLexiconParser.ParseTbesg(downloaded["stepbible_tbesg"].LocalPath);
Console.WriteLine($"[ETL]   -> {tbesgRows.Count:N0} entradas TBESG.");

Console.WriteLine("[ETL] Parseando OpenScriptures HebrewStrong.xml...");
var strongHebrew = StrongsHebrewParser.ParseFile(downloaded["openscriptures_hebrew_strong"].LocalPath);
Console.WriteLine($"[ETL]   -> {strongHebrew.Count:N0} verbetes Strong Hebraico/Aramaico.");

Console.WriteLine("[ETL] Parseando OpenScriptures LexicalIndex.xml...");
var (indexByBdbId, indexByStrong) = BdbLexiconParser.ParseLexicalIndex(downloaded["openscriptures_lexical_index"].LocalPath);
Console.WriteLine($"[ETL]   -> {indexByStrong.Count:N0} códigos Strong mapeados no LexicalIndex.");

Console.WriteLine("[ETL] Parseando STEPBible TBESH (campos CC BY 4.0)...");
var tbeshRows = TbeshParser.ParseFile(downloaded["stepbible_tbesh"].LocalPath);
Console.WriteLine($"[ETL]   -> {tbeshRows.Count:N0} entradas TBESH.");

var mergedLexicon = MergeAllLexicons(strongGreek, tbesgRows, strongHebrew, indexByStrong, tbeshRows);
Console.WriteLine($"[ETL] Léxico mestre unificado (Grego + Hebraico/Aramaico): {mergedLexicon.Count:N0} entradas.");

// Fail-fast sanity checks on core lexicons before touching DB
if (strongGreek.Count < 5500)
    throw new InvalidOperationException($"Sanity check falhou: apenas {strongGreek.Count} Strong Grego.");
if (strongHebrew.Count < 8500)
    throw new InvalidOperationException($"Sanity check falhou: apenas {strongHebrew.Count} Strong Hebraico.");

// 3. Begin transactional full reload using binary COPY (streaming per dataset to stay light on 1 GB RAM OCI VM)
await using var tx = await conn.BeginTransactionAsync();
await conn.ExecuteAsync("SET LOCAL synchronous_commit = off;", transaction: tx);

Console.WriteLine("[ETL] Limpando tabelas para recarga limpa e transacional...");
await conn.ExecuteAsync(
    """
    TRUNCATE TABLE
        versification_map,
        lxx_verses,
        entity_references,
        biblical_entities,
        cross_references,
        ot_tokens,
        f35_tokens,
        f35_verses,
        nt_tokens,
        lexicon_bdb,
        lexicon_lsj,
        lexicon_abbott_smith,
        lexicon_entries,
        bible_books,
        etl_metadata
    RESTART IDENTITY CASCADE;
    """,
    transaction: tx);

// Seed all Bible books (66 protocanonical OT+NT + 16 deuterocanonical LXX)
foreach (var b in BibleBookCatalog.AllBooks)
{
    await conn.ExecuteAsync(
        """
        INSERT INTO bible_books (book_id, osis_code, usfm_code, name_en, name_pt, aliases, testament, canon)
        VALUES (@BookId, @OsisCode, @UsfmCode, @NameEn, @NamePt, @Aliases, @Testament, @Canon);
        """,
        b, transaction: tx);
}

// COPY lexicon_entries
Console.WriteLine("[ETL] Carregando lexicon_entries via COPY...");
await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY lexicon_entries (
        strong_code, base_strong_code, strong_number, is_extended, language,
        lemma, lemma_normalized, root_hebrew, twot_ref,
        transliteration, transliteration_normalized,
        pos_code, short_gloss, tbesg_meaning,
        strong_derivation, strong_definition, strong_kjv_definition
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var e in mergedLexicon.Values)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(e.StrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.BaseStrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.StrongNumber, NpgsqlDbType.Integer);
        await writer.WriteAsync(e.IsExtended, NpgsqlDbType.Boolean);
        await writer.WriteAsync(e.Language, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.Lemma, NpgsqlDbType.Text);
        await writer.WriteAsync(e.LemmaNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(e.RootHebrew, NpgsqlDbType.Text);
        await writer.WriteAsync(e.TwotRef, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.Transliteration, NpgsqlDbType.Text);
        await writer.WriteAsync(e.TransliterationNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(e.PosCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.ShortGloss, NpgsqlDbType.Text);
        await writer.WriteAsync(e.TbesgMeaning, NpgsqlDbType.Text);
        await writer.WriteAsync(e.StrongDerivation, NpgsqlDbType.Text);
        await writer.WriteAsync(e.StrongDefinition, NpgsqlDbType.Text);
        await writer.WriteAsync(e.StrongKjvDefinition, NpgsqlDbType.Text);
    }
    await writer.CompleteAsync();
}

int strongGreekCount = strongGreek.Count;
int tbesgCount = tbesgRows.Count;
int strongHebrewCount = strongHebrew.Count;
int lexicalIndexCount = indexByStrong.Count;
int tbeshCount = tbeshRows.Count;

// Retain lightweight Greek Strong -> Lemma lookup for materializing TAGNT Column 6 replacement variants
var greekLemmaByStrong = mergedLexicon.Values
    .Where(e => e.Language == "grc" && !string.IsNullOrWhiteSpace(e.Lemma))
    .ToDictionary(e => e.StrongCode, e => e.Lemma, StringComparer.OrdinalIgnoreCase);

mergedLexicon.Clear();
strongGreek.Clear();
tbesgRows.Clear();
strongHebrew.Clear();
tbeshRows.Clear();
GC.Collect();

// Parse & COPY Abbott-Smith
Console.WriteLine("[ETL] Parseando e carregando Abbott-Smith TEI XML...");
var abbottEntries = AbbottSmithParser.ParseFile(downloaded["abbott_smith"].LocalPath);
if (abbottEntries.Count < 4500)
    throw new InvalidOperationException($"Sanity check falhou: apenas {abbottEntries.Count} verbetes Abbott-Smith.");
int abbottCount = abbottEntries.Count;
Console.WriteLine($"[ETL]   -> {abbottCount:N0} verbetes Abbott-Smith.");

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY lexicon_abbott_smith (
        strong_code, headword, headword_normalized, grammatical_info,
        etymology, lxx_equivalents, synonyms, senses_json, full_markdown
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var a in abbottEntries)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(a.StrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(a.Headword, NpgsqlDbType.Text);
        await writer.WriteAsync(a.HeadwordNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(a.GrammaticalInfo, NpgsqlDbType.Text);
        await writer.WriteAsync(a.Etymology, NpgsqlDbType.Text);
        await writer.WriteAsync(a.LxxEquivalents, NpgsqlDbType.Array | NpgsqlDbType.Text);
        await writer.WriteAsync(a.Synonyms, NpgsqlDbType.Array | NpgsqlDbType.Text);
        if (a.SensesJson is not null)
            await writer.WriteAsync(a.SensesJson, NpgsqlDbType.Jsonb);
        else
            await writer.WriteNullAsync();
        await writer.WriteAsync(a.FullMarkdown, NpgsqlDbType.Text);
    }
    await writer.CompleteAsync();
}
abbottEntries.Clear();
GC.Collect();

// Parse & COPY TFLSJ (LSJ)
Console.WriteLine("[ETL] Parseando e carregando STEPBible TFLSJ (0-5624 + extra)...");
var lsjMain = StepBibleLexiconParser.ParseTflsj(downloaded["stepbible_tflsj_main"].LocalPath);
var lsjExtra = StepBibleLexiconParser.ParseTflsj(downloaded["stepbible_tflsj_extra"].LocalPath);
int lsjMainCount = lsjMain.Count;
int lsjExtraCount = lsjExtra.Count;
Console.WriteLine($"[ETL]   -> {lsjMainCount + lsjExtraCount:N0} verbetes LSJ.");

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY lexicon_lsj (
        strong_code, base_strong_code, headword, headword_normalized,
        summary_markdown, full_markdown, char_length
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var l in lsjMain.Concat(lsjExtra))
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(l.StrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(l.BaseStrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(l.Headword, NpgsqlDbType.Text);
        await writer.WriteAsync(l.HeadwordNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(l.SummaryMarkdown, NpgsqlDbType.Text);
        await writer.WriteAsync(l.FullMarkdown, NpgsqlDbType.Text);
        await writer.WriteAsync(l.CharLength, NpgsqlDbType.Integer);
    }
    await writer.CompleteAsync();
}
lsjMain.Clear();
lsjExtra.Clear();
GC.Collect();

// Parse & COPY OpenScriptures Brown-Driver-Briggs (BDB)
Console.WriteLine("[ETL] Parseando e carregando OpenScriptures Brown-Driver-Briggs (BDB)...");
var bdbEntries = BdbLexiconParser.ParseBdbFile(downloaded["openscriptures_bdb"].LocalPath, indexByBdbId);
if (bdbEntries.Count < 8000)
    throw new InvalidOperationException($"Sanity check falhou: apenas {bdbEntries.Count} verbetes BDB.");
int bdbCount = bdbEntries.Count;
Console.WriteLine($"[ETL]   -> {bdbCount:N0} verbetes BDB mapeados.");

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY lexicon_bdb (
        bdb_id, strong_code, base_strong_code, headword, headword_normalized,
        entry_type, twot_ref, summary_markdown, full_markdown, char_length
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var b in bdbEntries)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(b.BdbId, NpgsqlDbType.Varchar);
        await writer.WriteAsync(b.StrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(b.BaseStrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(b.Headword, NpgsqlDbType.Text);
        await writer.WriteAsync(b.HeadwordNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(b.EntryType, NpgsqlDbType.Varchar);
        await writer.WriteAsync(b.TwotRef, NpgsqlDbType.Varchar);
        await writer.WriteAsync(b.SummaryMarkdown, NpgsqlDbType.Text);
        await writer.WriteAsync(b.FullMarkdown, NpgsqlDbType.Text);
        await writer.WriteAsync(b.CharLength, NpgsqlDbType.Integer);
    }
    await writer.CompleteAsync();
}
bdbEntries.Clear();
indexByBdbId.Clear();
indexByStrong.Clear();
GC.Collect();

// Parse & COPY TAGNT + Family 35 (NT)
Console.WriteLine("[ETL] Parseando STEPBible TAGNT (Mat-Jhn + Act-Rev, incluindo variantes de substituição e ortografia)...");
var tagntMatJhn = TagntParser.ParseFile(downloaded["stepbible_tagnt_mat_jhn"].LocalPath, greekLemmaByStrong);
var tagntActRev = TagntParser.ParseFile(downloaded["stepbible_tagnt_act_rev"].LocalPath, greekLemmaByStrong);
greekLemmaByStrong.Clear();
int tagntMatJhnCount = tagntMatJhn.Count;
int tagntActRevCount = tagntActRev.Count;
var allTagnt = tagntMatJhn.Concat(tagntActRev).ToList();
if (allTagnt.Count < 135000)
    throw new InvalidOperationException($"Sanity check falhou: apenas {allTagnt.Count} tokens TAGNT.");
Console.WriteLine($"[ETL]   -> {allTagnt.Count:N0} tokens TAGNT (TR={allTagnt.Count(t => t.InTr):N0}, Byz={allTagnt.Count(t => t.InByz):N0}, NA28={allTagnt.Count(t => t.InNa28):N0}).");

Console.WriteLine("[ETL] Parseando e alinhando Família 35 (eBible grcf35_vpl.zip)...");
var (f35Verses, f35Tokens, f35Stats) = Family35ParserAndAligner.ParseAndAlignFromZip(
    downloaded["ebible_grcf35"].LocalPath, allTagnt);
if (f35Tokens.Count < 130000)
    throw new InvalidOperationException($"Sanity check falhou: apenas {f35Tokens.Count} tokens F35.");
var alignedMorphPct = 100.0 * f35Stats.TotalAlignedWithMorph / f35Stats.TotalTokens;
var alignedStrongPct = 100.0 * f35Stats.TotalAlignedWithStrong / f35Stats.TotalTokens;
Console.WriteLine(
    $"[ETL]   -> {f35Stats.TotalVerses:N0} versos F35, {f35Stats.TotalTokens:N0} tokens " +
    $"(exact={f35Stats.ExactVerseMatches:N0}, spelling={f35Stats.SpellingVariantMatches:N0}, elision={f35Stats.ElisionMatches:N0}, " +
    $"form={f35Stats.UnambiguousFormMatches:N0}, lemma_only={f35Stats.UnambiguousLemmaOnlyMatches:N0}, untagged={f35Stats.UntaggedVariants:N0} | " +
    $"morfologia={alignedMorphPct:F2}%, strong/lema={alignedStrongPct:F2}%).");

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY nt_tokens (
        book_id, chapter, verse, word_position, sub_position,
        surface_form, surface_normalized, punctuation_before, punctuation_after,
        transliteration, contextual_gloss,
        strong_code, base_strong_code, secondary_strong_codes,
        lemma, lemma_normalized, morph_code,
        edition_group, editions_raw,
        in_tr, in_byz, in_na28, in_sbl, variant_note
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var t in allTagnt)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(t.BookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.Chapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.Verse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.WordPosition, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.SubPosition, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.SurfaceForm, NpgsqlDbType.Text);
        await writer.WriteAsync(t.SurfaceNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(t.PunctuationBefore, NpgsqlDbType.Text);
        await writer.WriteAsync(t.PunctuationAfter, NpgsqlDbType.Text);
        await writer.WriteAsync(t.Transliteration, NpgsqlDbType.Text);
        await writer.WriteAsync(t.ContextualGloss, NpgsqlDbType.Text);
        await writer.WriteAsync(t.StrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.BaseStrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.SecondaryStrongCodes, NpgsqlDbType.Array | NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.Lemma, NpgsqlDbType.Text);
        await writer.WriteAsync(t.LemmaNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(t.MorphCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.EditionGroup, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.EditionsRaw, NpgsqlDbType.Text);
        await writer.WriteAsync(t.InTr, NpgsqlDbType.Boolean);
        await writer.WriteAsync(t.InByz, NpgsqlDbType.Boolean);
        await writer.WriteAsync(t.InNa28, NpgsqlDbType.Boolean);
        await writer.WriteAsync(t.InSbl, NpgsqlDbType.Boolean);
        await writer.WriteAsync(t.VariantNote, NpgsqlDbType.Text);
    }
    await writer.CompleteAsync();
}

await using (var writer = await conn.BeginBinaryImportAsync(
    "COPY f35_verses (book_id, chapter, verse, verse_text) FROM STDIN (FORMAT BINARY)"))
{
    foreach (var v in f35Verses)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(v.BookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(v.Chapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(v.Verse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(v.VerseText, NpgsqlDbType.Text);
    }
    await writer.CompleteAsync();
}

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY f35_tokens (
        book_id, chapter, verse, word_position,
        surface_form, surface_normalized, punctuation_before, punctuation_after,
        transliteration, contextual_gloss,
        strong_code, base_strong_code, secondary_strong_codes,
        lemma, lemma_normalized, morph_code, alignment_status
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var t in f35Tokens)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(t.BookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.Chapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.Verse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.WordPosition, NpgsqlDbType.Smallint);
        await writer.WriteAsync(t.SurfaceForm, NpgsqlDbType.Text);
        await writer.WriteAsync(t.SurfaceNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(t.PunctuationBefore, NpgsqlDbType.Text);
        await writer.WriteAsync(t.PunctuationAfter, NpgsqlDbType.Text);
        await writer.WriteAsync(t.Transliteration, NpgsqlDbType.Text);
        await writer.WriteAsync(t.ContextualGloss, NpgsqlDbType.Text);
        await writer.WriteAsync(t.StrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.BaseStrongCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.SecondaryStrongCodes, NpgsqlDbType.Array | NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.Lemma, NpgsqlDbType.Text);
        await writer.WriteAsync(t.LemmaNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(t.MorphCode, NpgsqlDbType.Varchar);
        await writer.WriteAsync(t.AlignmentStatus, NpgsqlDbType.Varchar);
    }
    await writer.CompleteAsync();
}

// Release NT token memory before streaming OT TAHOT files (1 GB RAM friendly)
tagntMatJhn.Clear();
tagntActRev.Clear();
allTagnt.Clear();
f35Verses.Clear();
f35Tokens.Clear();
GC.Collect();

// Stream & COPY all 4 STEPBible TAHOT files directly into ot_tokens
Console.WriteLine("[ETL] Streaming STEPBible TAHOT (4 arquivos do AT Massorético) para ot_tokens...");
var tahotSources = new[]
{
    "stepbible_tahot_gen_deu",
    "stepbible_tahot_jos_est",
    "stepbible_tahot_job_sng",
    "stepbible_tahot_isa_mal"
};
var tahotCounts = new Dictionary<string, int>();
int totalOtTokens = 0;

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY ot_tokens (
        book_id, chapter, verse, hebrew_ref, word_position, sub_position,
        surface_form, segmented_form, surface_normalized, punctuation_after,
        transliteration, contextual_gloss,
        strong_code, base_strong_code, prefix_suffix_strongs,
        lemma, lemma_normalized, morph_code, language,
        source_type, in_mt, in_ketiv, variant_note
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var srcName in tahotSources)
    {
        int count = 0;
        foreach (var t in TahotParser.StreamFile(downloaded[srcName].LocalPath))
        {
            await writer.StartRowAsync();
            await writer.WriteAsync(t.BookId, NpgsqlDbType.Smallint);
            await writer.WriteAsync(t.Chapter, NpgsqlDbType.Smallint);
            await writer.WriteAsync(t.Verse, NpgsqlDbType.Smallint);
            await writer.WriteAsync(t.HebrewRef, NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.WordPosition, NpgsqlDbType.Smallint);
            await writer.WriteAsync(t.SubPosition, NpgsqlDbType.Smallint);
            await writer.WriteAsync(t.SurfaceForm, NpgsqlDbType.Text);
            await writer.WriteAsync(t.SegmentedForm, NpgsqlDbType.Text);
            await writer.WriteAsync(t.SurfaceNormalized, NpgsqlDbType.Text);
            await writer.WriteAsync(t.PunctuationAfter, NpgsqlDbType.Text);
            await writer.WriteAsync(t.Transliteration, NpgsqlDbType.Text);
            await writer.WriteAsync(t.ContextualGloss, NpgsqlDbType.Text);
            await writer.WriteAsync(t.StrongCode, NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.BaseStrongCode, NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.PrefixSuffixStrongs, NpgsqlDbType.Array | NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.Lemma, NpgsqlDbType.Text);
            await writer.WriteAsync(t.LemmaNormalized, NpgsqlDbType.Text);
            await writer.WriteAsync(t.MorphCode, NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.Language, NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.SourceType, NpgsqlDbType.Varchar);
            await writer.WriteAsync(t.InMt, NpgsqlDbType.Boolean);
            await writer.WriteAsync(t.InKetiv, NpgsqlDbType.Boolean);
            await writer.WriteAsync(t.VariantNote, NpgsqlDbType.Text);
            count++;
        }
        tahotCounts[srcName] = count;
        totalOtTokens += count;
        Console.WriteLine($"[ETL]   -> {srcName}: {count:N0} tokens.");
    }
    await writer.CompleteAsync();
}

if (totalOtTokens < 300000)
    throw new InvalidOperationException($"Sanity check falhou: apenas {totalOtTokens:N0} tokens TAHOT (esperado >= 300.000 palavras massoréticas).");
Console.WriteLine($"[ETL]   -> Total TAHOT: {totalOtTokens:N0} tokens.");

// 3b. Streaming OpenBible.info Cross-References (CC BY 4.0)
Console.WriteLine("[ETL] Streaming OpenBible.info Cross-References (CC BY 4.0) para cross_references...");
int totalCrossRefs = 0;
await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY cross_references (
        from_book_id, from_chapter, from_verse,
        to_book_id, to_chapter, to_verse_start, to_verse_end, votes
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var xr in CrossReferenceParser.StreamFromZip(downloaded["openbible_cross_references"].LocalPath))
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(xr.FromBookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.FromChapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.FromVerse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.ToBookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.ToChapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.ToVerseStart, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.ToVerseEnd, NpgsqlDbType.Smallint);
        await writer.WriteAsync(xr.Votes, NpgsqlDbType.Integer);
        totalCrossRefs++;
    }
    await writer.CompleteAsync();
}
if (totalCrossRefs < 300000)
    throw new InvalidOperationException($"Sanity check falhou: apenas {totalCrossRefs:N0} referências cruzadas.");
Console.WriteLine($"[ETL]   -> {totalCrossRefs:N0} referências cruzadas carregadas.");

// 3c. Parse & COPY STEPBible TIPNR (People, Places, Other — CC BY 4.0)
Console.WriteLine("[ETL] Parseando e carregando STEPBible TIPNR (Pessoas, Lugares e Genealogias — CC BY 4.0)...");
var (tipnrEntities, tipnrRefs) = TipnrParser.ParseFile(downloaded["stepbible_tipnr"].LocalPath);
if (tipnrEntities.Count < 2500)
    throw new InvalidOperationException($"Sanity check falhou: apenas {tipnrEntities.Count:N0} entidades TIPNR.");
int tipnrEntityCount = tipnrEntities.Count;
int tipnrRefCount = tipnrRefs.Count;
Console.WriteLine($"[ETL]   -> {tipnrEntityCount:N0} entidades TIPNR e {tipnrRefCount:N0} vínculos versículo-entidade.");

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY biblical_entities (
        entity_id, unique_name, display_name, display_name_norm, category, entity_type,
        unified_strong, all_strongs, original_forms, description, tribe_or_area,
        parents, siblings, partners, offspring, founder_or_origin, inhabitants,
        google_map_url, briefest, brief, short_bio, article, total_refs
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var e in tipnrEntities)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(e.EntityId, NpgsqlDbType.Integer);
        await writer.WriteAsync(e.UniqueName, NpgsqlDbType.Text);
        await writer.WriteAsync(e.DisplayName, NpgsqlDbType.Text);
        await writer.WriteAsync(e.DisplayNameNorm, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Category, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.EntityType, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.UnifiedStrong, NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.AllStrongs, NpgsqlDbType.Array | NpgsqlDbType.Varchar);
        await writer.WriteAsync(e.OriginalForms, NpgsqlDbType.Array | NpgsqlDbType.Text);
        await writer.WriteAsync(e.Description, NpgsqlDbType.Text);
        await writer.WriteAsync(e.TribeOrArea, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Parents, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Siblings, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Partners, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Offspring, NpgsqlDbType.Text);
        await writer.WriteAsync(e.FounderOrOrigin, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Inhabitants, NpgsqlDbType.Text);
        await writer.WriteAsync(e.GoogleMapUrl, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Briefest, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Brief, NpgsqlDbType.Text);
        await writer.WriteAsync(e.ShortBio, NpgsqlDbType.Text);
        await writer.WriteAsync(e.Article, NpgsqlDbType.Text);
        await writer.WriteAsync(e.TotalRefs, NpgsqlDbType.Integer);
    }
    await writer.CompleteAsync();
}

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY entity_references (
        entity_id, book_id, chapter, verse, dstrong
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var r in tipnrRefs)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(r.EntityId, NpgsqlDbType.Integer);
        await writer.WriteAsync(r.BookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(r.Chapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(r.Verse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(r.DStrong, NpgsqlDbType.Varchar);
    }
    await writer.CompleteAsync();
}
tipnrEntities.Clear();
tipnrRefs.Clear();
GC.Collect();

// 3d. Parse & COPY Brenton Greek Septuagint (Public Domain) + STEPBible TVTMS Versification (CC BY 4.0)
Console.WriteLine("[ETL] Parseando Septuaginta Grega (eBible grcbrent_vpl.zip — Domínio Público)...");
var lxxVerses = LxxBrentonParser.ParseFromZip(downloaded["ebible_grcbrent"].LocalPath);
if (lxxVerses.Count < 25000)
    throw new InvalidOperationException($"Sanity check falhou: apenas {lxxVerses.Count:N0} versos LXX.");
int lxxVerseCount = lxxVerses.Count;
int lxxProtoCount = lxxVerses.Count(v => v.Canon == "protocanonical");
int lxxDeuteroCount = lxxVerseCount - lxxProtoCount;
Console.WriteLine($"[ETL]   -> {lxxVerseCount:N0} versos LXX (protocanônicos={lxxProtoCount:N0}, deuterocanônicos={lxxDeuteroCount:N0}).");

var existingLxxSet = new HashSet<(short BookId, short Chapter, short Verse)>(lxxVerses.Count);
await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY lxx_verses (
        book_id, chapter, verse, lxx_ref, verse_text, text_normalized, canon
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var v in lxxVerses)
    {
        existingLxxSet.Add((v.BookId, v.Chapter, v.Verse));
        await writer.StartRowAsync();
        await writer.WriteAsync(v.BookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(v.Chapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(v.Verse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(v.LxxRef, NpgsqlDbType.Varchar);
        await writer.WriteAsync(v.VerseText, NpgsqlDbType.Text);
        await writer.WriteAsync(v.TextNormalized, NpgsqlDbType.Text);
        await writer.WriteAsync(v.Canon, NpgsqlDbType.Varchar);
    }
    await writer.CompleteAsync();
}
lxxVerses.Clear();
GC.Collect();

Console.WriteLine("[ETL] Parseando mapeamento de versificação STEPBible TVTMS (Standard <-> LXX Brenton)...");
var vmapEntries = TvtmsVersificationParser.ParseFile(downloaded["stepbible_tvtms"].LocalPath, existingLxxSet);
int vmapCount = vmapEntries.Count;
Console.WriteLine($"[ETL]   -> {vmapCount:N0} deslocamentos de versificação Standard <-> LXX mapeados.");

await using (var writer = await conn.BeginBinaryImportAsync(
    """
    COPY versification_map (
        std_book_id, std_chapter, std_verse,
        lxx_book_id, lxx_chapter, lxx_verse, note
    ) FROM STDIN (FORMAT BINARY)
    """))
{
    foreach (var vm in vmapEntries)
    {
        await writer.StartRowAsync();
        await writer.WriteAsync(vm.StdBookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(vm.StdChapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(vm.StdVerse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(vm.LxxBookId, NpgsqlDbType.Smallint);
        await writer.WriteAsync(vm.LxxChapter, NpgsqlDbType.Smallint);
        await writer.WriteAsync(vm.LxxVerse, NpgsqlDbType.Smallint);
        await writer.WriteAsync(vm.Note, NpgsqlDbType.Text);
    }
    await writer.CompleteAsync();
}
vmapEntries.Clear();
existingLxxSet.Clear();
GC.Collect();

// 4. Populate FTS search_vector and occurrence counters (NT + OT)
Console.WriteLine("[ETL] Atualizando search_vector e contadores de ocorrências (F35, TR, Byz, NA28, MT)...");
await conn.ExecuteAsync(
    """
    UPDATE lexicon_entries
    SET search_vector =
        setweight(to_tsvector('english', COALESCE(short_gloss, '')), 'A') ||
        setweight(to_tsvector('english', COALESCE(strong_kjv_definition, '')), 'B') ||
        setweight(to_tsvector('english', COALESCE(strong_definition, '')), 'C');

    UPDATE lexicon_entries l
    SET occurrences_f35 = sub.cnt
    FROM (
        SELECT base_strong_code, COUNT(*)::int AS cnt
        FROM f35_tokens
        WHERE base_strong_code IS NOT NULL
        GROUP BY base_strong_code
    ) sub
    WHERE l.strong_code = sub.base_strong_code;

    UPDATE lexicon_entries l
    SET occurrences_f35 = sub.cnt
    FROM (
        SELECT strong_code, COUNT(*)::int AS cnt
        FROM f35_tokens
        WHERE strong_code IS NOT NULL
        GROUP BY strong_code
    ) sub
    WHERE l.is_extended = TRUE AND l.strong_code = sub.strong_code;

    UPDATE lexicon_entries l
    SET occurrences_tr = sub.tr_cnt,
        occurrences_byz = sub.byz_cnt,
        occurrences_na28 = sub.na28_cnt
    FROM (
        SELECT
            base_strong_code,
            COUNT(*) FILTER (WHERE in_tr)::int   AS tr_cnt,
            COUNT(*) FILTER (WHERE in_byz)::int  AS byz_cnt,
            COUNT(*) FILTER (WHERE in_na28)::int AS na28_cnt
        FROM nt_tokens
        WHERE base_strong_code IS NOT NULL
        GROUP BY base_strong_code
    ) sub
    WHERE l.strong_code = sub.base_strong_code;

    UPDATE lexicon_entries l
    SET occurrences_tr = sub.tr_cnt,
        occurrences_byz = sub.byz_cnt,
        occurrences_na28 = sub.na28_cnt
    FROM (
        SELECT
            strong_code,
            COUNT(*) FILTER (WHERE in_tr)::int   AS tr_cnt,
            COUNT(*) FILTER (WHERE in_byz)::int  AS byz_cnt,
            COUNT(*) FILTER (WHERE in_na28)::int AS na28_cnt
        FROM nt_tokens
        WHERE strong_code IS NOT NULL
        GROUP BY strong_code
    ) sub
    WHERE l.is_extended = TRUE AND l.strong_code = sub.strong_code;

    UPDATE lexicon_entries l
    SET occurrences_mt = sub.cnt
    FROM (
        SELECT base_strong_code, COUNT(*)::int AS cnt
        FROM ot_tokens
        WHERE in_mt = TRUE AND base_strong_code IS NOT NULL
        GROUP BY base_strong_code
    ) sub
    WHERE l.strong_code = sub.base_strong_code;

    UPDATE lexicon_entries l
    SET occurrences_mt = sub.cnt
    FROM (
        SELECT strong_code, COUNT(*)::int AS cnt
        FROM ot_tokens
        WHERE in_mt = TRUE AND strong_code IS NOT NULL
        GROUP BY strong_code
    ) sub
    WHERE l.is_extended = TRUE AND l.strong_code = sub.strong_code;
    """,
    transaction: tx, commandTimeout: 600);

// 5. Write audit metadata for all 16 sources
var auditRows = new List<(string Name, int Count, string? Notes)>
{
    ("strongs_greek", strongGreekCount, null),
    ("stepbible_tbesg", tbesgCount, null),
    ("stepbible_tflsj_main", lsjMainCount, null),
    ("stepbible_tflsj_extra", lsjExtraCount, null),
    ("stepbible_tagnt_mat_jhn", tagntMatJhnCount, null),
    ("stepbible_tagnt_act_rev", tagntActRevCount, null),
    ("abbott_smith", abbottCount, null),
    ("ebible_grcf35", f35Stats.TotalTokens,
        $"verses={f35Stats.TotalVerses};exact={f35Stats.ExactVerseMatches};spelling={f35Stats.SpellingVariantMatches};elision={f35Stats.ElisionMatches};form={f35Stats.UnambiguousFormMatches};lemma_only={f35Stats.UnambiguousLemmaOnlyMatches};untagged={f35Stats.UntaggedVariants}"),
    ("openscriptures_hebrew_strong", strongHebrewCount, null),
    ("openscriptures_lexical_index", lexicalIndexCount, null),
    ("openscriptures_bdb", bdbCount, null),
    ("stepbible_tbesh", tbeshCount, "CC BY 4.0 metadata only (dStrong/lemma/translit/morph/gloss)"),
    ("openbible_cross_references", totalCrossRefs, "OpenBible.info CC BY 4.0 (verse pairs + votes only)"),
    ("stepbible_tipnr", tipnrEntityCount, $"CC BY 4.0; entity_references={tipnrRefCount}"),
    ("ebible_grcbrent", lxxVerseCount, $"Public Domain; protocanonical={lxxProtoCount}; deuterocanonical={lxxDeuteroCount}"),
    ("stepbible_tvtms", vmapCount, "CC BY 4.0 Standard <-> LXX Brenton versification map")
};
foreach (var (name, cnt) in tahotCounts)
    auditRows.Add((name, cnt, null));

foreach (var (name, count, notes) in auditRows)
{
    var d = downloaded[name];
    await conn.ExecuteAsync(
        """
        INSERT INTO etl_metadata (source_name, source_url, version_ref, file_sha256, record_count, notes)
        VALUES (@Name, @Url, @VersionRef, @Sha256, @Count, @Notes);
        """,
        new { Name = name, d.Source.Url, d.Source.VersionRef, Sha256 = d.Sha256Hex, Count = count, Notes = notes },
        transaction: tx);
}

await tx.CommitAsync();

Console.WriteLine("[ETL] Executando ANALYZE nas tabelas...");
await conn.ExecuteAsync(
    "ANALYZE lexicon_entries, lexicon_abbott_smith, lexicon_lsj, lexicon_bdb, nt_tokens, f35_verses, f35_tokens, ot_tokens, cross_references, biblical_entities, entity_references, lxx_verses, versification_map;",
    commandTimeout: 600);

sw.Stop();
Console.WriteLine($"=== ETL Completo (AT + NT) concluído com sucesso em {sw.Elapsed.TotalSeconds:F1}s! ===");

static Dictionary<string, LexiconEntry> MergeAllLexicons(
    List<LexiconEntry> strongGreek,
    List<TbesgRow> tbesgRows,
    List<LexiconEntry> strongHebrew,
    Dictionary<string, LexicalIndexMetadata> lexicalIndex,
    List<TbeshRow> tbeshRows)
{
    var map = new Dictionary<string, LexiconEntry>(StringComparer.OrdinalIgnoreCase);

    // 1. Greek Strong + TBESG
    foreach (var s in strongGreek)
    {
        s.Language = "grc";
        map[s.StrongCode] = s;
    }

    foreach (var t in tbesgRows)
    {
        if (map.TryGetValue(t.StrongCode, out var existing))
        {
            if (string.IsNullOrWhiteSpace(existing.Lemma) && !string.IsNullOrWhiteSpace(t.Lemma))
            {
                existing.Lemma = t.Lemma;
                existing.LemmaNormalized = t.LemmaNormalized;
            }
            if (!string.IsNullOrWhiteSpace(t.Transliteration))
            {
                existing.Transliteration = t.Transliteration;
                existing.TransliterationNormalized = t.TransliterationNormalized;
            }
            existing.PosCode = t.PosCode ?? existing.PosCode;
            existing.ShortGloss = t.ShortGloss ?? existing.ShortGloss;
            existing.TbesgMeaning = t.MeaningMarkdown ?? existing.TbesgMeaning;
        }
        else
        {
            map.TryGetValue(t.BaseStrongCode, out var baseEntry);
            map[t.StrongCode] = new LexiconEntry
            {
                StrongCode = t.StrongCode,
                BaseStrongCode = t.BaseStrongCode,
                StrongNumber = t.StrongNumber,
                IsExtended = t.IsExtended,
                Language = "grc",
                Lemma = t.Lemma,
                LemmaNormalized = t.LemmaNormalized,
                Transliteration = t.Transliteration ?? baseEntry?.Transliteration,
                TransliterationNormalized = t.TransliterationNormalized ?? baseEntry?.TransliterationNormalized,
                PosCode = t.PosCode,
                ShortGloss = t.ShortGloss,
                TbesgMeaning = t.MeaningMarkdown,
                StrongDerivation = baseEntry?.StrongDerivation,
                StrongDefinition = baseEntry?.StrongDefinition,
                StrongKjvDefinition = baseEntry?.StrongKjvDefinition
            };
        }
    }

    foreach (var t in tbesgRows)
    {
        if (t.StrongCode != t.BaseStrongCode && map.TryGetValue(t.BaseStrongCode, out var baseEntry))
        {
            baseEntry.ShortGloss ??= t.ShortGloss;
            baseEntry.PosCode ??= t.PosCode;
            baseEntry.TbesgMeaning ??= t.MeaningMarkdown;
        }
    }

    // 2. Hebrew/Aramaic Strong + LexicalIndex (root/TWOT) + TBESH (CC BY 4.0 metadata only)
    foreach (var s in strongHebrew)
    {
        if (lexicalIndex.TryGetValue(s.BaseStrongCode, out var meta))
        {
            s.RootHebrew = meta.RootHebrew;
            s.TwotRef = meta.TwotRef;
            s.ShortGloss ??= meta.ShortDef;
        }
        map[s.StrongCode] = s;
    }

    foreach (var h in tbeshRows)
    {
        if (map.TryGetValue(h.StrongCode, out var existing))
        {
            if (string.IsNullOrWhiteSpace(existing.Lemma) && !string.IsNullOrWhiteSpace(h.Lemma))
            {
                existing.Lemma = h.Lemma;
                existing.LemmaNormalized = h.LemmaNormalized;
            }
            if (!string.IsNullOrWhiteSpace(h.Transliteration))
            {
                existing.Transliteration = h.Transliteration;
                existing.TransliterationNormalized = h.TransliterationNormalized;
            }
            existing.PosCode = h.PosCode ?? existing.PosCode;
            existing.ShortGloss = h.ShortGloss ?? existing.ShortGloss;
            if (h.Language == "arc")
                existing.Language = "arc";
        }
        else
        {
            map.TryGetValue(h.BaseStrongCode, out var baseEntry);
            map[h.StrongCode] = new LexiconEntry
            {
                StrongCode = h.StrongCode,
                BaseStrongCode = h.BaseStrongCode,
                StrongNumber = h.StrongNumber,
                IsExtended = h.IsExtended,
                Language = h.Language,
                Lemma = h.Lemma,
                LemmaNormalized = h.LemmaNormalized,
                RootHebrew = baseEntry?.RootHebrew,
                TwotRef = baseEntry?.TwotRef,
                Transliteration = h.Transliteration ?? baseEntry?.Transliteration,
                TransliterationNormalized = h.TransliterationNormalized ?? baseEntry?.TransliterationNormalized,
                PosCode = h.PosCode ?? baseEntry?.PosCode,
                ShortGloss = h.ShortGloss ?? baseEntry?.ShortGloss,
                StrongDerivation = baseEntry?.StrongDerivation,
                StrongDefinition = baseEntry?.StrongDefinition,
                StrongKjvDefinition = baseEntry?.StrongKjvDefinition
            };
        }
    }

    foreach (var h in tbeshRows)
    {
        if (h.StrongCode != h.BaseStrongCode && map.TryGetValue(h.BaseStrongCode, out var baseEntry))
        {
            baseEntry.ShortGloss ??= h.ShortGloss;
            baseEntry.PosCode ??= h.PosCode;
        }
    }

    return map;
}
