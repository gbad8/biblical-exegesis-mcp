using System.ComponentModel;
using BiblicalExegesisMcp.Domain.Models;
using BiblicalExegesisMcp.Domain.Prompts;
using BiblicalExegesisMcp.Domain.References;
using BiblicalExegesisMcp.Infrastructure.Repositories;
using BiblicalExegesisMcp.Server.Formatting;
using ModelContextProtocol.Server;

namespace BiblicalExegesisMcp.Server.Tools;

[McpServerToolType]
public sealed class ExegesisTools
{
    private readonly ExegesisRepository _repository;

    public ExegesisTools(ExegesisRepository repository)
    {
        _repository = repository;
    }

    [McpServerTool(Name = "lookup_strong")]
    [Description("Consulta lexicográfica exata por código Strong Grego (ex: 'G3056', '3056', 'G0025A') ou Hebraico/Aramaico (ex: 'H7225', 'H2617', 'H0430'). Para Grego entrega TBESG, Strong, Abbott-Smith (sinônimos e LXX) e LSJ; para Hebraico/Aramaico entrega glosa TBESH, raiz semítica, TWOT, Strong Hebraico e Brown-Driver-Briggs (BDB) completo sob demanda.")]
    public async Task<string> LookupStrongAsync(
        [Description("Código Strong grego ('G3056', '3056') ou hebraico/aramaico ('H7225', 'H2617', 'H1254A').")] string code,
        [Description("Nível de detalhe: 'brief' (resumo + etimologia), 'standard' (padrão: + Strong + Abbott-Smith/resumo BDB + resumo LSJ) ou 'full' (+ LSJ ou BDB integral paginado).")] string detail_level = "standard",
        [Description("Offset em caracteres para paginação de verbetes extensos (LSJ ou BDB) no modo 'full'.")] int lsj_offset = 0,
        [Description("Limite máximo de caracteres do LSJ/BDB retornados por chamada no modo 'full' (1000..40000).")] int lsj_max_chars = 12000,
        CancellationToken ct = default)
    {
        var result = await _repository.LookupStrongAsync(code, ct);
        if (result is null)
            return $"Código Strong não encontrado ou inválido: `{code}`. Use formatos como `G3056` (Grego) ou `H2617` (Hebraico), ou chame `search_lemma` para localizar o código.";

        var level = ReferenceParser.ParseDetailLevel(detail_level);
        return MarkdownFormatter.FormatLookupStrong(result, level, lsj_offset, lsj_max_chars);
    }

    [McpServerTool(Name = "search_lemma")]
    [Description("Busca lemas bíblicos (Grego do NT e Hebraico/Aramaico do AT) por escrita original (com ou sem acentos gregos ou vogais/niqqud hebraicos), transliteração ASCII ('agape', 'logos', 'chesed', 'dabar') ou glosa em inglês ('love', 'covenant').")]
    public async Task<string> SearchLemmaAsync(
        [Description("Termo de busca: grego ('λόγος'/'λογος'), hebraico ('בְּרֵאשִׁית'/'בראשית'), transliteração ('chesed', 'logos') ou glosa em inglês ('grace', 'covenant').")] string query,
        [Description("Se true (padrão), ativa busca aproximada (fuzzy) via pg_trgm.")] bool fuzzy = true,
        [Description("Máximo de resultados (1 a 50, padrão 15).")] int limit = 15,
        [Description("Filtro opcional de testamento: 'all' (padrão), 'ot' (AT Hebraico/Aramaico) ou 'nt' (NT Grego).")] string testament = "all",
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return "Informe um termo em `query` (grego, hebraico, transliteração ou glosa em inglês).";

        var hits = await _repository.SearchLemmaAsync(query, fuzzy, limit, testament, ct);
        return MarkdownFormatter.FormatSearchLemma(query, fuzzy, testament, hits);
    }

