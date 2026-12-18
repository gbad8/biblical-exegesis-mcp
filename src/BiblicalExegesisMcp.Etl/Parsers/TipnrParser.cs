using System.Text;
using System.Text.RegularExpressions;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Etl.Parsers;

public static partial class TipnrParser
{
    // Matches dStrong/eStrong/form triples like "H0175«H0175=אַהֲרֹן" or "G0002«G0002=Ἀαρών"
    [GeneratedRegex(@"(?<strongs>[HG]\d{1,5}[A-Za-z]?(?:«[HG]\d{1,5}[A-Za-z]?)?)=(?<form>[^\s\t;]+)", RegexOptions.Compiled)]
    private static partial Regex StrongFormRegex();

    // Matches individual verse references like "Exo.4.14", "1Ch.6.3a", "Num.20.26b"
    [GeneratedRegex(@"(?<book>[1-3]?[A-Za-z]{2,4})\.(?<ch>\d+)\.(?<v>\d+)", RegexOptions.Compiled)]
    private static partial Regex SingleRefRegex();

    // Matches Strong codes anywhere in a field
    [GeneratedRegex(@"\b[HG]\d{4,5}[A-Z]?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex AnyStrongRegex();

    // Strips STEPBible inline markup tags like <ref="Est.1.10">Est.1.10</ref>, <strong="H0005">Abagtha</strong>, <BR>
    [GeneratedRegex(@"<br\s*/?>", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex BrTagRegex();

    [GeneratedRegex(@"</?(?:ref|strong|a|i|b|u|span)[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex InlineTagRegex();

    public static (List<BiblicalEntity> Entities, List<EntityReferenceRow> References) ParseFile(string filePath)
    {
        using var reader = new StreamReader(filePath, Encoding.UTF8);
        return ParseReader(reader);
    }

    public static (List<BiblicalEntity> Entities, List<EntityReferenceRow> References) ParseReader(TextReader reader)
    {
        var entities = new List<BiblicalEntity>(5000);
        var refs = new List<EntityReferenceRow>(80000);
        var seenUniqueNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string? activeCategory = null;
        bool inDataSection = false;

        BiblicalEntity? current = null;
        var currentStrongs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var currentForms = new HashSet<string>(StringComparer.Ordinal);
        var currentRefs = new Dictionary<(short BookId, short Chapter, short Verse), string?>();
        int nextEntityId = 0;

        void FlushCurrent()
        {
            if (current is null)
                return;

            if (seenUniqueNames.Add(current.UniqueName))
            {
                if (!string.IsNullOrEmpty(current.UnifiedStrong))
                    AddStrongWithBase(currentStrongs, current.UnifiedStrong);

                current.AllStrongs = currentStrongs.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToArray();
                current.OriginalForms = currentForms.OrderBy(f => f, StringComparer.Ordinal).ToArray();
                if (current.TotalRefs == 0 && currentRefs.Count > 0)
                    current.TotalRefs = currentRefs.Count;

                entities.Add(current);
                foreach (var ((bookId, ch, v), dstrong) in currentRefs)
                {
                    refs.Add(new EntityReferenceRow
                    {
                        EntityId = current.EntityId,
                        BookId = bookId,
                        Chapter = ch,
                        Verse = v,
                        DStrong = dstrong
                    });
                }
            }

            current = null;
            currentStrongs.Clear();
            currentForms.Clear();
            currentRefs.Clear();
        }

        while (reader.ReadLine() is { } rawLine)
        {
            var line = rawLine.TrimEnd('\r', '\n');
            if (string.IsNullOrWhiteSpace(line))
                continue;

            // Detect section headers: "$========== PERSON(s)", "$========== PLACE", "$========== OTHER"
            // Note: header documentation has "$==========PERSON(s)" (no space) and template line "UnifiedName=uStrong"
            if (line.StartsWith("$==========", StringComparison.Ordinal))
            {
                FlushCurrent();
                var upper = line.ToUpperInvariant();
                if (upper.Contains("PERSON"))
                    activeCategory = "PERSON";
                else if (upper.Contains("PLACE"))
                    activeCategory = "PLACE";
                else if (upper.Contains("OTHER"))
                    activeCategory = "OTHER";
                else
                    activeCategory = null;

                // Real data blocks always follow a "$==========" with a space after the "=" or come after field docs
                inDataSection = activeCategory is not null;
                continue;
            }

            if (!inDataSection || activeCategory is null)
                continue;

            // Skip documentation template lines
            if (line.StartsWith("UnifiedName=", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("UniqueName=", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("‖", StringComparison.Ordinal) ||
                line.StartsWith("Header fields", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("VARIANTS", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("*", StringComparison.Ordinal))
            {
                if (line.StartsWith("UnifiedName=", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("UniqueName=", StringComparison.OrdinalIgnoreCase))
                {
                    // That was a documentation block, not a live entity block
                    inDataSection = false;
                }
                continue;
            }

            // Sub-lines of the current entity
            if (current is not null)
            {
                if (line.StartsWith("@Briefest=", StringComparison.OrdinalIgnoreCase))
                {
                    current.Briefest = CleanMarkup(line["@Briefest=".Length..]);
                    continue;
                }
                if (line.StartsWith("@Brief=", StringComparison.OrdinalIgnoreCase))
                {
                    current.Brief = CleanMarkup(line["@Brief=".Length..]);
                    continue;
                }
                if (line.StartsWith("@Short=", StringComparison.OrdinalIgnoreCase))
                {
                    current.ShortBio = CleanMarkup(line["@Short=".Length..]);
                    continue;
                }
                if (line.StartsWith("@Article=", StringComparison.OrdinalIgnoreCase))
                {
                    current.Article = CleanMarkup(line["@Article=".Length..]);
                    continue;
                }
                if (line.StartsWith("@Ambiguity=", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Sub-record lines start with en-dash '–' (U+2013) or '-' or tab
                if (line[0] is '\u2013' or '-' or '\t')
                {
                    ParseSubLine(line, current, currentStrongs, currentForms, currentRefs);
                    continue;
                }
            }

            // Otherwise, this should be the main entity header line: "UniqueName=uStrong\t..."
            var cols = line.Split('\t');
            var col0 = cols[0].Trim();
            if (!col0.Contains('@') && !col0.Contains('='))
                continue;

            FlushCurrent();

            var (uniqueName, displayName, uStrong) = ParseHeaderIdentifier(col0);
            if (string.IsNullOrEmpty(uniqueName) || string.IsNullOrEmpty(displayName))
                continue;

            nextEntityId++;
            current = new BiblicalEntity
            {
                EntityId = nextEntityId,
                UniqueName = uniqueName,
                DisplayName = displayName,
                DisplayNameNorm = GreekNormalizer.NormalizeLatin(displayName),
                Category = activeCategory,
                UnifiedStrong = uStrong
            };

            if (activeCategory == "PERSON")
            {
                current.Description = GetCol(cols, 1);
                current.Parents = CleanRelatives(GetCol(cols, 2));
                current.Siblings = CleanRelatives(GetCol(cols, 3));
                current.Partners = CleanRelatives(GetCol(cols, 4));
                current.Offspring = CleanRelatives(GetCol(cols, 5));
                current.TribeOrArea = GetCol(cols, 6);
                var summary = CleanMarkup(GetCol(cols, 7)?.TrimStart('#'));
                if (!string.IsNullOrEmpty(summary) && string.IsNullOrEmpty(current.ShortBio))
                    current.ShortBio = summary;
                current.EntityType = GetCol(cols, 8);
            }
            else if (activeCategory == "PLACE")
            {
                var openBibleName = GetCol(cols, 1);
                current.FounderOrOrigin = CleanRelatives(GetCol(cols, 2));
                current.Inhabitants = CleanRelatives(GetCol(cols, 3));
                current.GoogleMapUrl = ExtractUrl(GetCol(cols, 4));
                current.TribeOrArea = GetCol(cols, 6);
                current.Description = CleanMarkup(GetCol(cols, 7)?.TrimStart('#')) ?? openBibleName;
                current.EntityType = GetCol(cols, 8) ?? "Place";
            }
            else // OTHER
            {
                current.Description = GetCol(cols, 1);
                var summary = CleanMarkup(GetCol(cols, 7)?.TrimStart('#'));
                if (!string.IsNullOrEmpty(summary))
                    current.ShortBio = summary;
                current.EntityType = GetCol(cols, 8) ?? "Other";
            }
        }

        FlushCurrent();
        return (entities, refs);
    }

    private static void ParseSubLine(
        string line,
        BiblicalEntity entity,
        HashSet<string> strongs,
        HashSet<string> forms,
        Dictionary<(short BookId, short Chapter, short Verse), string?> refs)
    {
        var cols = line.Split('\t');
        var kind = cols[0].TrimStart('\u2013', '-', ' ', '\t').Trim();

        if (kind.Equals("Total", StringComparison.OrdinalIgnoreCase))
        {
            // Col 3: All dStrongs; Col 5 (or last numeric col): total count
            if (cols.Length > 3)
            {
                foreach (Match m in AnyStrongRegex().Matches(cols[3]))
                    AddStrongWithBase(strongs, m.Value);
            }

            for (int i = cols.Length - 1; i >= 4; i--)
            {
                if (int.TryParse(cols[i].Trim(), out var totalCount) && totalCount > 0)
                {
                    entity.TotalRefs = totalCount;
                    break;
                }
            }
            return;
        }

        // Standard sub-line: Col 2 = "dStrong«eStrong=Heb/Grk", Col 4/5 = "All Refs"
        string? lineDStrong = null;
        if (cols.Length > 2 && !string.IsNullOrWhiteSpace(cols[2]))
        {
            var strongCol = cols[2].Trim();
            foreach (Match m in StrongFormRegex().Matches(strongCol))
            {
                var strongRaw = m.Groups["strongs"].Value;
                var form = m.Groups["form"].Value.Trim().Normalize(NormalizationForm.FormC);
                if (!string.IsNullOrEmpty(form))
                {
                    forms.Add(form);
                    if (HebrewNormalizer.ContainsHebrew(form))
                    {
                        var hNorm = HebrewNormalizer.NormalizeHebrew(form);
                        if (!string.IsNullOrEmpty(hNorm))
                            forms.Add(hNorm);
                    }
                    else if (GreekNormalizer.ContainsGreek(form))
                    {
                        var gNorm = GreekNormalizer.NormalizeGreek(form);
                        if (!string.IsNullOrEmpty(gNorm))
                            forms.Add(gNorm);
                    }
                }

                foreach (Match sm in AnyStrongRegex().Matches(strongRaw))
                {
                    var normalized = AddStrongWithBase(strongs, sm.Value);
                    lineDStrong ??= normalized;
                }
            }

            // Fallback: capture any Strong code even without "=form"
            foreach (Match sm in AnyStrongRegex().Matches(strongCol))
            {
                var normalized = AddStrongWithBase(strongs, sm.Value);
                lineDStrong ??= normalized;
            }
        }

        // Parse exhaustive references from cols 4..end
        for (int i = 4; i < cols.Length; i++)
        {
            var col = cols[i];
            if (string.IsNullOrWhiteSpace(col) || col.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (Match m in SingleRefRegex().Matches(col))
            {
                var book = BibleBookCatalog.FindByOsisOrUsfm(m.Groups["book"].Value);
                if (book is null)
                    continue;
                if (!short.TryParse(m.Groups["ch"].Value, out var ch) ||
                    !short.TryParse(m.Groups["v"].Value, out var v))
                    continue;

                var key = (book.BookId, ch, v);
                if (!refs.ContainsKey(key))
                    refs[key] = lineDStrong;
            }
        }
    }

    private static (string UniqueName, string DisplayName, string? UnifiedStrong) ParseHeaderIdentifier(string col0)
    {
        string uniqueName = col0;
        string? uStrong = null;

        var eqIdx = col0.IndexOf('=');
        if (eqIdx > 0)
        {
            uniqueName = col0[..eqIdx].Trim();
            var rawStrong = col0[(eqIdx + 1)..].Trim();
            var m = AnyStrongRegex().Match(rawStrong);
            if (m.Success)
            {
                var parsed = StrongCodeNormalizer.TryNormalize(m.Value);
                uStrong = parsed?.StrongCode ?? m.Value.ToUpperInvariant();
            }
        }

        var atIdx = uniqueName.IndexOf('@');
        var display = atIdx > 0 ? uniqueName[..atIdx].Trim() : uniqueName;
        // Strip pipe alternates like "Abram|Abraham" -> keep primary display name "Abraham" (right side is unified)
        var pipeIdx = display.LastIndexOf('|');
        if (pipeIdx >= 0 && pipeIdx < display.Length - 1)
            display = display[(pipeIdx + 1)..].Trim();

        display = display.Replace('_', ' ').Trim();
        return (uniqueName, display, uStrong);
    }

    private static string? AddStrongWithBase(HashSet<string> set, string raw)
    {
        var parsed = StrongCodeNormalizer.TryNormalize(raw);
        if (parsed is null)
            return null;

        set.Add(parsed.StrongCode);
        if (parsed.BaseStrongCode != parsed.StrongCode)
            set.Add(parsed.BaseStrongCode);
        return parsed.StrongCode;
    }

    private static string? GetCol(string[] cols, int idx)
    {
        if (idx >= cols.Length)
            return null;
        var val = cols[idx].Trim();
        return string.IsNullOrWhiteSpace(val) || val is ">" or "–" or "-" ? null : val;
    }

    private static string? CleanRelatives(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var trimmed = raw.Trim();
        if (trimmed is "+" or "+ " or " +")
            return null;
        return trimmed;
    }

    private static string? ExtractUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var idx = raw.IndexOf("http", StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? raw[idx..].Trim() : null;
    }

    private static string? CleanMarkup(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var s = BrTagRegex().Replace(raw, "\n\n");
        s = InlineTagRegex().Replace(s, string.Empty);
        s = s.Replace("  ", " ").Trim();
        return string.IsNullOrWhiteSpace(s) ? null : s;
    }
}
