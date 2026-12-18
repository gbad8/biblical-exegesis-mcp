using System.Text;
using BiblicalExegesisMcp.Domain.Normalization;
using BiblicalExegesisMcp.Domain.References;

namespace BiblicalExegesisMcp.Domain.Prompts;

/// <summary>
/// Deterministic, zero-hallucination exegetical workflow templates shared between
/// native MCP Prompts ([McpServerPrompt]) and the companion get_study_template tool
/// (for clients such as Gemini Web that currently only surface MCP tools).
/// </summary>
public static class StudyTemplates
{
    public static readonly IReadOnlyList<string> SupportedWorkflows =
    [
        "exegese_pericope",
        "estudo_palavra",
        "aparato_critico",
        "panorama_entidade",
        "preparo_expositivo"
    ];

    public static string Build(string? workflow, string? target = null, string? edition = null, string? editionB = null)
    {
        var key = NormalizeWorkflowKey(workflow);
        return key switch
        {
            "list" or "" => BuildList(),
            "exegese_pericope" => BuildExegesePericope(target, edition),
            "estudo_palavra" => BuildEstudoPalavra(target, edition),
            "aparato_critico" => BuildAparatoCritico(target, edition, editionB),
            "panorama_entidade" => BuildPanoramaEntidade(target),
            "preparo_expositivo" => BuildPreparoExpositivo(target, edition),
            _ => BuildUnknown(workflow!)
        };
    }

    public static string BuildList()
    {
        return """
            # Roteiros Exegéticos Disponíveis (Biblical Exegesis MCP)

            Use qualquer um dos roteiros abaixo informando `workflow` e `target` em `get_study_template` (ou invocando diretamente como MCP Prompt em clientes compatíveis):

            | `workflow` | Finalidade | Exemplo de `target` |
            | :--- | :--- | :--- |
            | **`exegese_pericope`** | Exegese histórico-gramatical completa (AT com TM+LXX+BDB ou NT com F35+variantes+Abbott-Smith/LSJ). | `"Is 7:14"`, `"Sl 23:1-3"`, `"Jo 1:1-5"`, `"Rm 8:28-30"` |
            | **`estudo_palavra`** | Estudo lexical aprofundado e ponte intertestamentária (Strong, BDB/Abbott-Smith/LSJ, LXX e ocorrências). | `"H2617"`, `"G3056"`, `"αγαπη"`, `"חסד"`, `"grace"` |
            | **`aparato_critico`** | Crítica textual comparando tradições (`f35`×`tr`, `f35`×`na28` no NT; `mt`×`ketiv` no AT). | `"1Jo 5"`, `"Mt 1"`, `"Mc 16"`, `"Gn 27"` |
            | **`panorama_entidade`** | Dossiê completo de pessoa, lugar ou povo com desambiguação de homônimos, genealogia e passagens (TIPNR). | `"Tiago"`, `"H0175"`, `"Belém"`, `"Herodes"` |
            | **`preparo_expositivo`** | Estrutura expositiva fiel ao texto original, vocabulário-chave, conexões canônicas e contexto histórico. | `"Ef 2:1-10"`, `"Sl 22:1-18"`, `"Fp 2:5-11"` |
            """;
    }

