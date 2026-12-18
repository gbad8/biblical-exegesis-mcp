using System.IO.Compression;
using System.Text;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Etl.Parsers;

public static class CrossReferenceParser
{
    /// <summary>
    /// Streams OpenBible.info cross-references (CC BY 4.0) directly from cross-references.zip
    /// without buffering all 344k rows in memory (safe for 1 GB RAM OCI VM).
    /// </summary>
    public static IEnumerable<CrossReferenceRow> StreamFromZip(string zipPath)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var entry = archive.Entries.FirstOrDefault(e =>
                        e.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                        e.Name.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"Arquivo TSV não encontrado em {zipPath}");

        using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("From Verse", StringComparison.OrdinalIgnoreCase) || line[0] == '#')
                continue;

            var row = ParseLine(line);
            if (row is not null)
                yield return row;
        }
    }

    public static CrossReferenceRow? ParseLine(string line)
    {
        var cols = line.Split('\t');
        if (cols.Length < 3)
            return null;

        if (!TryParseSingleOsis(cols[0].Trim(), out var fromBook, out var fromCh, out var fromV))
            return null;

        var toRaw = cols[1].Trim();
        short toBook, toCh, toVStart, toVEnd;

        var dashIdx = toRaw.IndexOf('-');
        if (dashIdx > 0)
        {
            var left = toRaw[..dashIdx].Trim();
            var right = toRaw[(dashIdx + 1)..].Trim();

            if (!TryParseSingleOsis(left, out toBook, out toCh, out toVStart))
                return null;

            if (TryParseSingleOsis(right, out var endBook, out var endCh, out var endV) &&
                endBook == toBook && endCh == toCh && endV >= toVStart)
            {
                toVEnd = endV;
            }
            else if (short.TryParse(right, out var simpleEndV) && simpleEndV >= toVStart)
            {
                toVEnd = simpleEndV;
            }
            else
            {
                toVEnd = toVStart;
            }
        }
        else
        {
            if (!TryParseSingleOsis(toRaw, out toBook, out toCh, out toVStart))
                return null;
            toVEnd = toVStart;
        }

        if (!int.TryParse(cols[2].Trim(), out var votes))
            votes = 0;

        return new CrossReferenceRow
        {
            FromBookId = fromBook,
            FromChapter = fromCh,
            FromVerse = fromV,
            ToBookId = toBook,
            ToChapter = toCh,
            ToVerseStart = toVStart,
            ToVerseEnd = toVEnd,
            Votes = votes
        };
    }

    private static bool TryParseSingleOsis(string raw, out short bookId, out short chapter, out short verse)
    {
        bookId = 0;
        chapter = 0;
        verse = 0;

        var parts = raw.Split('.');
        if (parts.Length < 3)
            return false;

        var book = BibleBookCatalog.FindByOsisOrUsfm(parts[0]);
        if (book is null)
            return false;

        if (!short.TryParse(parts[1], out chapter) || !short.TryParse(parts[2], out verse))
            return false;

        bookId = book.BookId;
        return true;
    }
}
