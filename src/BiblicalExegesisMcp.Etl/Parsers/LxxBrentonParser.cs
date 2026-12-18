using System.IO.Compression;
using System.Text;
using System.Xml;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Etl.Parsers;

public static class LxxBrentonParser
{
    /// <summary>
    /// Streams all Greek Septuagint verses (protocanonical + deuterocanonical) from eBible.org grcbrent_vpl.zip
    /// (Public Domain, Sir Lancelot C.L. Brenton / Codex Vaticanus).
    /// </summary>
    public static List<LxxVerse> ParseFromZip(string zipPath)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var xmlEntry = archive.Entries.FirstOrDefault(e =>
                           e.Name.Equals("grcbrent_vpl.xml", StringComparison.OrdinalIgnoreCase))
                       ?? archive.Entries.FirstOrDefault(e =>
                           e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                       ?? throw new InvalidOperationException($"grcbrent_vpl.xml não encontrado em {zipPath}");

        using var stream = xmlEntry.Open();
        return ParseXmlStream(stream);
    }

    public static List<LxxVerse> ParseXmlStream(Stream stream)
    {
        var result = new List<LxxVerse>(29000);
        var seen = new HashSet<(short BookId, short Chapter, short Verse)>();

        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "v")
                continue;

            var bookCode = reader.GetAttribute("b")?.Trim();
            var chRaw = reader.GetAttribute("c")?.Trim();
            var vRaw = reader.GetAttribute("v")?.Trim();
            var text = reader.ReadElementContentAsString().Trim().Normalize(NormalizationForm.FormC);

            if (string.IsNullOrEmpty(bookCode) || string.IsNullOrEmpty(text))
                continue;

            if (!short.TryParse(chRaw, out var chapter) || !short.TryParse(vRaw, out var verse))
                continue;

            var lxxRef = $"{bookCode}.{chapter}.{verse}";
            var book = BibleBookCatalog.FindByOsisOrUsfm(bookCode);
            if (book is null)
                continue;

            // In Brenton LXX, 2 Esdras (EZR) combines Ezra (chapters 1..10) + Nehemiah (chapters 11..23).
            // Map EZR ch 11..23 to Nehemiah (book_id 16) ch 1..13 while preserving native lxx_ref "EZR.11.1".
            short effectiveBookId = book.BookId;
            short effectiveChapter = chapter;
            string effectiveCanon = book.Canon;

            if (book.UsfmCode == "EZR" && chapter >= 11)
            {
                var neh = BibleBookCatalog.FindByOsisOrUsfm("NEH");
                if (neh is not null)
                {
                    effectiveBookId = neh.BookId;
                    effectiveChapter = (short)(chapter - 10);
                    effectiveCanon = neh.Canon;
                }
            }

            if (!seen.Add((effectiveBookId, effectiveChapter, verse)))
                continue;

            result.Add(new LxxVerse
            {
                BookId = effectiveBookId,
                Chapter = effectiveChapter,
                Verse = verse,
                LxxRef = lxxRef,
                VerseText = text,
                TextNormalized = NormalizeLxxSentence(text),
                Canon = effectiveCanon
            });
        }

        return result;
    }

    public static string NormalizeLxxSentence(string greekText)
    {
        var words = greekText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder(greekText.Length);
        foreach (var w in words)
        {
            var norm = GreekNormalizer.NormalizeGreek(w);
            if (norm.Length == 0)
                continue;
            if (sb.Length > 0)
                sb.Append(' ');
            sb.Append(norm);
        }
        return sb.ToString();
    }
}
