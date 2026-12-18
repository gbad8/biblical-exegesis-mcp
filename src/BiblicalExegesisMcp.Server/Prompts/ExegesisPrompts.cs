using System.ComponentModel;
using BiblicalExegesisMcp.Domain.Prompts;
using ModelContextProtocol.Server;

namespace BiblicalExegesisMcp.Server.Prompts;

[McpServerPromptType]
public static class ExegesisPrompts
{
    [McpServerPrompt(Name = "exegese_pericope")]
    [Description("Roteiro acadêmico de exegese histórico-gramatical (AT Massorético+LXX+BDB ou NT Família 35+variantes+Abbott-Smith/LSJ).")]
    public static string ExegesePericope(
        [Description("Passagem bíblica em PT ou EN (ex: 'Is 7:14', 'Sl 23:1-3', 'Jo 1:1-5', 'Rm 8:28-30').")] string reference,
        [Description("Edição textual opcional ('f35', 'tr', 'na28', 'mt', 'ketiv').")] string? edition = null)
        => StudyTemplates.BuildExegesePericope(reference, edition);

    [McpServerPrompt(Name = "estudo_palavra")]
    [Description("Roteiro de estudo lexical intertestamentário (Strong, BDB/Abbott-Smith/LSJ, distribuição canônica e ponte AT ↔ LXX ↔ NT).")]
    public static string EstudoPalavra(
        [Description("Código Strong ('H2617', 'G3056'), lema hebraico/grego ou termo em inglês.")] string query_or_strong,
        [Description("Edição opcional para concordância ('f35', 'tr', 'mt').")] string? edition = null)
        => StudyTemplates.BuildEstudoPalavra(query_or_strong, edition);

    [McpServerPrompt(Name = "aparato_critico")]
    [Description("Roteiro de crítica textual comparando tradições do NT (F35 vs TR vs NA28) ou Qere vs Ketiv + LXX no AT.")]
    public static string AparatoCritico(
        [Description("Livro, capítulo ou faixa em PT/EN (ex: '1Jo 5', 'Mt 1', 'Gn 27').")] string scope,
        [Description("Primeira edição (padrão automático: 'f35' no NT, 'mt' no AT).")] string? edition_a = null,
        [Description("Segunda edição (padrão automático: 'tr' no NT, 'ketiv' no AT).")] string? edition_b = null)
        => StudyTemplates.BuildAparatoCritico(scope, edition_a, edition_b);

    [McpServerPrompt(Name = "panorama_entidade")]
    [Description("Roteiro de dossiê completo de personagem ou local bíblico com desambiguação de homônimos, genealogia e referências (TIPNR).")]
    public static string PanoramaEntidade(
        [Description("Nome em PT/EN ('Tiago', 'Belém', 'Moisés'), código Strong ('H0175') ou forma original.")] string name_or_strong)
        => StudyTemplates.BuildPanoramaEntidade(name_or_strong);

    [McpServerPrompt(Name = "preparo_expositivo")]
    [Description("Roteiro para esboço expositivo fiel ao texto original, com análise de vocabulário dominante, sintaxe e referências cruzadas.")]
    public static string PreparoExpositivo(
        [Description("Passagem bíblica em PT ou EN (ex: 'Ef 2:1-10', 'Sl 23:1-6', 'Fp 2:5-11').")] string reference,
        [Description("Edição textual opcional ('f35', 'tr', 'mt').")] string? edition = null)
        => StudyTemplates.BuildPreparoExpositivo(reference, edition);
}
