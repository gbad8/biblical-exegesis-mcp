using System.Text;
using System.Text.RegularExpressions;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Etl.Parsers;

public static partial class TvtmsVersificationParser
{
    // Matches OSIS refs in TVTMS like "Psa.22:1", "Jer.38:31", "Gen.6:1!a"
    [GeneratedRegex(@"^(?<book>[1-3]?[A-Za-z]{2,4})\.(?<ch>\d+):(?<v>\d+)", RegexOptions.Compiled)]
    private static partial Regex TvtmsRefRegex();

    /// <summary>
    /// Parses STEPBible TVTMS (CC BY 4.0) Expanded section to map Standard (KJV/PT) OT references
    /// to Brenton LXX (grcbrent) native verse numbering. Validates targets against existing LXX verses.
    /// </summary>
    public static List<VersificationMapEntry> ParseFile(
        string filePath,
        IReadOnlySet<(short BookId, short Chapter, short Verse)> existingLxxVerses)
    {
        using var reader = new StreamReader(filePath, Encoding.UTF8);
        return ParseReader(reader, existingLxxVerses);
    }

    public static List<VersificationMapEntry> ParseReader(
        TextReader reader,
        IReadOnlySet<(short BookId, short Chapter, short Verse)> existingLxxVerses)
    {
        // Track best candidate per Standard (BookId, Chapter, Verse) by SourceType priority
        var bestByStd = new Dictionary<(short BookId, short Chapter, short Verse), (int Priority, VersificationMapEntry Entry)>();
        bool inExpanded = false;

        while (reader.ReadLine() is { } line)
        {
            if (!inExpanded)
            {
                if (line.Contains("#DataStart(Expanded)", StringComparison.OrdinalIgnoreCase))
                    inExpanded = true;
                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || line[0] is '#' or '\'' or '=')
                continue;

            var cols = line.Split('\t');
            if (cols.Length < 4)
                continue;

            var sourceType = cols[0].Trim();
            var priority = GetBrentonSourcePriority(sourceType);
            if (priority <= 0)
                continue;

            var sourceRefRaw = cols[1].Trim();
            var stdRefRaw = cols[2].Trim();

            // Skip sub-verse split markers (!a, !b) or titles when standard ref isn't a numeric verse
            if (sourceRefRaw.Contains("Title", StringComparison.OrdinalIgnoreCase) ||
                stdRefRaw.Contains("Title", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!TryParseRef(sourceRefRaw, out var lxxBook, out var lxxCh, out var lxxV))
                continue;
            if (!TryParseRef(stdRefRaw, out var stdBook, out var stdCh, out var stdV))
                continue;

            // Only store genuine shifts (1:1 verses don't need map rows)
            if (stdBook == lxxBook && stdCh == lxxCh && stdV == lxxV)
                continue;

            // Validate target exists in our loaded grcbrent_vpl.xml
            if (existingLxxVerses.Count > 0 && !existingLxxVerses.Contains((lxxBook, lxxCh, lxxV)))
                continue;

            var note = cols.Length > 7 && !string.IsNullOrWhiteSpace(cols[7])
                ? cols[7].Trim()
                : null;

            var stdKey = (stdBook, stdCh, stdV);
            var entry = new VersificationMapEntry
            {
                StdBookId = stdBook,
                StdChapter = stdCh,
                StdVerse = stdV,
                LxxBookId = lxxBook,
                LxxChapter = lxxCh,
                LxxVerse = lxxV,
                Note = note
            };

            if (!bestByStd.TryGetValue(stdKey, out var existing) || priority > existing.Priority)
            {
                bestByStd[stdKey] = (priority, entry);
            }
        }

        return bestByStd.Values.Select(x => x.Entry).ToList();
    }

    private static int GetBrentonSourcePriority(string sourceType)
    {
        if (string.IsNullOrWhiteSpace(sourceType))
            return 0;

        // Ignore rows that apply to Eng-KJV (no shift relative to Standard) or NETS-only
        if (sourceType.Contains("Eng-KJV", StringComparison.OrdinalIgnoreCase) ||
            sourceType.Contains("NETS", StringComparison.OrdinalIgnoreCase) ||
            sourceType.Contains("GrkTitleSeparate", StringComparison.OrdinalIgnoreCase))
            return 0;

        if (sourceType.Contains("BrentonMerged", StringComparison.OrdinalIgnoreCase))
            return 100;
        if (sourceType.Contains("Brenton", StringComparison.OrdinalIgnoreCase))
            return 90;
        if (sourceType.Equals("Greek2", StringComparison.OrdinalIgnoreCase) ||
            sourceType.Contains("Greek2", StringComparison.OrdinalIgnoreCase))
            return 80;
        if (sourceType.Equals("Latin+Greek", StringComparison.OrdinalIgnoreCase))
            return 70;
        if (sourceType.Equals("Greek", StringComparison.OrdinalIgnoreCase))
            return 60;
        if (sourceType.Contains("Greek", StringComparison.OrdinalIgnoreCase))
            return 40;

        return 0;
    }

    private static bool TryParseRef(string raw, out short bookId, out short chapter, out short verse)
    {
        bookId = 0;
        chapter = 0;
        verse = 0;

        // Ignore range concatenations like "Gen.2:25-3:1" or "Gen.5:32; 6:1"
        if (raw.Contains('-') || raw.Contains(';'))
            return false;

        var m = TvtmsRefRegex().Match(raw);
        if (!m.Success)
            return false;

        var book = BibleBookCatalog.FindByOsisOrUsfm(m.Groups["book"].Value);
        if (book is null || !book.IsOldTestament)
            return false;

        if (!short.TryParse(m.Groups["ch"].Value, out chapter) ||
            !short.TryParse(m.Groups["v"].Value, out verse))
            return false;

        bookId = book.BookId;
        return true;
    }
}