    [McpServerTool(Name = "word_occurrences")]
    [Description("Concordância exata de um código Strong (Gxxxx ou Hxxxx) ou lema grego/hebraico em toda a Bíblia (AT Massorético ou NT Grego), com texto original em contexto (forma em negrito) e morfologia (Robinson ou OSHM) decodificada em português.")]
    public async Task<string> WordOccurrencesAsync(
        [Description("Código Strong ('G3056', 'H2617', 'H1254') ou lema em grego/hebraico com ou sem acentos/vogais ('λόγος', 'ברא', 'חסד').")] string lemma_or_strong,
        [Description("Edição textual (opcional — padrão automático: 'f35' para NT, 'mt' para AT). NT: 'f35', 'tr', 'byz', 'na28', 'sbl', 'all'. AT: 'mt' (Leningrado/Qere), 'ketiv', 'all'.")] string? edition = null,
        [Description("Filtro opcional por livro bíblico em português ou inglês (ex: 'Gn', 'Sl', 'Is', 'Dn', 'Jo', 'Rom', '1Co').")] string? book = null,
        [Description("Quantidade de ocorrências por página (1 a 100, padrão 30).")] int limit = 30,
        [Description("Deslocamento para paginação (padrão 0).")] int offset = 0,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(lemma_or_strong))
            return "Informe um código Strong (`Gxxxx` ou `Hxxxx`) ou lema grego/hebraico em `lemma_or_strong`.";

