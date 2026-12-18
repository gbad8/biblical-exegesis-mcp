using System.Text.RegularExpressions;
using BiblicalExegesisMcp.Domain.Normalization;

namespace BiblicalExegesisMcp.Domain.Morphology;

public sealed record TranslatedMorphFilter(
    bool IsOldTestament,
    string RegexPattern,
    string Explanation);

/// <summary>
/// Deterministically translates either direct Robinson/OSHM partial codes (e.g. "V-APM", "V-2AA", "HVh", "Vqw", "AV")
/// or academic Portuguese/English morphological descriptions (e.g. "imperativo aoristo passivo", "hiphil perfeito", "wayyiqtol")
/// into safe PostgreSQL POSIX regex filters over morph_code.
/// </summary>
public static partial class MorphPatternTranslator
{
    [GeneratedRegex(@"^[A-Za-z0-9\-/%\*]+$", RegexOptions.Compiled)]
    private static partial Regex DirectCodeRegex();

    private static readonly string[] HebrewKeywordHints =
    [
        "qal", "niphal", "nifal", "piel", "pual", "hiphil", "hifil", "hophal", "hofal",
        "hithpael", "hitpael", "polel", "polal", "pilpel",
        "peal", "pael", "aphel", "haphel", "ithpeel", "ithpaal",
        "qatal", "weqatal", "yiqtol", "wayyiqtol", "coortativo", "cohortative",
        "jussivo", "jussive", "construto", "construct", "absoluto", "absolute",
        "aramaico", "aramaic", "hebraico", "hebrew", "sufixo"
    ];

    public static (TranslatedMorphFilter? Filter, string? Error) Translate(string? rawPattern, bool? forceOldTestament = null)
    {
        if (string.IsNullOrWhiteSpace(rawPattern))
            return (null, "Informe um padrão morfológico em `pattern` (ex: 'V-APM', 'imperativo aoristo passivo', 'HVhp', 'hiphil perfeito', 'wayyiqtol').");

        var trimmed = rawPattern.Trim();

        // Check if input looks like a direct Robinson or OSHM code (single token without spaces)
        if (!trimmed.Contains(' ') && DirectCodeRegex().IsMatch(trimmed) && LooksLikeDirectMorphCode(trimmed))
        {
            return TranslateDirectCode(trimmed, forceOldTestament);
        }

        // Otherwise parse natural PT/EN grammatical terms
        var norm = GreekNormalizer.NormalizeLatin(trimmed);
        var words = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool inferredOt = forceOldTestament ?? words.Any(w => HebrewKeywordHints.Contains(w));

        return inferredOt
            ? TranslateOshmDescription(words, trimmed)
            : TranslateRobinsonDescription(words, trimmed);
    }

    private static bool LooksLikeDirectMorphCode(string token)
    {
        // Robinson codes contain '-' or are uppercase POS tags (CONJ, PREP, ADV, INJ, PRT, COND, ARAM, HEB)
        if (token.Contains('-') || token.Contains('/') || token.Contains('%') || token.Contains('*'))
            return true;

        var upper = token.ToUpperInvariant();
        if (upper is "CONJ" or "PREP" or "ADV" or "INJ" or "PRT" or "COND" or "ARAM" or "HEB")
            return true;

        // OSHM codes start with H or A followed by uppercase POS (HV..., HN..., HA..., HT..., AV..., AN...) or Vq/Vh/Vp...
        if (token.Length >= 2 && token[0] is 'H' or 'A' && char.IsUpper(token[1]))
            return true;
        if (token.Length >= 2 && token[0] == 'V' && token[1] is 'q' or 'N' or 'p' or 'P' or 'h' or 'H' or 't' or 'o' or 'a')
            return true;

        return false;
    }

    private static (TranslatedMorphFilter? Filter, string? Error) TranslateDirectCode(string token, bool? forceOldTestament)
    {
        // Determine OT vs NT
        bool isOt;
        if (forceOldTestament.HasValue)
        {
            isOt = forceOldTestament.Value;
        }
        else if (token.Contains('-'))
        {
            isOt = false; // Robinson uses hyphens (e.g. V-AAI-3S, N-GSF)
        }
        else if (token.Contains('/') || (token.Length >= 2 && token[0] is 'H' or 'A' && char.IsUpper(token[1])) ||
                 (token.Length >= 2 && token[0] == 'V' && token[1] is 'q' or 'N' or 'p' or 'P' or 'h' or 'H' or 't'))
        {
            isOt = true;
        }
        else
        {
            isOt = false;
        }

        // Convert user wildcards * or % to regex .* and escape literal characters
        var escaped = Regex.Escape(token)
            .Replace(@"\*", ".*")
            .Replace("%", ".*");

        // For OSHM codes without leading H/A (like "Vqw" or "Ncfsa"), allow matching after H/A or '/'
        string regex;
        if (isOt && !(token[0] is 'H' or 'A'))
            regex = $@"(^|[HA/]){escaped}";
        else if (isOt)
            regex = $@"^{escaped}";
        else
            regex = $@"^{escaped}";

        return (new TranslatedMorphFilter(isOt, regex, $"Código direto `{token}` → regex `{regex}`"), null);
    }

