using System.Text;
using BiblicalExegesisMcp.Domain.References;
using BiblicalExegesisMcp.Etl.Parsers;
using Xunit;

namespace BiblicalExegesisMcp.Tests;

public sealed class Bloco2DatasetsTests
{
    [Fact]
    public void CrossReferenceParser_ParsesSingleVerseAndVerseRange()
    {
        var single = CrossReferenceParser.ParseLine("Gen.1.1\tRev.4.11\t209");
        Assert.NotNull(single);
        Assert.Equal(1, single!.FromBookId);
        Assert.Equal(1, single.FromChapter);
        Assert.Equal(1, single.FromVerse);
        Assert.Equal(66, single.ToBookId);
        Assert.Equal(4, single.ToChapter);
        Assert.Equal(11, single.ToVerseStart);
        Assert.Equal(11, single.ToVerseEnd);
        Assert.Equal(209, single.Votes);

        var range = CrossReferenceParser.ParseLine("Gen.1.1\tCol.1.16-Col.1.17\t179");
        Assert.NotNull(range);
        Assert.Equal(51, range!.ToBookId);
        Assert.Equal(1, range.ToChapter);
        Assert.Equal(16, range.ToVerseStart);
        Assert.Equal(17, range.ToVerseEnd);
        Assert.Equal(179, range.Votes);
    }

    [Fact]
    public void TipnrParser_ParsesPersonGenealogyStrongsAndReferences()
    {
        var sample = string.Join('\n',
            "$========== PERSON(s)",
            "Aaron@Exo.4.14-Heb=H0175\tHigh Priest living at the time of Egypt and Wilderness\tAmram@Exo.6.18-1Ch + Jochebed@Exo.6.20-Num\tMoses@Exo.2.10-Rev, Miriam@Exo.15.20-Mic\tElisheba@Exo.6.23\tNadab@Exo.6.23-1Ch, Eleazar@Exo.6.23-Ezr\tTribe of Levi\t#A high priest from Levi\tMale",
            "\u2013 Named\tAaron@Exo.4.14-Heb\tH0175«H0175=אַהֲרֹן\tAaron\tlink\tExo.4.14; Lev.1.5; Num.20.26a",
            "\u2013 Greek\tAaron@Exo.4.14-Heb\tG0002«G0002=Ἀαρών\tAaron\tLuk.1.5; Heb.5.4",
            "\u2013 Total\tAaron\tAaron\tH0175, G0002\tExo.4.14\t206",
            "@Briefest= High Priest",
            "@Brief= Moses' brother, first high priest of Israel",
            "@Article= Aaron was the older brother of Moses.<BR>God chose Aaron.",
            "$========== PLACE",
            "Bethlehem@Gen.35.19-Jhn=H1035\tBethlehem\tSalma@1Ch.2.51\tDavid@1Sa.16.13\thttps://maps.google.com/?q=31.7,35.2\t\tJudah\t#Town in Judah\tPlace",
            "\u2013 Named\tBethlehem@Gen.35.19-Jhn\tH1035«H1035=בֵּית לֶחֶם\tBethlehem\tlink\tMic.5.2; Mat.2.1",
            "@Brief= Birthplace of David and Jesus"
        );

        using var reader = new StringReader(sample);
        var (entities, refs) = TipnrParser.ParseReader(reader);

        Assert.Equal(2, entities.Count);

        var aaron = entities[0];
        Assert.Equal("Aaron", aaron.DisplayName);
        Assert.Equal("PERSON", aaron.Category);
        Assert.Equal("H0175", aaron.UnifiedStrong);
        Assert.Contains("H0175", aaron.AllStrongs);
        Assert.Contains("G0002", aaron.AllStrongs);
        Assert.Contains("ααρων", aaron.OriginalForms);
        Assert.Equal("Tribe of Levi", aaron.TribeOrArea);
        Assert.Equal(206, aaron.TotalRefs);
        Assert.Contains("\n\n", aaron.Article);

        var aaronRefs = refs.Where(r => r.EntityId == aaron.EntityId).ToList();
        Assert.Equal(5, aaronRefs.Count);

        var bethlehem = entities[1];
        Assert.Equal("PLACE", bethlehem.Category);
        Assert.Equal("Bethlehem", bethlehem.DisplayName);
        Assert.StartsWith("https://maps.google.com", bethlehem.GoogleMapUrl);
    }