    public static string BuildExegesePericope(string? target, string? edition = null)
    {
        var cleanTarget = string.IsNullOrWhiteSpace(target) ? "<informe a passagem, ex: Jo 1:1-5 ou Is 7:14>" : target.Trim();
        var (parsedRef, _) = ReferenceParser.Parse(cleanTarget);
        bool isOt = parsedRef?.Book.IsOldTestament ?? false;
        bool isDeutero = parsedRef?.Book.IsDeuterocanonical ?? false;

        var defaultEd = !string.IsNullOrWhiteSpace(edition)
            ? edition.Trim().ToLowerInvariant()
            : (isOt ? "mt" : "f35");

        var sb = new StringBuilder(1600);
        sb.AppendLine($"# Roteiro de Exegese Histórico-Gramatical — {cleanTarget}");
        sb.AppendLine();
        sb.AppendLine("## Regras de Rigor (Zero Alucinação)");
        sb.AppendLine("- Execute as ferramentas abaixo **em ordem** antes de redigir a análise.");
        sb.AppendLine("- Baseie **todas** as formas originais, códigos Strong, análises morfológicas, definições lexicais e referências cruzadas **exclusivamente** nos dados retornados pelas ferramentas.");
        sb.AppendLine("- Se algum token da Família 35 estiver marcado como `unambiguous_lemma_only` ou sem morfologia inferida, preserve essa transparência sem inventar parsing.");
        sb.AppendLine();
        sb.AppendLine("## Passos Obrigatórios");

        if (isDeutero)
        {
            sb.AppendLine($"1. **Texto Grego da Septuaginta (LXX):** chame `get_lxx_verse(reference=\"{cleanTarget}\", compare_mt=false, include_lexicon_links=true)`.");
            sb.AppendLine($"2. **Léxicos Gregos:** chame `lookup_strong(code=..., detail_level=\"full\")` para os 2–3 termos teológicos centrais retornados na ponte lexical (Abbott-Smith + LSJ).");
            sb.AppendLine($"3. **Concordância na LXX:** chame `search_lxx` para verificar o uso dos termos centrais na Septuaginta.");
        }
        else if (isOt)
        {
            sb.AppendLine($"1. **Análise Morfológica Massorética (AT):** chame `parse_verse(reference=\"{cleanTarget}\", edition=\"{defaultEd}\", include_variants=true)` para obter o Texto Massorético, segmentação, morfologia OSHM/TEHMC, versificação BHS e notas Qere/Ketiv.");
            sb.AppendLine($"2. **Paralelo com a Septuaginta (TM × LXX):** chame `get_lxx_verse(reference=\"{cleanTarget}\", compare_mt=true, include_lexicon_links=true)` para comparar o Hebraico/Aramaico com a LXX Grega (com ajuste automático TVTMS) e ver equivalentes do Abbott-Smith.");
            sb.AppendLine($"3. **Pessoas e Lugares (TIPNR):** chame `lookup_entity(verse_reference=\"{cleanTarget}\")` para identificar entidades, genealogias e locais citados.");
            sb.AppendLine($"4. **Intertextualidade (Citações no NT e Paralelos no AT):** chame `get_cross_references(reference=\"{cleanTarget}\", direction=\"nt_only\", limit=10)` e, se relevante, `get_cross_references(reference=\"{cleanTarget}\", direction=\"ot_only\", limit=8)`.");
            sb.AppendLine($"5. **Estudo Lexical Aprofundado (BDB + Strong):** chame `lookup_strong(code=..., detail_level=\"full\")` para os 2–3 códigos Strong (`Hxxxx`) teologicamente decisivos identificados no passo 1.");
        }
        else
        {
            sb.AppendLine($"1. **Análise Morfológica Grega (NT):** chame `parse_verse(reference=\"{cleanTarget}\", edition=\"{defaultEd}\", include_variants=true)` para obter o texto na edição `{defaultEd}`, parsing de Robinson e o quadro de variantes (`F35` / `TR` / `Byz` / `NA28`).");
            sb.AppendLine($"2. **Crítica Textual (se houver divergência no passo 1):** chame `diff_editions(scope=\"{cleanTarget}\", edition_a=\"f35\", edition_b=\"tr\")` e/ou `edition_b=\"na28\"` para destacar precisamente cada variante.");
            sb.AppendLine($"3. **Pessoas e Lugares (TIPNR):** chame `lookup_entity(verse_reference=\"{cleanTarget}\")` para identificar personagens e locais (desambiguando homônimos).");
            sb.AppendLine($"4. **Raízes no Antigo Testamento e Paralelos:** chame `get_cross_references(reference=\"{cleanTarget}\", direction=\"ot_only\", limit=10)` (se houver citação do AT, confira também `get_lxx_verse` na passagem citada!).");
            sb.AppendLine($"5. **Estudo Lexical Aprofundado (Abbott-Smith + LSJ):** chame `lookup_strong(code=..., detail_level=\"full\")` para os 2–3 códigos Strong (`Gxxxx`) teologicamente centrais do passo 1 (incluindo equivalentes hebraicos da LXX no Abbott-Smith).");
        }

        sb.AppendLine();
        sb.AppendLine("## Estrutura Obrigatória da Resposta Final");
        sb.AppendLine("- **I. Texto Original e Tradução Literal Comentada** " + (isOt ? "(TM + paralelo LXX)" : "(Família 35 / edição escolhida + notas textuais)"));
        sb.AppendLine("- **II. Análise Morfológica e Sintática** (destacando tempos/modos/binyanim e estrutura das orações)");
        sb.AppendLine("- **III. Estudo Lexical dos Termos-Chave** (Strong, " + (isOt ? "BDB, raiz semítica e ponte LXX" : "TBESG, Abbott-Smith, sinônimos, LXX e LSJ") + ")");
        sb.AppendLine("- **IV. Contexto Histórico e Entidades** (TIPNR — somente se houver entidades relevantes)");
        sb.AppendLine("- **V. Intertextualidade Canônica** (conexões AT ↔ NT comprovadas via `get_cross_references`)");
        sb.AppendLine("- **VI. Síntese Exegética e Teológica**");

        return sb.ToString();
    }