    private static (TranslatedMorphFilter? Filter, string? Error) TranslateRobinsonDescription(string[] words, string original)
    {
        var set = new HashSet<string>(words, StringComparer.OrdinalIgnoreCase);

        string? pos = null;
        if (HasAny(set, "verbo", "verb", "imperativo", "imperative", "participio", "participle", "infinitivo", "infinitive",
                "indicativo", "indicative", "subjuntivo", "subjunctive", "optativo", "optative",
                "aoristo", "aorist", "imperfeito", "imperfect", "perfeito", "perfect", "futuro", "future", "presente", "present",
                "passivo", "passiva", "passive", "medio", "media", "middle", "ativo", "ativa", "active", "depoente", "deponent"))
            pos = "V";
        else if (HasAny(set, "substantivo", "noun")) pos = "N";
        else if (HasAny(set, "adjetivo", "adjective")) pos = "A";
        else if (HasAny(set, "artigo", "article")) pos = "T";
        else if (HasAny(set, "pronome", "pronoun")) pos = "[PRCDXIFSKQ]";
        else if (HasAny(set, "adverbio", "adverb")) pos = "ADV";
        else if (HasAny(set, "conjuncao", "conjunction")) pos = "CONJ";
        else if (HasAny(set, "preposicao", "preposition")) pos = "PREP";
        else if (HasAny(set, "particula", "particle")) pos = "PRT";

        if (pos is null)
            return (null, $"Não foi possível interpretar o padrão morfológico grego '{original}'. Use código Robinson (ex: 'V-APM', 'N-GSF') ou termos como 'imperativo aoristo passivo', 'particípio perfeito'.");

        if (pos is "ADV" or "CONJ" or "PREP" or "PRT")
            return (new TranslatedMorphFilter(false, $@"^{pos}($|-)", $"Robinson `{original}` → regex `^{pos}($|-)`"), null);

        // Case / Number / Gender
        string cas = HasAny(set, "nominativo", "nominative") ? "N"
            : HasAny(set, "genitivo", "genitive") ? "G"
            : HasAny(set, "dativo", "dative") ? "D"
            : HasAny(set, "acusativo", "accusative") ? "A"
            : HasAny(set, "vocativo", "vocative") ? "V"
            : "[NGDAV]";

        string num = HasAny(set, "singular") ? "S"
            : HasAny(set, "plural") ? "P"
            : "[SP]";

        string gen = HasAny(set, "masculino", "masculine") ? "M"
            : HasAny(set, "feminino", "feminine") ? "F"
            : HasAny(set, "neutro", "neuter") ? "N"
            : "[MFN]";

        string person = HasAny(set, "1a", "1", "primeira", "first") ? "1"
            : HasAny(set, "2a", "2", "segunda", "second") ? "2"
            : HasAny(set, "3a", "3", "terceira", "third") ? "3"
            : "[123]";

        if (pos == "V")
        {
            string tense = HasAny(set, "2aoristo", "segundo") && HasAny(set, "aoristo", "aorist") ? "2A"
                : HasAny(set, "aoristo", "aorist") ? "2?A"
                : HasAny(set, "presente", "present") ? "P"
                : HasAny(set, "imperfeito", "imperfect") ? "I"
                : HasAny(set, "futuro", "future") ? "2?F"
                : HasAny(set, "maisqueperfeito", "pluperfect") ? "2?Y"
                : HasAny(set, "perfeito", "perfect") ? "2?X"
                : "2?[PIFAXY]";

            string voice = HasAny(set, "ativa", "ativo", "active") ? "A"
                : HasAny(set, "media", "medio", "middle") ? "[MEDN]"
                : HasAny(set, "passiva", "passivo", "passive") ? "[PEON]"
                : HasAny(set, "depoente", "deponent") ? "[DON]"
                : "[AMPEDONQX]";

            string mood = HasAny(set, "indicativo", "indicative") ? "I"
                : HasAny(set, "subjuntivo", "subjunctive") ? "S"
                : HasAny(set, "optativo", "optative") ? "O"
                : HasAny(set, "imperativo", "imperative") ? "M"
                : HasAny(set, "infinitivo", "infinitive") ? "N"
                : HasAny(set, "participio", "participle") ? "P"
                : "[ISOMNP]";

            string tail = string.Empty;
            if (mood == "P" && (cas != "[NGDAV]" || num != "[SP]" || gen != "[MFN]"))
                tail = $@"-{cas}{num}{gen}";
            else if (mood != "N" && mood != "P" && (person != "[123]" || num != "[SP]"))
                tail = $@"-{person}{num}";

            var regex = $@"^V-{tense}{voice}{mood}{tail}";
            return (new TranslatedMorphFilter(false, regex, $"Robinson `{original}` → regex `{regex}`"), null);
        }

        // Nominal (N, A, T, Pronouns)
        var nomRegex = $@"^{pos}-[123]?{cas}{num}{gen}";
        return (new TranslatedMorphFilter(false, nomRegex, $"Robinson `{original}` → regex `{nomRegex}`"), null);
    }

