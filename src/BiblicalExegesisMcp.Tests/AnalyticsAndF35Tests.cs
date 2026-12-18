using System.Xml.Linq;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Morphology;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;
using BiblicalExegesisMcp.Etl.Parsers;
using Xunit;

namespace BiblicalExegesisMcp.Tests;

public sealed class AnalyticsAndF35Tests
{
    [Fact]
    public void TagntParser_MaterializesMeaningVariantsAndExtractsSpellingVariants()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp,
                """
                Word & Type	Greek	English translation	dStrongs = Grammar	Dictionary form =  Gloss	editions	Meaning variants	Spelling variants	Spanish translation	Sub-meaning	Conjoin word	sStrong+Instance	Alt Strongs
                Mat.1.5#05=NKO	Βόες (Boes)	Boaz	G1003=N-ASM-P	Βόες=Boaz	NA28+TR+Byz		Treg: Βοὸς ; +Byz+TR: Βοὸζ ;	Booz	Boaz	#05	G1003
                Mat.1.18#06=N(k)O	γένεσις (genesis)	birth	G1078=N-NSF	γένεσις=origin	NA28+SBL	γέννησις (t=gennēsis) birth - G1083=N-NSF in: TR+Byz		nacimiento	origin	#06	G1078
                """);

            var lemmas = new Dictionary<string, string> { ["G1083"] = "γέννησις" };
            var tokens = TagntParser.ParseFile(tmp, lemmas);

            Assert.Equal(3, tokens.Count);

            // Row 1: Mat 1:5 Βόες has spelling variants Βοὸς and Βοὸζ
            Assert.Contains("βοοζ", tokens[0].SpellingVariants);
            Assert.Contains("βοοσ", tokens[0].SpellingVariants);

            // Row 2: Mat 1:18 γένεσις (NA28+SBL)
            Assert.True(tokens[1].InNa28);
            Assert.False(tokens[1].InTr);
            Assert.False(tokens[1].InByz);

            // Row 3: Materialized replacement variant γέννησις (TR+Byz)
            Assert.Equal("γέννησις", tokens[2].SurfaceForm);
            Assert.Equal("G1083", tokens[2].StrongCode);
            Assert.Equal("N-NSF", tokens[2].MorphCode);
            Assert.Equal("γέννησις", tokens[2].Lemma);
            Assert.True(tokens[2].InTr);
            Assert.True(tokens[2].InByz);
            Assert.False(tokens[2].InNa28);
        }
        finally
        {
            File.Delete(tmp);
        }
    }

    [Fact]
    public void Family35Aligner_AlignsSpellingVariantsElisionsAndLemmaOnlyWithoutHallucinatingMorph()
    {
        var tagntTokens = new List<NtToken>
        {
            new()
            {
                BookId = 40, Chapter = 1, Verse = 5, WordPosition = 5,
                SurfaceForm = "Βόες", SurfaceNormalized = "βοεσ",
                StrongCode = "G1003", BaseStrongCode = "G1003", Lemma = "Βόες", LemmaNormalized = "βοεσ",
                MorphCode = "N-ASM-P", ContextualGloss = "Boaz", InByz = true, InTr = true,
                SpellingVariants = ["βοοσ", "βοοζ"]
            },
            new()
            {
                BookId = 40, Chapter = 1, Verse = 5, WordPosition = 6,
                SurfaceForm = "ἐπὶ", SurfaceNormalized = "επι",
                StrongCode = "G1909", BaseStrongCode = "G1909", Lemma = "ἐπί", LemmaNormalized = "επι",
                MorphCode = "PREP", ContextualGloss = "on", InByz = true, InTr = true
            },
            // Corpus tokens establishing τοῦ as unambiguous lemma G3588 but ambiguous gender (T-GSM vs T-GSN)
            new()
            {
                BookId = 40, Chapter = 2, Verse = 1, WordPosition = 1,
                SurfaceForm = "τοῦ", SurfaceNormalized = "του",
                StrongCode = "G3588", BaseStrongCode = "G3588", Lemma = "ὁ", LemmaNormalized = "ο",
                MorphCode = "T-GSM", InByz = true, InTr = true
            },
            new()
            {
                BookId = 40, Chapter = 2, Verse = 2, WordPosition = 1,
                SurfaceForm = "τοῦ", SurfaceNormalized = "του",
                StrongCode = "G3588", BaseStrongCode = "G3588", Lemma = "ὁ", LemmaNormalized = "ο",
                MorphCode = "T-GSN", InByz = true, InTr = true
            }
        };

        // F35 verse 1:5 has spelling variant Βοὸζ + elision ἐπ᾿ (with Greek psili U+1FBF) + extra τοῦ + unknown word
        const string f35Xml = """
            <verseFile>
              <v b="MAT" c="1" v="5">Βοὸζ ἐπ᾿ τοῦ ἀγνώστουτινος.</v>
            </verseFile>
            """;

        var (_, tokens, stats) = Family35ParserAndAligner.ParseAndAlignDocument(XDocument.Parse(f35Xml), tagntTokens);
        Assert.Equal(4, tokens.Count);

        // 1. Βοὸζ -> exact_spelling_variant_match
        Assert.Equal("exact_spelling_variant_match", tokens[0].AlignmentStatus);
        Assert.Equal("G1003", tokens[0].StrongCode);
        Assert.Equal("N-ASM-P", tokens[0].MorphCode);

        // 2. ἐπ᾿ -> elision_verse_match
        Assert.Equal("elision_verse_match", tokens[1].AlignmentStatus);
        Assert.Equal("G1909", tokens[1].StrongCode);
        Assert.Equal("PREP", tokens[1].MorphCode);

        // 3. τοῦ -> unambiguous_lemma_only (Strong G3588 filled, MorphCode stays NULL!)
        Assert.Equal("unambiguous_lemma_only", tokens[2].AlignmentStatus);
        Assert.Equal("G3588", tokens[2].StrongCode);
        Assert.Null(tokens[2].MorphCode);

        // 4. unknown word -> untagged_f35_variant
        Assert.Equal("untagged_f35_variant", tokens[3].AlignmentStatus);
        Assert.Null(tokens[3].StrongCode);
        Assert.Null(tokens[3].MorphCode);

        Assert.Equal(1, stats.SpellingVariantMatches);
        Assert.Equal(1, stats.ElisionMatches);
        Assert.Equal(1, stats.UnambiguousLemmaOnlyMatches);
        Assert.Equal(1, stats.UntaggedVariants);
    }

    [Theory]
    [InlineData("1Jo", "1Jn", null, null, null)]
    [InlineData("1Jo 5", "1Jn", (short)5, null, null)]
    [InlineData("Mt 1", "Mat", (short)1, null, null)]
    [InlineData("Sl 22", "Psa", (short)22, null, null)]
    [InlineData("Jo 1:1-18", "Jhn", (short)1, (short)1, (short)18)]
    public void ReferenceParser_ParseScope_HandlesBookChapterAndRange(
        string input, string expectedOsis, short? ch, short? v1, short? v2)
    {
        var (scope, err) = ReferenceParser.ParseScope(input);
        Assert.Null(err);
        Assert.NotNull(scope);
        Assert.Equal(expectedOsis, scope!.Book.OsisCode);
        Assert.Equal(ch, scope.Chapter);
        Assert.Equal(v1, scope.StartVerse);
        Assert.Equal(v2, scope.EndVerse);
    }

    [Theory]
    [InlineData("V-APM", false, "^V-APM")]
    [InlineData("HVhp", true, "^HVhp")]
    [InlineData("Vqw", true, "(^|[HA/])Vqw")]
    [InlineData("imperativo aoristo passivo", false, "^V-2?A[PEON]M")]
    [InlineData("hiphil perfeito", true, "^[HA]([^/]*/)*Vhp")]
    [InlineData("wayyiqtol", true, "^[HA]([^/]*/)*V[A-Za-z]w")]
    [InlineData("peal particípio", true, "^A([^/]*/)*Vq[rs]")]
    public void MorphPatternTranslator_TranslatesCodesAndNaturalLanguage(
        string input, bool expectedOt, string expectedRegexPrefix)
    {
        var (filter, err) = MorphPatternTranslator.Translate(input);
        Assert.Null(err);
        Assert.NotNull(filter);
        Assert.Equal(expectedOt, filter!.IsOldTestament);
        Assert.StartsWith(expectedRegexPrefix, filter.RegexPattern);
    }

    [Fact]
    public void Family35Aligner_SplitsEmDashJoinedWordsAndAlignsBothTokens()
    {
        var tagnt = new List<NtToken>
        {
            new()
            {
                BookId = 62, Chapter = 5, Verse = 6, WordPosition = 1, SubPosition = 0,
                SurfaceForm = "Χριστός", SurfaceNormalized = GreekNormalizer.NormalizeGreek("Χριστός"),
                StrongCode = "G5547", BaseStrongCode = "G5547", Lemma = "Χριστός",
                MorphCode = "N-NSM-T", InByz = true, InTr = true
            },
            new()
            {
                BookId = 62, Chapter = 5, Verse = 6, WordPosition = 2, SubPosition = 0,
                SurfaceForm = "οὐκ", SurfaceNormalized = GreekNormalizer.NormalizeGreek("οὐκ"),
                StrongCode = "G3756", BaseStrongCode = "G3756", Lemma = "οὐ",
                MorphCode = "PRT-N", InByz = true, InTr = true
            }
        };

        var xml = XDocument.Parse("""
            <bible>
              <v b="1JN" c="5" v="6">Χριστός—οὐκ</v>
            </bible>
            """);

        var (_, tokens, stats) = Family35ParserAndAligner.ParseAndAlignDocument(xml, tagnt);

        Assert.Equal(2, tokens.Count);
        Assert.Equal("Χριστός", tokens[0].SurfaceForm);
        Assert.Equal("—", tokens[0].PunctuationAfter);
        Assert.Equal("G5547", tokens[0].BaseStrongCode);
        Assert.Equal("οὐκ", tokens[1].SurfaceForm);
        Assert.Equal("G3756", tokens[1].BaseStrongCode);
        Assert.Equal(2, stats.ExactVerseMatches);
        Assert.Equal(0, stats.UntaggedVariants);
    }

    [Fact]
    public void TahotParser_MaterializesKetivTokenFromQereRow()
    {
        var tsv = string.Join('\n',
            "Gen.27.3#11=Q(K)\tצָֽיִד\\׃\ttza.yid\tgame\tH6718A\\H9016\tHNcmsa\tK= tzei.dah (צֵידָה\\׃) \"food\" (H6720\\H9016=HNcbsa)\tL= צָֽיִדה\\׃ ¦ ;\tH6718A=צַ֫יִד=game\t\t\t"
        );

        var tempFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempFile, tsv);
            var tokens = TahotParser.StreamFile(tempFile).ToList();

            Assert.Equal(2, tokens.Count);

            var qere = tokens.Single(t => t.InMt);
            Assert.False(qere.InKetiv);
            Assert.Equal("H6718", qere.BaseStrongCode);

            var ketiv = tokens.Single(t => t.InKetiv);
            Assert.False(ketiv.InMt);
            Assert.Equal("K", ketiv.SourceType);
            Assert.Equal("H6720", ketiv.BaseStrongCode);
            Assert.Equal("HNcbsa", ketiv.MorphCode);
            Assert.Equal("food", ketiv.ContextualGloss);
            Assert.Equal("צידה", ketiv.SurfaceNormalized);
        }
        finally
        {
            File.Delete(tempFile);
        }
    }
}
