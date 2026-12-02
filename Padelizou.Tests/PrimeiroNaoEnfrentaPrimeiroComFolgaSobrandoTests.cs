using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// QUANDO SOBRA MAIS FOLGA DO QUE VENCEDOR, OS 1ºs NÃO PODEM SE CRUZAR ENTRE SI À TOA.
//
// 🗣️ Felipe, 02/12/2026, com o print da prévia de 5 grupos (torneio de 05/12): *"por que nesse
// chaveamento os primeiros se enfrentam ao inves de enfrentar um segundo, nao me parece fazer
// muito sentido"* — e depois: *"é muito importante que o chaveamento não mude depois de gerado
// [...] se o primeiro do grupo A pega o segundo do D, tem q ser assim"* e *"isso vale para todas
// as categorias"*.
//
// 5 grupos × 2 = 10 classificados num quadro de 16: 2 jogos de Oitavas (só 2ºs) e 6 folgas
// (1ºA..1ºE e 2ºA). As Quartas eram montadas sobre [vencedores, folgas] cruzada primeiro ×
// último: os 2 vencedores levavam as DUAS PIORES folgas (2ºA e 1ºE) e as quatro melhores — todas
// 1ºs — se cruzavam entre si: 1ºA × 1ºD e 1ºB × 1ºC. Com 5 primeiros em 8 vagas um 1º × 1º é
// inevitável; dois não, e o 1ºA não tinha por que estar num deles.
//
// O certo: cada vencedor pega uma das MELHORES folgas, e só as que sobram se cruzam entre si —
// 1ºA × vencedor, 1ºB × vencedor, 1ºC × 2ºA, 1ºD × 1ºE. Fixo por colocação: nada aqui olha
// campanha.
public class PrimeiroNaoEnfrentaPrimeiroComFolgaSobrandoTests
{
    private static readonly string[] CincoGrupos = { "Grupo A", "Grupo B", "Grupo C", "Grupo D", "Grupo E" };

    // A PRÉVIA — o quadro que o Felipe viu.
    [Fact]
    public void Na_previa_de_5_grupos_as_quartas_tem_um_so_primeiro_contra_primeiro_o_D_contra_o_E()
    {
        var rodadas = ChaveProjetada.MontarCompleta(CincoGrupos, 2, new[] { 4, 4, 4, 4, 4 });

        var quartas = rodadas.Single(r => r.Fase == "Quartas de Final").Jogos;
        Assert.Equal(4, quartas.Count);

        static bool EhPrimeiro(string rotulo) => rotulo.StartsWith("1º");
        var primeiroContraPrimeiro = quartas.Where(j => EhPrimeiro(j.Lado1) && EhPrimeiro(j.Lado2)).ToList();

        var descricao = string.Join(" | ", quartas.Select(j => $"{j.Lado1} × {j.Lado2}"));
        var unico = Assert.Single(primeiroContraPrimeiro);
        Assert.True(
            new[] { unico.Lado1, unico.Lado2 }.All(l => l.Contains("Grupo D") || l.Contains("Grupo E")),
            $"O único 1º × 1º devia ser D × E: {descricao}");

        // O 1º A e o 1º B (as melhores folgas) esperam quem venceu as Oitavas.
        foreach (var grupo in new[] { "Grupo A", "Grupo B" })
        {
            var jogo = quartas.Single(j => j.Lado1.StartsWith($"1º do {grupo}") || j.Lado2.StartsWith($"1º do {grupo}"));
            Assert.True(jogo.Lado1.StartsWith("Vencedor do jogo") || jogo.Lado2.StartsWith("Vencedor do jogo"),
                $"1º do {grupo} devia pegar um vencedor das Oitavas: {descricao}");
        }
    }

    // O ROBÔ — as Quartas que nascem de verdade têm que ser as da prévia.
    [Fact]
    public async Task No_torneio_de_verdade_com_5_grupos_as_quartas_tem_um_so_primeiro_contra_primeiro()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 15);
        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);

        await controller.GerarChaves(torneio.Id);

        var duplas = await ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).ToListAsync();
        Assert.Equal(5, duplas.Select(d => d.Grupo).Distinct().Count());

        // Grupos: vence sempre a dupla de menor Id → 1º = menor Id do grupo.
        var jogosDeGrupo = await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).OrderBy(p => p.Id).ToListAsync();
        foreach (var jogo in jogosDeGrupo)
        {
            bool venceA1 = jogo.Dupla1Id < jogo.Dupla2Id;
            await TestInfra.FinalizarComPlacarAsync(ctx, controller, jogo, venceA1 ? 9 : 3, venceA1 ? 3 : 9);
        }

        var primeiros = duplas.GroupBy(d => d.Grupo).Select(g => g.Min(d => d.Id)).ToHashSet();

        var oitavas = await ctx.Partidas
            .Where(p => p.CategoriaId == categoria.Id && p.Fase == "Oitavas de Final").ToListAsync();
        Assert.Equal(2, oitavas.Count);
        foreach (var jogo in oitavas)
            await TestInfra.FinalizarComPlacarAsync(ctx, controller, jogo, 9, 3);

        var quartas = await ctx.Partidas
            .Where(p => p.CategoriaId == categoria.Id && p.Fase == "Quartas de Final").ToListAsync();
        Assert.Equal(4, quartas.Count);

        var descricao = string.Join(" | ", quartas.Select(q => $"{q.Dupla1Id} × {q.Dupla2Id}"));
        Assert.True(
            quartas.Count(q => primeiros.Contains(q.Dupla1Id) && primeiros.Contains(q.Dupla2Id)) == 1,
            $"Devia haver UM 1º × 1º nas Quartas (1ºs: {string.Join(", ", primeiros)}): {descricao}");

        // E nenhum grupo com as duas duplas no mesmo lado antes da final.
        var grupoDe = duplas.ToDictionary(d => d.Id, d => d.Grupo ?? "");
        foreach (var jogo in oitavas)
            Assert.NotNull(jogo.VencedorId);
        var naSemi1 = new[] { quartas.Single(q => q.NumeroNaFase == 1), quartas.Single(q => q.NumeroNaFase == 4) };
        var naSemi2 = new[] { quartas.Single(q => q.NumeroNaFase == 2), quartas.Single(q => q.NumeroNaFase == 3) };
        foreach (var lado in new[] { naSemi1, naSemi2 })
        {
            var grupos = lado.SelectMany(q => new[] { grupoDe[q.Dupla1Id], grupoDe[q.Dupla2Id] }).ToList();
            Assert.True(grupos.Distinct().Count() == grupos.Count,
                $"Dois do mesmo grupo no mesmo lado da chave: {string.Join(", ", grupos)} ({descricao})");
        }
    }

    // Quando há tantas folgas quanto vencedores (o Er: 3 grupos, 2 jogos + 2 folgas) NADA muda —
    // nem os confrontos nem a numeração. Torneio já jogado continua desenhado como foi.
    [Fact]
    public void Com_tantas_folgas_quanto_vencedores_a_previa_continua_vencedor_do_jogo_1_na_semifinal_1()
    {
        var rodadas = ChaveProjetada.MontarCompleta(new[] { "Grupo A", "Grupo B", "Grupo C" }, 2, new[] { 3, 3, 2 });

        var semis = rodadas.Single(r => r.Fase == "Semifinal").Jogos;
        Assert.Equal("Vencedor do jogo 1", semis[0].Lado1);
        Assert.Equal("Vencedor do jogo 2", semis[1].Lado1);
    }
}