    public static string BuildEstudoPalavra(string? target, string? edition = null)
    {
        var cleanTarget = string.IsNullOrWhiteSpace(target) ? "<informe Strong, lema ou palavra, ex: H2617, G3056, αγαπη>" : target.Trim();
        var parsedStrong = StrongCodeNormalizer.TryNormalize(cleanTarget);
        bool isHebrew = parsedStrong?.StrongCode.StartsWith('H') == true || HebrewNormalizer.ContainsHebrew(cleanTarget);
        bool isGreek = parsedStrong?.StrongCode.StartsWith('G') == true || GreekNormalizer.ContainsGreek(cleanTarget);

        var sb = new StringBuilder(1400);
        sb.AppendLine($"# Roteiro de Estudo Lexical Intertestamentário — {cleanTarget}");
        sb.AppendLine();
        sb.AppendLine("## Passos Obrigatórios (Zero Alucinação)");

        int step = 1;
        if (parsedStrong is null)
        {
            sb.AppendLine($"{step++}. **Descoberta do Lema e Strong:** chame `search_lemma(query=\"{cleanTarget}\", fuzzy=true, limit=15)` para identificar o código Strong exato (AT e/ou NT).");
            sb.AppendLine($"{step++}. **Verbete Lexical Integral:** chame `lookup_strong(code=<código encontrado>, detail_level=\"full\")` para obter BDB (se `Hxxxx`) ou TBESG + Abbott-Smith + LSJ (se `Gxxxx`).");
        }
        else
        {
            sb.AppendLine($"{step++}. **Verbete Lexical Integral:** chame `lookup_strong(code=\"{parsedStrong.StrongCode}\", detail_level=\"full\")` para obter todas as acepções, etimologia/raiz, sinônimos e equivalentes LXX.");
        }

        var occEd = string.IsNullOrWhiteSpace(edition) ? (isHebrew ? "mt" : "f35") : edition.Trim().ToLowerInvariant();
        sb.AppendLine($"{step++}. **Distribuição e Concordância:** chame `word_occurrences(lemma_or_strong=\"{cleanTarget}\", edition=\"{occEd}\", limit=25)` para ver o total de ocorrências, distribuição por livro e morfologia em contexto.");

        if (isGreek)
        {
            sb.AppendLine($"{step++}. **Ponte com a Septuaginta (LXX):** verifique os equivalentes hebraicos retornados no **Abbott-Smith** (passo anterior), chame `search_lxx(query=<lema grego>, limit=15)` e consulte `lookup_strong` no principal Strong hebraico correspondente (`Hxxxx`) para traçar a continuidade AT → LXX → NT.");
        }
        else if (isHebrew)
        {
            sb.AppendLine($"{step++}. **Ponte com a Septuaginta (LXX) e o NT:** escolha 2–3 passagens centrais retornadas na concordância e chame `get_lxx_verse(reference=..., compare_mt=true, include_lexicon_links=true)` para identificar quais termos gregos (`Gxxxx`) a LXX usou para traduzir esta raiz e conecte-os ao uso no NT.");
        }
        else
        {
            sb.AppendLine($"{step++}. **Ponte Intertestamentária (AT ↔ LXX ↔ NT):** compare os equivalentes hebraicos/gregos via `get_lxx_verse` ou `search_lxx` conforme o testamento do termo escolhido.");
        }

        sb.AppendLine($"{step}. **Colocações Teológicas (Opcional):** se o termo forma pares clássicos (ex.: `χάρις` + `πίστις`, `חֶסֶד` + `אֶמֶת`), chame `search_cooccurrences` para mapear sua associação semântica.");
        sb.AppendLine();
        sb.AppendLine("## Estrutura Obrigatória da Resposta Final");
        sb.AppendLine("- **I. Identificação Lexical** (Lema, Strong, transliteração, raiz/etimologia, contagem total de ocorrências)");
        sb.AppendLine("- **II. Leque Semântico (Acepções)** (organizado com base estrita no BDB / Abbott-Smith / LSJ)");
        sb.AppendLine("- **III. Padrões Morfológicos e Distribuição Canônica** (livros onde concentra-se, binyanim/tempos predominantes)");
        sb.AppendLine("- **IV. Ponte AT ↔ LXX ↔ NT** (como a Septuaginta e o Novo Testamento se conectam ao termo)");
        sb.AppendLine("- **V. Passagens-Chave Comentadas** (citando texto original verificado)");

        return sb.ToString();
    }

