using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// "TEM ALGO ESTRANHO NESSA CONTAGEM DE QUADRAS" (01/12/2026). 🗣️ Felipe, com o Planejamento do 3ª
// Etapa EPT: 2 quadras abertas de sex 04/12 18:00 a dom 06/12 19:40, jogos de 50 min, sexta abre
// 18h, os demais 8h, último jogo 23h; 86 jogos.
//   - cada quadra dizia "Rende 60 jogos" — a janela contada como contínua, noite inclusive
//     (2.900 min ÷ 50 + 1). No expediente são 41: 7 na sexta, 19 no sábado e 15 no domingo;
//   - o resumo dizia "Faltam 4 jogos" e, logo ao lado, "2 quadras — 0 a mais": a conta das
//     quadras supunha as duas abertas até 23h de domingo.
public class ContagemDeQuadrasDoPlanejamentoTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4);
    private static readonly DateTime Domingo = new(2026, 12, 6);

    private static Quadra Arena(string nome) => new()
    {
        Nome = nome, DisponivelDe = Sexta.AddHours(18), DisponivelAte = Domingo.AddHours(19).AddMinutes(40),
    };

    private static PlanejamentoDeQuadras.Plano Plano(int jogos) => PlanejamentoDeQuadras.Montar(
        inicio: Sexta.AddHours(18), aberturaDiasSeguintes: new TimeSpan(8, 0, 0), limitePadrao: new TimeSpan(23, 0, 0),
        quadras: new[] { Arena("Arena Nclass"), Arena("Arena Loja 7") }, duracaoMinutos: 50, totalDeJogos: jogos, ate: Domingo);

    [Fact]
    public void O_print_do_EPT_cabem_82_e_faltam_4()
    {
        var plano = Plano(86);
        Assert.Equal(82, plano.Vagas);
        Assert.Equal(4, plano.Faltam);
    }

    [Fact]
    public void Faltando_jogo_a_resposta_e_mais_uma_quadra_e_nao_zero_a_mais()
    {
        Assert.Equal(3, Plano(86).QuadrasNecessarias);
    }

    [Fact]
    public void Cabendo_tudo_as_quadras_de_agora_bastam()
    {
        Assert.Equal(2, Plano(80).QuadrasNecessarias);
    }

    [Fact]
    public void O_rende_da_quadra_e_o_do_expediente_e_nao_o_da_janela_corrida()
    {
        var rende = PlanejamentoDeQuadras.VagasDaQuadra(
            inicio: Sexta.AddHours(18), aberturaDiasSeguintes: new TimeSpan(8, 0, 0), limitePadrao: new TimeSpan(23, 0, 0),
            quadra: Arena("Arena Nclass"), duracaoMinutos: 50, ate: Domingo);
        Assert.Equal(41, rende);
    }

    // O aviso da quadra externa ("cabem cerca de N jogos") e o card dela usam o calendário do torneio.
    [Fact]
    public void Janela_de_varios_dias_pelo_calendario_do_torneio()
    {
        var t = new Torneio { DataInicio = Sexta.AddHours(18), DataFim = Domingo, TempoPrevistoPartidaMinutos = 50,
            HoraInicioDoDia = new TimeSpan(18, 0, 0), HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0), HoraFimDoDia = new TimeSpan(23, 0, 0) };

        Assert.Equal(82, SedesDoTorneio.JogosQueCabemNaJanela(t, 2, Sexta.AddHours(18), Domingo.AddHours(19).AddMinutes(40)));
        // Janela de um dia só continua como sempre: das 8h às 12h10 são 6 rodadas.
        Assert.Equal(12, SedesDoTorneio.JogosQueCabemNaJanela(t, 2, Sexta.AddDays(1).AddHours(8), Sexta.AddDays(1).AddHours(12).AddMinutes(10)));
        Assert.Null(SedesDoTorneio.JogosQueCabemNaJanela(t, 2, null, Domingo));
    }

    [Fact]
    public void As_telas_usam_a_conta_do_calendario()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var raiz = dir?.FullName ?? throw new DirectoryNotFoundException();
        string Ler(params string[] p) => TestInfra.SemComentarios(File.ReadAllText(Path.Combine(new[] { raiz, "Padelizou" }.Concat(p).ToArray())));

        Assert.Contains("Model.RendePorDiaDaQuadra", Ler("Views", "Torneios", "Planejamento.cshtml"));
        Assert.DoesNotContain("JogosQueCabemNaJanela(\n", Ler("Views", "Torneios", "Planejamento.cshtml"));
        Assert.Contains("JogosQueCabemNaJanela(Model,", Ler("Views", "Torneios", "Details.cshtml"));
        Assert.Contains("JogosQueCabemNaJanela(torneio,", Ler("Controllers", "TorneiosController.Inscricoes.cs"));
    }
}