    [Fact]
    public void LxxBrentonParser_ParsesProtoDeuteroAndNehemiahInsideEzra()
    {
        var xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <verseFile>
              <v b="GEN" c="1" v="1">ἘΝ ἀρχῇ ἐποίησεν ὁ Θεὸς τὸν οὐρανὸν καὶ τὴν γῆν.</v>
              <v b="PSA" c="22" v="1">Ψαλμὸς τῷ Δαυίδ. Κύριος ποιμαίνει με, καὶ οὐδέν με ὑστερήσει.</v>
              <v b="EZR" c="11" v="1">Λόγοι Νεεμία υἱοῦ Ἀχαλία.</v>
              <v b="WIS" c="2" v="12">Ἐνεδρεύσωμεν τὸν δίκαιον.</v>
            </verseFile>
            """;

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        var verses = LxxBrentonParser.ParseXmlStream(ms);

        Assert.Equal(4, verses.Count);

        var gen = verses[0];
        Assert.Equal(1, gen.BookId);
        Assert.Equal("protocanonical", gen.Canon);
        Assert.Contains("εποιησεν ο θεοσ", gen.TextNormalized);

        var neh = verses[2];
        Assert.Equal(16, neh.BookId); // Nehemiah
        Assert.Equal(1, neh.Chapter);
        Assert.Equal("EZR.11.1", neh.LxxRef);

        var wis = verses[3];
        Assert.Equal(71, wis.BookId); // Wisdom of Solomon
        Assert.Equal("deuterocanonical", wis.Canon);
    }

    [Fact]
    public void TvtmsVersificationParser_MapsBrentonPsalmsAndJeremiahShifts()
    {
        var sample = string.Join('\n',
            "Header lines...",
            "#DataStart(Expanded)",
            "SourceType\tSourceRef\tStandardRef\tAction\tNoteMarker\tReversification Note\tVersification Note\tAncient Versions\tTests",
            "Eng-KJV\tPsa.23:1\tPsa.23:1\tKeep verse\t\t\t\t(Hebrew=23:1 • Greek=22:1)\t",
            "Latin+Greek\tPsa.22:1\tPsa.23:1\tRenumber verse\t\t\t\t(Hebrew=23:1 • Latin=22:1 • Greek=22:1)\t",
            "Greek2\tJer.38:31\tJer.31:31\tRenumber verse\t\t\t\t(Hebrew=31:31 • Greek=38:31)\t"
        );

        var existingLxx = new HashSet<(short, short, short)>
        {
            (19, 22, 1), // PSA 22:1
            (24, 38, 31) // JER 38:31
        };

        using var reader = new StringReader(sample);
        var maps = TvtmsVersificationParser.ParseReader(reader, existingLxx);

        Assert.Equal(2, maps.Count);
        var psa = Assert.Single(maps, m => m.StdBookId == 19 && m.StdChapter == 23 && m.StdVerse == 1);
        Assert.Equal(22, psa.LxxChapter);
        Assert.Equal(1, psa.LxxVerse);

        var jer = Assert.Single(maps, m => m.StdBookId == 24 && m.StdChapter == 31 && m.StdVerse == 31);
        Assert.Equal(38, jer.LxxChapter);
        Assert.Equal(31, jer.LxxVerse);
    }

    [Theory]
    [InlineData("Moisés", "Moses")]
    [InlineData("Tiago", "James")]
    [InlineData("Belém", "Bethlehem")]
    [InlineData("Jó", "Job")]
    [InlineData("João", "John")]
    [InlineData("Jerusalém", "Jerusalem")]
    public void PortugueseEntityAliases_ResolvesCommonBiblicalNames(string pt, string expectedEn)
    {
        Assert.Equal(expectedEn, PortugueseEntityAliases.TryResolveToEnglish(pt));
    }
}