    public static string BuildAparatoCritico(string? target, string? editionA = null, string? editionB = null)
    {
        var cleanTarget = string.IsNullOrWhiteSpace(target) ? "<informe livro, capítulo ou faixa, ex: 1Jo 5, Mt 1, Gn 27>" : target.Trim();
        var (scope, _) = ReferenceParser.ParseScope(cleanTarget);
        bool isOt = scope?.Book.IsOldTestament ?? false;

        var edA = !string.IsNullOrWhiteSpace(editionA) ? editionA.Trim().ToLowerInvariant() : (isOt ? "mt" : "f35");
        var edB = !string.IsNullOrWhiteSpace(editionB) ? editionB.Trim().ToLowerInvariant() : (isOt ? "ketiv" : "tr");

        var sb = new StringBuilder(1200);
        sb.AppendLine($"# Roteiro de Crítica Textual e Aparato Comparativo — {cleanTarget}");
        sb.AppendLine();
        sb.AppendLine("## Passos Obrigatórios (Zero Alucinação)");
        sb.AppendLine($"1. **Comparação Sistemática:** chame `diff_editions(scope=\"{cleanTarget}\", edition_a=\"{edA}\", edition_b=\"{edB}\", ignore_orthography=true, limit=50)` para listar apenas os versículos com divergências textuais reais.");

        if (!isOt && edB == "tr")
        {
            sb.AppendLine($"2. **Contraste com Texto Crítico (Opcional):** chame também `diff_editions(scope=\"{cleanTarget}\", edition_a=\"f35\", edition_b=\"na28\", ignore_orthography=true, limit=50)` para distinguir onde a Família 35 concorda com o TR contra o NA28 e onde diverge de ambos.");
        }
        else if (isOt)
        {
            sb.AppendLine($"2. **Testemunho da Septuaginta:** para os versículos onde Qere (`mt`) e Consonantal (`ketiv`) diferem, chame `get_lxx_verse(reference=..., compare_mt=true)` para verificar qual leitura a LXX reflete.");
        }

        sb.AppendLine($"3. **Análise Morfológica das Variantes Principais:** nos versículos com divergência semanticamente relevante, chame `parse_verse(reference=..., edition=\"{edA}\")` e `parse_verse(reference=..., edition=\"{edB}\")` para comparar lema, Strong e morfologia.");
        sb.AppendLine();
        sb.AppendLine("## Estrutura Obrigatória da Resposta Final");
        sb.AppendLine($"- **I. Resumo Estatístico** (versículos analisados vs. versículos divergentes entre `{edA.ToUpperInvariant()}` e `{edB.ToUpperInvariant()}`)");
        sb.AppendLine("- **II. Tabela de Variantes Relevantes** (Referência | Leitura A | Leitura B | Natureza: adição/omissão/substituição/ordem | Impacto na tradução)");
        sb.AppendLine("- **III. Análise Exegética dos Casos Mais Importantes** (sem especular leituras não retornadas pelo banco)");

        return sb.ToString();
    }

    public static string BuildPanoramaEntidade(string? target)
    {
        var cleanTarget = string.IsNullOrWhiteSpace(target) ? "<informe pessoa, lugar ou Strong, ex: Tiago, Belém, H0175>" : target.Trim();

        return $"""
            # Roteiro de Dossiê Bíblico de Pessoa ou Lugar (TIPNR) — {cleanTarget}

            ## Passos Obrigatórios (Zero Alucinação)
            1. **Desambiguação e Genealogia/Geografia:** chame `lookup_entity(query="{cleanTarget}", include_references=true, ref_limit=40)` para listar todos os homônimos, Strongs (`Hxxxx`/`Gxxxx`), formas hebraicas/gregas, laços familiares ou localização geográfica e nota enciclopédica do TIPNR.
            2. **Etimologia do Nome:** chame `lookup_strong` no código Strong unificado (`uStrong`) retornado pelo TIPNR para trazer o significado etimológico (BDB ou Strong/Abbott-Smith).
            3. **Passagens Originais Marcantes:** selecione 2–3 referências-chave retornadas no passo 1 (ex.: primeira menção e evento central) e chame `parse_verse` (ou `get_lxx_verse` se AT) para fundamentar no texto original.

            ## Estrutura Obrigatória da Resposta Final
            - **I. Desambiguação de Homônimos** (se houver mais de um indivíduo/local com o mesmo nome, diferencie claramente cada um antes de aprofundar)
            - **II. Identificação Lexical e Etimologia** (formas hebraicas/gregas, Strongs e significado do nome)
            - **III. Genealogia / Contexto Geográfico** (pais, irmãos, cônjuges, filhos ou região/mapa)
            - **IV. Linha do Tempo e Passagens-Chave** (com referências verificadas pelo TIPNR)
            """;
    }

