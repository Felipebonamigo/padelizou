using Microsoft.AspNetCore.Mvc;
using Padelizou.Models;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// O PLANEJAMENTO, DEPOIS DE PUBLICADO (02/12/2026). 🗣️ Felipe, com a página do 3ª Etapa EPT:
//   - *"permita minimizar as etapas"*;
//   - *"permitir mudar tempo de jogos para semi e finais (alguns casos isso acontece, mas são raros)"*.
// A duração por fase já existia no torneio (Torneio.TempoSemifinalMinutos/TempoFinalMinutos, lida por
// Services/DuracaoDaPartida) — faltava a simulação enxergá-la e o Aplicar gravá-la.
public class EtapasEDuracaoNoPlanejamentoTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4);

    private static (DbPadelContext Ctx, Torneio T, Jogador Org) Montar()
    {
        var ctx = TestInfra.NovoContexto();
        var (t, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 12, status: "Inscrições Abertas");
        t.DataInicio = Sexta; t.DataFim = Sexta.AddDays(2);
        t.TempoPrevistoPartidaMinutos = 50;
        t.TempoMataMataMinutos = 60;   // um desvio que já existe e não pode ser apagado pelo Aplicar
        ctx.Quadras.Add(new Quadra { TorneioId = t.Id, Nome = "Quadra A" });
        ctx.SaveChanges();
        return (ctx, t, org);
    }

    private static PlanejamentoDeQuadrasVM Ver(IActionResult r) =>
        Assert.IsType<PlanejamentoDeQuadrasVM>(Assert.IsType<ViewResult>(r).Model);

    [Fact]
    public async Task Final_mais_longa_na_simulacao_pede_mais_vaga_e_nao_grava_nada()
    {
        var (ctx, t, org) = Montar();
        using var _c = ctx;
        var normal = Ver(await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(t.Id));
        var finalLonga = Ver(await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(t.Id, tempoFinal: 100));

        Assert.Equal(100, finalLonga.TempoFinal);
        // 12 duplas = 1 final; uma final de 100 min ocupa 2 vagas de 50.
        Assert.Equal(normal.Plano.TotalDeJogos + 1, finalLonga.Plano.TotalDeJogos);
        Assert.True(finalLonga.MudouAlgo);
        Assert.Equal(0, ctx.Torneios.First(x => x.Id == t.Id).TempoFinalMinutos);
    }

    [Fact]
    public async Task Aplicar_grava_semi_e_final_e_nao_mexe_no_resto_do_mata_mata()
    {
        var (ctx, t, org) = Montar();
        using var _c = ctx;

        await TestInfra.NovoTorneiosController(ctx, org.Id).AplicarPlanejamento(t.Id, tempoSemifinal: 70, tempoFinal: 100);

        var gravado = ctx.Torneios.First(x => x.Id == t.Id);
        Assert.Equal((70, 100, 60), (gravado.TempoSemifinalMinutos, gravado.TempoFinalMinutos, gravado.TempoMataMataMinutos));

        // Zero = "igual aos grupos" (a convenção de Torneio.TempoFinalMinutos); valor absurdo é cortado.
        await TestInfra.NovoTorneiosController(ctx, org.Id).AplicarPlanejamento(t.Id, tempoSemifinal: 0, tempoFinal: 99999);
        gravado = ctx.Torneios.First(x => x.Id == t.Id);
        Assert.Equal((0, Padelizou.Services.DuracaoDaPartida.MaximoDeMinutos), (gravado.TempoSemifinalMinutos, gravado.TempoFinalMinutos));
    }

    // O campo "Jogos" volta preenchido com o número de quando a tela abriu. Recalcular com outra
    // duração não pode tratar esse número velho como "estou simulando N jogos" — achado no Chromium
    // (02/12/2026): final de 100 min e a conta continuava nos 89 de antes.
    [Fact]
    public async Task Recalcular_sem_mexer_no_campo_jogos_usa_a_conta_nova()
    {
        var (ctx, t, org) = Montar();
        using var _c = ctx;
        var antes = Ver(await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(t.Id));

        var depois = Ver(await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(t.Id,
            jogos: antes.JogosDoTorneio, jogosDaTela: antes.JogosDoTorneio, tempoFinal: 100));

        Assert.Equal(antes.JogosDoTorneio + 1, depois.Plano.TotalDeJogos);
        Assert.False(depois.Simulando);

        // Mexer no campo de verdade continua sendo simulação.
        var mexido = Ver(await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(t.Id,
            jogos: 300, jogosDaTela: antes.JogosDoTorneio));
        Assert.Equal(300, mexido.Plano.TotalDeJogos);
        Assert.True(mexido.Simulando);

        // E o próximo Recalcular, com o campo ainda em 300, segue simulando 300.
        var deNovo = Ver(await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(t.Id,
            jogos: 300, jogosDaTela: mexido.JogosDoTorneio, tempoFinal: 100));
        Assert.Equal(300, deNovo.Plano.TotalDeJogos);
    }

    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Planejamento.cshtml")));
    }

    [Fact]
    public void Cada_etapa_minimiza_e_comeca_aberta()
    {
        var t = Tela();
        foreach (var id in new[] { "dia-a-dia", "quadras-do-torneio", "previa-por-fase", "etapa-gravar" })
        {
            int i = t.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
            Assert.True(i >= 0, $"não achei {id}");
            int tag = t.LastIndexOf('<', i);
            Assert.StartsWith("<details", t[tag..]);
            Assert.Contains(" open", t[tag..t.IndexOf('>', i)]);
        }
    }

    [Fact]
    public void A_tela_tem_semi_e_final_na_simulacao_e_no_aplicar()
    {
        var t = Tela();
        Assert.Contains("name=\"tempoSemifinal\"", t);
        Assert.Contains("name=\"tempoFinal\"", t);
        Assert.Contains("'tempoSemifinal', 'tempoFinal'", t);   // o script do Aplicar copia os da tela
        Assert.Contains("name=\"jogosDaTela\"", t);             // o número com que o campo Jogos abriu
    }
}
