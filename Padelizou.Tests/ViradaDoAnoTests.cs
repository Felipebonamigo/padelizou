using System.Text.RegularExpressions;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — o que muda sozinho à meia-noite de 31/12.
//
// A retrospectiva abria sempre no ano corrente: em 01/01 o selo de TODO perfil viraria
// "Retrospectiva 2027" e abriria "ano ainda não tem história pra contar" — bem na semana em que
// as pessoas compartilham o ano que passou. E o link do selo não levava o ano: o que foi colado
// num grupo em dezembro mostraria outra coisa em janeiro.
public class ViradaDoAnoTests
{
    [Theory]
    [InlineData("2027-01-01", 2026)]
    [InlineData("2027-01-31", 2026)]
    [InlineData("2027-02-01", 2027)]
    [InlineData("2026-12-31", 2026)]
    public void Em_janeiro_a_retrospectiva_abre_no_ano_que_passou(string hoje, int esperado) =>
        Assert.Equal(esperado, RetrospectivaDoAno.AnoPadrao(DateTime.Parse(hoje, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void O_selo_do_perfil_mostra_e_leva_o_mesmo_ano()
    {
        var perfil = CssDoSite.View("Jogadores", "Perfil.cshtml");
        int i = perfil.IndexOf("asp-action=\"Ano\"", StringComparison.Ordinal);
        var selo = perfil[i..perfil.IndexOf("</a>", i, StringComparison.Ordinal)];

        Assert.Contains("asp-route-ano=\"@anoDaRetrospectiva\"", selo);
        Assert.Contains("Retrospectiva @anoDaRetrospectiva", selo);
        Assert.Contains("anoDaRetrospectiva = Padelizou.Services.RetrospectivaDoAno.AnoPadrao(DateTime.Now)", perfil);
    }

    // Fevereiro em diante, quem ainda não jogou no ano novo encontra o caminho pro anterior.
    [Fact]
    public void Ano_sem_jogos_oferece_o_anterior()
    {
        var tela = CssDoSite.View("Cartoes", "Ano.cshtml");
        var vazio = tela[tela.IndexOf("@if (!Model.TemCard)", StringComparison.Ordinal)..tela.IndexOf("ainda não tem história", StringComparison.Ordinal)]
            + tela[tela.IndexOf("ainda não tem história", StringComparison.Ordinal)..tela.IndexOf("else\n    {\n        <div class=\"card border-0 shadow-sm rounded-4 mb-3\">", StringComparison.Ordinal)];
        Assert.Contains("asp-route-ano=\"@(Model.Ano - 1)\"", vazio);
    }

    [Fact]
    public void O_rodape_nao_tem_ano_fixo() =>
        Assert.DoesNotMatch(@"&copy;\s*20\d\d", CssDoSite.View("Shared", "_Layout.cshtml"));

    // ── Os miúdos da virada ──────────────────────────────────────────────────────────────────

    // O mês e o ano do "Ranking do Mês" são dois campos do mesmo formulário: em janeiro, escolher
    // dezembro mandava 12 + o ano novo, um mês que ainda não existe, e a tela dizia "nenhum jogo".
    [Theory]
    [InlineData(12, 2027, "2027-01-05", 12, 2026)]
    [InlineData(1, 2027, "2027-01-05", 1, 2027)]
    [InlineData(null, null, "2027-01-05", 1, 2027)]
    [InlineData(3, 2026, "2027-01-05", 3, 2026)]
    [InlineData(13, 2026, "2027-01-05", 1, 2026)]   // mês inventado no endereço caía em erro 500
    public void Mes_que_ainda_nao_chegou_e_o_do_ano_passado(int? mes, int? ano, string hoje, int mesEsperado, int anoEsperado) =>
        Assert.Equal((mesEsperado, anoEsperado), padelizou.Controllers.GruposController.MesDoRanking(mes, ano, DateTime.Parse(hoje, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("NATA Open 2026", 2026, 2027, "NATA Open 2027")]
    [InlineData("Copa 2026 do Clube", 2026, 2027, "Copa 2027 do Clube")]
    [InlineData("Copa do Clube", 2026, 2027, "Copa do Clube")]
    [InlineData("Torneio dos 2026 pontos", 2025, 2027, "Torneio dos 2026 pontos")]   // não é o ano dela
    [InlineData("NATA Open 2026", 2026, 2026, "NATA Open 2026")]
    public void A_edicao_nova_nao_leva_o_ano_velho_no_nome(string nome, int anoDaOriginal, int anoAtual, string esperado) =>
        Assert.Equal(esperado, DuplicacaoDeTorneio.ComOAnoNovo(nome, new DateTime(anoDaOriginal, 6, 1), new DateTime(anoAtual, 1, 10)));

    // Digitar a data na mão em janeiro com o ano que passou criava um torneio um ano atrasado, sem
    // aviso nenhum. O próprio navegador recusa; o mês de folga é pra registrar o que já aconteceu.
    [Fact]
    public void A_data_de_inicio_do_torneio_novo_nao_aceita_o_ano_passado()
    {
        var tela = CssDoSite.View("Torneios", "Create.cshtml");
        var campo = Regex.Match(tela, @"<input[^>]*id=""dataInicio""[^>]*>").Value;
        Assert.Contains("min=\"@DateTime.Today.AddMonths(-1).ToString(\"yyyy-MM-dd\")\"", campo);
    }

    // `toISOString` é a data em Londres: das 21h à meia-noite ela já é a de amanhã.
    [Fact]
    public void Nenhuma_tela_usa_a_data_de_Londres()
    {
        var js = Directory.EnumerateFiles(Path.Combine(CssDoSite.PastaWeb, "wwwroot", "js"), "*.js").Concat(CssDoSite.TodasAsViews());
        Assert.Empty(js.Where(f => Regex.IsMatch(File.ReadAllText(f), @"toISOString\(\)\s*\.\s*(slice|split|substring|substr)"))
            .Select(Path.GetFileName));
    }

    // A arte vai pro story e pro grupo, e continua lá em janeiro: "este ano" muda de sentido.
    [Theory]
    [InlineData("ano", "2026")]
    [InlineData("mes", "Dezembro de 2026")]
    [InlineData("sempre", "Todas as épocas")]
    public void A_arte_do_ranking_escreve_o_periodo(string periodo, string esperado) =>
        Assert.Equal(esperado, RankingParaCard.PeriodoPorExtenso(periodo, new DateTime(2026, 12, 25)));
}