    public static string BuildPreparoExpositivo(string? target, string? edition = null)
    {
        var cleanTarget = string.IsNullOrWhiteSpace(target) ? "<informe a perícope, ex: Ef 2:1-10 ou Sl 23:1-6>" : target.Trim();
        var (parsedRef, _) = ReferenceParser.Parse(cleanTarget);
        bool isOt = parsedRef?.Book.IsOldTestament ?? false;
        var chapterScope = parsedRef is not null ? $"{parsedRef.Book.OsisCode} {parsedRef.Chapter}" : cleanTarget;
        var defaultEd = !string.IsNullOrWhiteSpace(edition) ? edition.Trim().ToLowerInvariant() : (isOt ? "mt" : "f35");

        return $"""
            # Roteiro de Preparo Expositivo Fiel ao Texto Original — {cleanTarget}

            ## Passos Obrigatórios (Zero Alucinação)
            1. **Texto Original e Estrutura Gramatical:** chame `parse_verse(reference="{cleanTarget}", edition="{defaultEd}", include_variants=true)` para identificar verbos principais, conectivos lógicos (`γάρ`, `οὖν`, `ἵνα`, `כִּי`, `לָכֵן`) e estrutura da perícope.
            2. **Vocabulário Dominante e *Hapax*:** chame `vocabulary_stats(scope="{chapterScope}", mode="top", exclude_function_words=true, limit=15)` para identificar as palavras repetidas que revelam a ênfase do autor.
            3. **Estudo dos 2–3 Termos Centrais:** chame `lookup_strong(code=..., detail_level="standard")` nos termos teológicos de maior peso da passagem.
            4. **Conexões Bíblicas:** chame `get_cross_references(reference="{cleanTarget}", min_votes=5, limit=12)` para fundamentar ilustrações e paralelos bíblicos reais.
            5. **Contexto Histórico / Personagens:** chame `lookup_entity(verse_reference="{cleanTarget}")` se houver nomes próprios ou locais relevantes.

            ## Estrutura Obrigatória da Resposta Final
            - **I. Ideia Central do Texto (Proposição Exegética)** derivada diretamente da sintaxe original
            - **II. Estrutura Literária e Fluxo Argumentativo** (baseado nos conectivos e verbos principais do passo 1)
            - **III. Palavras-Chave Explicadas com Clareza** (fiel aos léxicos, traduzido em linguagem acessível)
            - **IV. Esboço Expositivo em Tópicos** (ancorado versículo por versículo + referências cruzadas verificadas)
            - **V. Aplicações Práticas e Teológicas Fiéis ao Texto**
            """;
    }

    private static string BuildUnknown(string workflow)
    {
        return $"Roteiro desconhecido: `{workflow}`. Valores aceitos: `list`, `exegese_pericope`, `estudo_palavra`, `aparato_critico`, `panorama_entidade`, `preparo_expositivo`.\n\n" + BuildList();
    }

    private static string NormalizeWorkflowKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "list";

        var norm = GreekNormalizer.NormalizeLatin(raw).Replace(" ", "_");
        return norm switch
        {
            "list" or "listar" or "ajuda" or "help" => "list",
            "exegese" or "exegese_pericope" or "pericope" or "exegesis" => "exegese_pericope",
            "estudo_palavra" or "palavra" or "word_study" or "lexico" => "estudo_palavra",
            "aparato_critico" or "critica_textual" or "textual_criticism" or "variantes" => "aparato_critico",
            "panorama_entidade" or "entidade" or "personagem" or "lugar" or "entity" => "panorama_entidade",
            "preparo_expositivo" or "sermao" or "sermao_expositivo" or "expositivo" or "homiletica" => "preparo_expositivo",
            _ => norm
        };
    }
}