        try
        {
            var result = await _repository.GetWordOccurrencesAsync(lemma_or_strong, edition, book, limit, offset, ct);
            return MarkdownFormatter.FormatWordOccurrences(result, limit, offset);
        }
        catch (ArgumentException ex)
        {
            return $"Erro de parâmetro: {ex.Message}";
        }
    }

    [McpServerTool(Name = "parse_verse")]
    [Description("Análise palavra por palavra de qualquer versículo ou faixa curta dos 66 livros da Bíblia (ex: 'Gn 1:1-3', 'Sl 23:1', 'Is 53:5', 'Dn 7:13', 'Jo 1:1', '1Jo 5:7-8'). Entrega texto original (TM Hebraico/Aramaico no AT; Família 35/TR no NT), lema, Strong, morfologia (OSHM ou Robinson) decodificada em português e notas de variantes textuais.")]
    public async Task<string> ParseVerseAsync(
        [Description("Referência bíblica em português ou inglês, versículo único ou faixa (até 30 versículos). Ex: 'Gn 1:1-3', 'Sl 23:1', 'Jo 1:1-5', '1Co 13:4'.")] string reference,
        [Description("Edição textual (opcional — padrão automático: 'mt' para AT, 'f35' para NT). AT: 'mt' (WLC/Qere), 'ketiv', 'all'. NT: 'f35', 'tr', 'byz', 'na28', 'sbl'.")] string? edition = null,
        [Description("Se true (padrão), inclui Notas Massoréticas/Qere-Ketiv/variantes no AT ou comparação F35/TR/Byz/NA28 no NT.")] bool include_variants = true,
        CancellationToken ct = default)
    {
        var (parsedRef, error) = ReferenceParser.Parse(reference);
        if (error is not null || parsedRef is null)
            return $"Referência inválida: {error}";

        var resolvedEdition = ReferenceParser.ParseEditionForBook(edition, parsedRef.Book);
        var blocks = await _repository.ParseVerseRangeAsync(parsedRef, resolvedEdition, include_variants, ct);
        return MarkdownFormatter.FormatParsedVerses(parsedRef, resolvedEdition, include_variants, blocks);
    }

    [McpServerTool(Name = "diff_editions")]
    [Description("Compara duas edições textuais em um capítulo ou livro inteiro, listando apenas os versículos onde há divergência (ex: Família 35 vs TR em '1Jo 5' ou '1Jo', F35 vs NA28 em 'Mc 16', ou MT/Qere vs Ketiv em 'Gn 27').")]
    public async Task<string> DiffEditionsAsync(
        [Description("Escopo em PT ou EN: livro inteiro ('1Jo', 'Jud', 'Mt'), capítulo ('1Jo 5', 'Mc 16', 'Gn 27') ou faixa ('Jo 1:1-18').")] string scope,
        [Description("Primeira edição (opcional — padrão: 'f35' no NT, 'mt' no AT). NT: 'f35', 'tr', 'byz', 'na28', 'sbl'. AT: 'mt', 'ketiv'.")] string? edition_a = null,
        [Description("Segunda edição (opcional — padrão: 'tr' no NT, 'ketiv' no AT). NT: 'f35', 'tr', 'byz', 'na28', 'sbl'. AT: 'mt', 'ketiv'.")] string? edition_b = null,
        [Description("Se true (padrão), ignora diferenças puramente ortográficas/acentuação/nu móvel para focar em variantes reais.")] bool ignore_orthography = true,
        [Description("Máximo de versículos divergentes por página (1 a 100, padrão 50).")] int limit = 50,
        [Description("Deslocamento para paginação (padrão 0).")] int offset = 0,
        CancellationToken ct = default)
    {
        var (parsedScope, error) = ReferenceParser.ParseScope(scope);
        if (error is not null || parsedScope is null)
            return $"Escopo inválido: {error}";

        var edA = ReferenceParser.ParseEdition(edition_a, parsedScope.Book.IsOldTestament ? Domain.Models.BibleEdition.Mt : Domain.Models.BibleEdition.F35);
        var edB = ReferenceParser.ParseEdition(edition_b, parsedScope.Book.IsOldTestament ? Domain.Models.BibleEdition.Ketiv : Domain.Models.BibleEdition.Tr);

        if (edA == edB)
            return $"As duas edições informadas são idênticas (`{edA}`). Escolha duas edições diferentes (ex: `f35` e `tr`, ou `f35` e `na28`).";

        var result = await _repository.DiffEditionsAsync(parsedScope, edA, edB, ignore_orthography, limit, offset, ct);
        return MarkdownFormatter.FormatEditionDiff(result, limit, offset);
    }

    [McpServerTool(Name = "search_cooccurrences")]
    [Description("Encontra versículos (ou janelas de ±N versículos no mesmo capítulo) onde 2 ou 3 códigos Strong ou lemas aparecem juntos (ex: 'G5485, G4102' para χάρις + πίστις, ou 'H2617, H0571' para חֶסֶד + אֱמֶת).")]
    public async Task<string> SearchCooccurrencesAsync(
        [Description("2 ou 3 códigos Strong ou lemas separados por vírgula (ex: 'G5485, G4102' ou 'H2617, H0571').")] string strong_codes,
        [Description("Edição textual (opcional — padrão automático: 'f35' no NT, 'mt' no AT).")] string? edition = null,
        [Description("Filtro opcional por livro em PT ou EN (ex: 'Rom', 'Ef', 'Sl', 'Is').")] string? book = null,
        [Description("Janela de proximidade em versículos no mesmo capítulo: 0 (mesmo versículo — padrão) até 3.")] int window_verses = 0,
        [Description("Máximo de passagens por página (1 a 50, padrão 30).")] int limit = 30,
        [Description("Deslocamento para paginação (padrão 0).")] int offset = 0,
        CancellationToken ct = default)
    {
        var terms = (strong_codes ?? string.Empty)
            .Split([',', ';', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        try
        {
            var result = await _repository.SearchCooccurrencesAsync(terms, edition, book, window_verses, limit, offset, ct);
            return MarkdownFormatter.FormatCooccurrences(result, limit, offset);
        }
        catch (ArgumentException ex)
        {
            return $"Erro de parâmetro: {ex.Message}";
        }
    }

    [McpServerTool(Name = "search_morphology")]
    [Description("Busca ocorrências por padrão morfológico no NT (Robinson) ou no AT (OSHM/TEHMC). Aceita códigos parciais ('V-APM', 'V-2AA', 'HVhp', 'Vqw', 'AV') ou descrições em português ('imperativo aoristo passivo', 'hiphil perfeito', 'wayyiqtol', 'peal particípio').")]
    public async Task<string> SearchMorphologyAsync(
        [Description("Código morfológico parcial/wildcard ('V-APM', 'N-GSF', 'HVhp', 'Vqw') ou descrição em PT/EN ('imperativo aoristo passivo', 'hiphil perfeito', 'wayyiqtol').")] string pattern,
        [Description("Filtro opcional por código Strong ou lema (ex: 'H7725', 'G0025', 'שוב').")] string? strong_or_lemma = null,
        [Description("Filtro opcional por livro em PT ou EN (ex: 'Rom', 'Ef', 'Is', 'Dn').")] string? book = null,
        [Description("Edição textual (opcional — padrão automático: 'f35' no NT, 'mt' no AT).")] string? edition = null,
        [Description("Ocorrências por página (1 a 100, padrão 30).")] int limit = 30,
        [Description("Deslocamento para paginação (padrão 0).")] int offset = 0,
        CancellationToken ct = default)
    {
        try
        {
            var result = await _repository.SearchMorphologyAsync(pattern, strong_or_lemma, book, edition, limit, offset, ct);
            return MarkdownFormatter.FormatMorphSearch(result, limit, offset);
        }
        catch (ArgumentException ex)
        {
            return $"Erro de parâmetro: {ex.Message}";
        }
    }

    [McpServerTool(Name = "vocabulary_stats")]
    [Description("Estatísticas lexicais de um livro ou capítulo (AT ou NT): total de palavras, densidade lexical, vocabulário mais frequente (com opção de excluir palavras funcionais) ou hapax legomena (palavras que ocorrem 1 única vez no Testamento ou no livro).")]
    public async Task<string> VocabularyStatsAsync(
        [Description("Escopo em PT ou EN: livro ('1Ti', 'Jud', 'Rom', 'Sl') ou capítulo ('Jo 1', 'Is 53', 'Sl 23').")] string scope,
        [Description("Modo: 'top' (mais frequentes — padrão), 'hapax_testament' (1 única vez em todo o NT ou AT) ou 'hapax_book' (1 única vez neste escopo).")] string mode = "top",
        [Description("Edição textual (opcional — padrão automático: 'f35' no NT, 'mt' no AT).")] string? edition = null,
        [Description("No modo 'top', se true (padrão) exclui artigos, conjunções, preposições e pronomes básicos para destacar o vocabulário teológico.")] bool exclude_function_words = true,
        [Description("Quantidade de termos retornados (1 a 100, padrão 30).")] int limit = 30,
        CancellationToken ct = default)
    {
        var (parsedScope, error) = ReferenceParser.ParseScope(scope);
        if (error is not null || parsedScope is null)
            return $"Escopo inválido: {error}";

        try
        {
            var result = await _repository.GetVocabularyStatsAsync(parsedScope, mode, edition, exclude_function_words, limit, ct);
            return MarkdownFormatter.FormatVocabularyStats(result);
        }
        catch (ArgumentException ex)
        {
            return $"Erro de parâmetro: {ex.Message}";
        }
    }

    [McpServerTool(Name = "get_cross_references")]
    [Description("Retorna referências cruzadas ranqueadas por relevância (OpenBible.info / Treasury of Scripture Knowledge, CC BY 4.0) para um versículo ou faixa (até 5 versos), com filtro opcional de direção (ex: citações/alusões do AT no NT) e exibição do texto original (TM / Família 35).")]
    public async Task<string> GetCrossReferencesAsync(
        [Description("Referência em PT ou EN (ex: 'Gn 1:1', 'Is 53:5', 'Jo 1:1', 'Sl 22:1-2').")] string reference,
        [Description("Pontuação mínima de votos comunitários (padrão 1; use 10+ para conexões principais ou 0 para todas).")] int min_votes = 1,
        [Description("Direção do destino: 'all' (toda a Bíblia — padrão), 'ot_only' (somente AT) ou 'nt_only' (somente NT).")] string direction = "all",
        [Description("Quantidade máxima de referências retornadas (1 a 60, padrão 20).")] int limit = 20,
        [Description("Se true (padrão), inclui o texto original (TM no AT, Família 35 ou edição escolhida no NT) de cada referência cruzada.")] bool include_original_text = true,
        [Description("Edição do NT quando include_original_text=true: 'f35' (padrão), 'tr', 'byz', 'na28', 'sbl'.")] string? edition = null,
        CancellationToken ct = default)
    {
        var (parsedRef, error) = ReferenceParser.Parse(reference);
        if (error is not null || parsedRef is null)
            return $"Referência inválida: {error}";

        if (parsedRef.EndVerse - parsedRef.StartVerse + 1 > 5)
            return "Por favor, informe no máximo 5 versículos por consulta em `get_cross_references`.";

        BibleEdition? ntOverride = string.IsNullOrWhiteSpace(edition) ? null : ReferenceParser.ParseEdition(edition);
        var result = await _repository.GetCrossReferencesAsync(
            parsedRef, min_votes, direction, limit, include_original_text, ntOverride, ct);
        return MarkdownFormatter.FormatCrossReferences(result);
    }

    [McpServerTool(Name = "lookup_entity")]
    [Description("Consulta pessoas, lugares, povos, genealogias e entidades bíblicas no STEPBible TIPNR (CC BY 4.0). Desambigua homônimos (ex: vários 'Tiagos', 'Marias', 'Herodes'), exibe pais/irmãos/cônjuges/filhos, Strongs, formas originais, biografia e referências. Também lista todas as entidades mencionadas em um versículo específico.")]
    public async Task<string> LookupEntityAsync(
        [Description("Nome em português ou inglês ('Moisés', 'Tiago', 'Belém', 'Aaron', 'Herod'), código Strong ('H0175', 'G2424') ou forma hebraica/grega. Opcional se verse_reference for informado.")] string? query = null,
        [Description("Filtro de categoria: 'all' (padrão), 'PERSON', 'PLACE' ou 'OTHER'.")] string category = "all",
        [Description("Opcional: referência de versículo (ex: 'Mt 2:1', 'Gn 14:18') para listar todas as pessoas e lugares citados na passagem.")] string? verse_reference = null,
        [Description("Se true (padrão), inclui lista de referências bíblicas onde a entidade ocorre.")] bool include_references = true,
        [Description("Máximo de referências exibidas por entidade (1 a 60, padrão 25).")] int ref_limit = 25,
        CancellationToken ct = default)
    {
        BibleReference? parsedVerse = null;
        if (!string.IsNullOrWhiteSpace(verse_reference))
        {
            var (vRef, err) = ReferenceParser.Parse(verse_reference);
            if (err is not null || vRef is null)
                return $"Referência inválida em `verse_reference`: {err}";
            parsedVerse = vRef;
        }
        else if (string.IsNullOrWhiteSpace(query))
        {
            return "Informe `query` (nome, Strong ou termo original) ou `verse_reference` (ex: 'Mt 2:1').";
        }

        var result = await _repository.LookupEntityAsync(query, category, parsedVerse, include_references, ref_limit, ct: ct);
        return MarkdownFormatter.FormatEntityLookup(result);
    }

    [McpServerTool(Name = "get_lxx_verse")]
    [Description("Retorna o texto grego da Septuaginta (LXX — Brenton/Vaticanus, Domínio Público) para qualquer passagem do AT (incluindo deuterocanônicos da LXX), com mapeamento automático de versificação TVTMS (ex: Sl 23:1 TM ↔ Sl 22:1 LXX; Jr 31:31 ↔ Jr 38:31), comparação lado a lado com o Texto Massorético e ponte lexical com equivalentes hebraicos do Abbott-Smith.")]
    public async Task<string> GetLxxVerseAsync(
        [Description("Referência do AT (ou livro deuterocanônico da LXX) em PT ou EN (ex: 'Is 7:14', 'Sl 23:1-3', 'Jr 31:31', 'Sabedoria 2:12').")] string reference,
        [Description("Se true (padrão), exibe o Texto Massorético (Hebraico) lado a lado para livros protocanônicos.")] bool compare_mt = true,
        [Description("Se true (padrão), inclui ponte lexical determinística das palavras gregas da LXX para Strong + equivalentes hebraicos LXX do Abbott-Smith.")] bool include_lexicon_links = true,
        CancellationToken ct = default)
    {
        var (parsedRef, error) = ReferenceParser.Parse(reference);
        if (error is not null || parsedRef is null)
            return $"Referência inválida: {error}";

        if (!parsedRef.Book.IsOldTestament)
            return $"A Septuaginta (LXX) cobre o Antigo Testamento e livros deuterocanônicos do Segundo Templo; '{parsedRef.Book.NamePt}' pertence ao Novo Testamento (use `parse_verse`).";

        var result = await _repository.GetLxxVerseAsync(parsedRef, compare_mt, include_lexicon_links, ct);
        return MarkdownFormatter.FormatLxxComparison(result);
    }

    [McpServerTool(Name = "search_lxx")]
    [Description("Busca palavras ou expressões gregas (com ou sem acentos/diacríticos) na Septuaginta Grega (LXX — Brenton, Domínio Público), exibindo destaque em negrito e referência paralela no Texto Massorético quando a versificação diverge.")]
    public async Task<string> SearchLxxAsync(
        [Description("Palavra ou expressão em grego (ex: 'παρθενος', 'διαθηκην καινην', 'εκκλησια', 'ελεος').")] string query,
        [Description("Filtro opcional por livro em PT ou EN (ex: 'Is', 'Sl', 'Gn', 'Sabedoria').")] string? book = null,
        [Description("Se false (padrão), busca apenas nos 39 livros protocanônicos do AT. Defina true para incluir os 16 livros deuterocanônicos/apócrifos da LXX.")] bool include_deuterocanonical = false,
        [Description("Resultados por página (1 a 60, padrão 25).")] int limit = 25,
        [Description("Deslocamento para paginação (padrão 0).")] int offset = 0,
        CancellationToken ct = default)
    {
        BibleBook? bookFilter = null;
        if (!string.IsNullOrWhiteSpace(book))
        {
            bookFilter = BibleBookCatalog.FindByAlias(book);
            if (bookFilter is null)
                return $"Livro não reconhecido: '{book}'.";
            if (!bookFilter.IsOldTestament)
                return $"'{bookFilter.NamePt}' pertence ao Novo Testamento; `search_lxx` busca na Septuaginta (AT / Deuterocanônicos).";
        }

        var result = await _repository.SearchLxxAsync(query, bookFilter, include_deuterocanonical, limit, offset, ct);
        return MarkdownFormatter.FormatLxxSearch(result, limit, offset);
    }

    [McpServerTool(Name = "get_study_template")]
    [Description("Retorna um roteiro exegético passo a passo adaptado ao alvo (ideal para Gemini Web e clientes que usam apenas Tools). Workflows: 'list', 'exegese_pericope', 'estudo_palavra', 'aparato_critico', 'panorama_entidade', 'preparo_expositivo'.")]
    public string GetStudyTemplate(
        [Description("Nome do roteiro: 'list' (lista opções), 'exegese_pericope', 'estudo_palavra', 'aparato_critico', 'panorama_entidade' ou 'preparo_expositivo'.")] string workflow = "list",
        [Description("Alvo do estudo: referência ('Is 7:14', 'Rm 8:28-30'), escopo ('1Jo 5'), Strong/termo ('H2617', 'G3056', 'αγαπη') ou entidade ('Tiago', 'Belém').")] string? target = null,
        [Description("Edição textual opcional ('f35', 'tr', 'na28', 'mt', 'ketiv').")] string? edition = null,
        [Description("Segunda edição opcional (usada no workflow 'aparato_critico', ex: 'tr', 'na28', 'ketiv').")] string? edition_b = null)
        => StudyTemplates.Build(workflow, target, edition, edition_b);
}