    private static (TranslatedMorphFilter? Filter, string? Error) TranslateOshmDescription(string[] words, string original)
    {
        var set = new HashSet<string>(words, StringComparer.OrdinalIgnoreCase);

        string lang = HasAny(set, "aramaico", "aramaic", "peal", "pael", "aphel", "haphel", "ithpeel", "ithpaal")
            ? "A"
            : HasAny(set, "hebraico", "hebrew") ? "H" : "[HA]";

        bool isVerb = HasAny(set, "verbo", "verb", "qal", "niphal", "nifal", "piel", "pual", "hiphil", "hifil",
            "hophal", "hofal", "hithpael", "hitpael", "polel", "polal", "pilpel",
            "peal", "pael", "aphel", "haphel", "ithpeel", "ithpaal",
            "perfeito", "perfect", "qatal", "weqatal", "imperfeito", "imperfect", "yiqtol", "wayyiqtol",
            "imperativo", "imperative", "participio", "participle", "infinitivo", "infinitive", "coortativo", "cohortative", "jussivo", "jussive");

        if (isVerb)
        {
            string stem = HasAny(set, "qal", "peal") ? "q"
                : HasAny(set, "niphal", "nifal") ? "N"
                : HasAny(set, "piel", "pael") ? "p"
                : HasAny(set, "pual") ? "P"
                : HasAny(set, "hiphil", "hifil", "haphel") ? "h"
                : HasAny(set, "hophal", "hofal") ? "H"
                : HasAny(set, "hithpael", "hitpael", "ithpaal") ? "[tP]"
                : HasAny(set, "aphel") ? "a"
                : HasAny(set, "ithpeel") ? "[iu]"
                : HasAny(set, "polel") ? "o"
                : HasAny(set, "polal") ? "O"
                : HasAny(set, "pilpel") ? "l"
                : "[A-Za-z]";

            string conj = HasAny(set, "wayyiqtol") ? "w"
                : HasAny(set, "weqatal") ? "q"
                : HasAny(set, "perfeito", "perfect", "qatal") ? "p"
                : HasAny(set, "imperfeito", "imperfect", "yiqtol") ? "i"
                : HasAny(set, "imperativo", "imperative") ? "v"
                : HasAny(set, "coortativo", "cohortative") ? "h"
                : HasAny(set, "jussivo", "jussive") ? "j"
                : HasAny(set, "participio", "participle") && HasAny(set, "passivo", "passive") ? "s"
                : HasAny(set, "participio", "participle") ? "[rs]"
                : HasAny(set, "infinitivo", "infinitive") && HasAny(set, "absoluto", "absolute") ? "a"
                : HasAny(set, "infinitivo", "infinitive") && HasAny(set, "construto", "construct") ? "c"
                : HasAny(set, "infinitivo", "infinitive") ? "[ac]"
                : "[pqiwhjvrsac]";

            // Match verb either at root start (HV...) or after prefixes (Hc/Vqw...)
            var regex = $@"^{lang}([^/]*/)*V{stem}{conj}";
            return (new TranslatedMorphFilter(true, regex, $"OSHM `{original}` → regex `{regex}`"), null);
        }

        if (HasAny(set, "substantivo", "noun", "construto", "construct", "absoluto", "absolute"))
        {
            string state = HasAny(set, "construto", "construct") ? "c"
                : HasAny(set, "absoluto", "absolute") ? "a"
                : HasAny(set, "determinado", "enfatico") ? "d"
                : "[acd]";
            var regex = $@"^{lang}([^/]*/)*N[cgp][mfbc][spd]{state}";
            return (new TranslatedMorphFilter(true, regex, $"OSHM `{original}` → regex `{regex}`"), null);
        }

        if (HasAny(set, "sufixo", "suffix"))
        {
            var regex = $@"^{lang}.*/Sp";
            return (new TranslatedMorphFilter(true, regex, $"OSHM `{original}` → regex `{regex}`"), null);
        }

        return (null, $"Não foi possível interpretar o padrão morfológico hebraico/aramaico '{original}'. Use código OSHM (ex: 'HVhp', 'Vqw', 'AV') ou termos como 'hiphil perfeito', 'wayyiqtol', 'peal particípio'.");
    }

    private static bool HasAny(HashSet<string> set, params string[] candidates) =>
        candidates.Any(set.Contains);
}
