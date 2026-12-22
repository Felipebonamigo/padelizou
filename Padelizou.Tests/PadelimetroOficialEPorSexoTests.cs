using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// A ABA PADELÍMETRO SEPARADA (09/12/2026). Análise de produção: 274 jogadores com número, só 22 fora
// da calibração, e 25 dos 30 primeiros do "Brasil todo" com menos de 10 jogos — o topo era decidido
// por um fim de semana. E a escala feminina é mais baixa por desenho, então todas as mulheres
// apareciam no fim da lista. 🗣️ Felipe: *"pode fazer todos"*. Duas sub-abas (masculino e feminino);
// em cada uma, a tabela com POSIÇÃO só com quem já tem 10 jogos e os que calibram numa lista à parte.
public class PadelimetroOficialEPorSexoTests
{
    private static PadelimetroLinhaVM L(int id, int pdz, int jogos, string escada) => new()
    {
        Jogador = new Jogador { Id = id, Nome = $"J{id}" }, Pdz = pdz, Jogos = jogos,
        EmCalibracao = Padelimetro.EmCalibracao(jogos), FaixaEscada = escada,
    };

    [Fact]
    public void Separa_por_escada_e_por_calibracao_mantendo_a_ordem()
    {
        var todas = new List<PadelimetroLinhaVM>
        {
            L(1, 816, 8, "masculina"), L(2, 746, 17, "masculina"), L(3, 706, 25, "masculina"),
            L(4, 466, 12, "feminina"), L(5, 389, 4, "feminina"), L(6, 300, 2, null!),
        };

        var listas = ListasDoPadelimetro.Separar(todas);

        Assert.Equal(new[] { 2, 3 }, listas.Masculino.Select(l => l.Jogador.Id));
        Assert.Equal(new[] { 1, 6 }, listas.MasculinoCalibrando.Select(l => l.Jogador.Id));   // sem escada → masculina
        Assert.Equal(new[] { 4 }, listas.Feminino.Select(l => l.Jogador.Id));
        Assert.Equal(new[] { 5 }, listas.FemininoCalibrando.Select(l => l.Jogador.Id));
    }

    [Fact]
    public async Task Quem_acabou_de_completar_10_jogos_entra_na_tabela_oficial_como_novo()
    {
        using var ctx = TestInfra.NovoContexto();
        var corte = new DateTime(2026, 12, 4);
        var veterano = new Jogador { Nome = "Veterano", Cpf = "66600000011", Padelimetro = 700, JogosDePadelimetro = 20 };
        var formado = new Jogador { Nome = "Formado", Cpf = "66600000012", Padelimetro = 720, JogosDePadelimetro = 11 };
        ctx.Jogadores.AddRange(veterano, formado);
        ctx.SaveChanges();
        ctx.HistoricosDePadelimetro.AddRange(
            new HistoricoDePadelimetro { JogadorId = veterano.Id, PartidaId = 1, NivelAntes = 690, Delta = 10, Motivo = "Vitória", CriadoEm = corte.AddDays(-5) },
            new HistoricoDePadelimetro { JogadorId = formado.Id, PartidaId = 2, NivelAntes = 690, Delta = 10, Motivo = "Vitória", CriadoEm = corte.AddDays(-5) },
            // O "formado" tinha 9 jogos antes do torneio e fez 2 nele (e passou o veterano).
            new HistoricoDePadelimetro { JogadorId = formado.Id, PartidaId = 3, NivelAntes = 700, Delta = 10, Motivo = "Vitória", CriadoEm = corte.AddDays(1) },
            new HistoricoDePadelimetro { JogadorId = formado.Id, PartidaId = 4, NivelAntes = 710, Delta = 10, Motivo = "Vitória", CriadoEm = corte.AddDays(1) });
        ctx.SaveChanges();

        var oficial = new List<PadelimetroLinhaVM>
        {
            new() { Jogador = formado, Pdz = 720, Jogos = 11 },
            new() { Jogador = veterano, Pdz = 700, Jogos = 20 },
        };
        await new PadelimetroService(ctx).AplicarMovimentoAsync(oficial, corte, minimoDeJogosAntes: 10);

        Assert.Equal(MovimentoNoRanking.Selo.Novo, oficial[0].Movimento);
        // Era o 1º entre os oficiais de antes e o formado entrou ACIMA dele: perdeu uma posição.
        Assert.Equal(MovimentoNoRanking.Selo.Moveu(-1), oficial[1].Movimento);
    }

    [Fact]
    public void A_aba_tem_as_sub_abas_e_a_lista_de_calibracao()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var t = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Jogadores", "Ranking.cshtml")));
        Assert.Contains("Model.PadelimetroListas", t);
        Assert.Contains("TabelasDoPadelimetro(listasPdz.Masculino, listasPdz.MasculinoCalibrando)", t);
        Assert.Contains("TabelasDoPadelimetro(listasPdz.Feminino, listasPdz.FemininoCalibrando)", t);
        Assert.DoesNotContain("@foreach (var l in Model.Padelimetro)", t);
    }
}
