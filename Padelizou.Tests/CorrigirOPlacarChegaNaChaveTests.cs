using Microsoft.EntityFrameworkCore;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// CORRIGIR UM PLACAR MUDA QUEM PASSA — e a chave precisa saber (25/12/2026).
//
// No grupo isso acontece até sem trocar o vencedor do jogo. Três duplas com uma vitória cada: o 9 x 7
// que era 9 x 2 muda o saldo, e o 2º do grupo passa a ser outra dupla. A tabela mostrava a certa e o
// mata-mata ficava com a errada, sem aviso nenhum — só a troca de VENCEDOR mexia na chave.
//
// E a troca é no lugar: o jogo seguinte fica com a hora e a quadra dele. Antes ele era apagado e
// nascia outro, no horário que a grade desse.
public class CorrigirOPlacarChegaNaChaveTests
{
    private sealed record Cenario(DbPadelContext Ctx, Torneio Torneio, Categoria Categoria, Jogador Org,
        Partida JogoXY, Dupla X, Dupla Y, Dupla Z) : IDisposable
    {
        public void Dispose() => Ctx.Dispose();

        public Task<List<Partida>> MataMataAsync() => Ctx.Partidas.AsNoTracking()
            .Where(p => p.CategoriaId == Categoria.Id && !p.Fase.StartsWith("Grupo "))
            .OrderBy(p => p.Id).ToListAsync();

        public async Task<Partida?> JogoDaAsync(Dupla dupla) => (await MataMataAsync())
            .FirstOrDefault(p => p.Dupla1Id == dupla.Id || p.Dupla2Id == dupla.Id);

        public Task CorrigirAsync(PartidasController lapis, int gamesDoX, int gamesDoY) =>
            JogoXY.Dupla1Id == X.Id
                ? lapis.ControlePlacar(JogoXY.Id, "Finalizada", gamesDoX, gamesDoY, null, null)
                : lapis.ControlePlacar(JogoXY.Id, "Finalizada", gamesDoY, gamesDoX, null, null);
    }

    // O primeiro grupo termina X (+1), Y (0), Z (−1), todas com uma vitória; os outros, sem empate.
    private static async Task<Cenario> MontarAsync(int qtdDuplas = 6)
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas);
        var mesa = TestInfra.NovoTorneiosController(ctx, org.Id);
        await mesa.GerarChaves(torneio.Id);

        var jogos = await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).OrderBy(p => p.Id).ToListAsync();
        var primeiro = jogos.Select(p => p.Fase).Min()!;
        var doGrupo = jogos.Where(p => p.Fase == primeiro).ToList();
        var ids = doGrupo.SelectMany(p => new[] { p.Dupla1Id, p.Dupla2Id }).Distinct().Order().ToList();
        Assert.Equal(3, ids.Count);
        var (x, y, z) = (ids[0], ids[1], ids[2]);

        async Task Vence(int vencedora, int perdedora, int games, int gamesDela)
        {
            var jogo = doGrupo.Single(p => (p.Dupla1Id == vencedora && p.Dupla2Id == perdedora)
                                        || (p.Dupla1Id == perdedora && p.Dupla2Id == vencedora));
            bool dupla1 = jogo.Dupla1Id == vencedora;
            await TestInfra.FinalizarComPlacarAsync(ctx, mesa, jogo, dupla1 ? games : gamesDela, dupla1 ? gamesDela : games);
        }

        foreach (var jogo in jogos.Where(p => p.Fase != primeiro))
            await TestInfra.FinalizarComPlacarAsync(ctx, mesa, jogo, 9, jogo.Dupla1Id < jogo.Dupla2Id ? 3 : 5);
        await Vence(x, y, 9, 7);
        await Vence(y, z, 9, 7);
        await Vence(z, x, 9, 8);

        var duplas = await ctx.Duplas.Where(d => ids.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
        var cenario = new Cenario(ctx, torneio, categoria, org,
            doGrupo.Single(p => new[] { p.Dupla1Id, p.Dupla2Id }.Order().SequenceEqual(new[] { x, y })),
            duplas[x], duplas[y], duplas[z]);

        Assert.NotNull(await cenario.JogoDaAsync(cenario.Y));   // Y passou em 2º…
        Assert.Null(await cenario.JogoDaAsync(cenario.Z));      // …e Z ficou de fora.
        return cenario;
    }

    [Fact]
    public async Task Mudou_o_segundo_do_grupo_o_mata_mata_troca_a_dupla_no_mesmo_jogo()
    {
        using var c = await MontarAsync();
        var antes = (await c.JogoDaAsync(c.Y))!;
        c.Ctx.PalpitesPartida.Add(new PalpitePartida { PartidaId = antes.Id, JogadorId = c.Org.Id, DuplaEscolhidaId = c.Y.Id });
        await c.Ctx.SaveChangesAsync();
        int quantos = (await c.MataMataAsync()).Count;

        var lapis = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        await c.CorrigirAsync(lapis, 9, 2);   // X continua vencendo; Y cai de 0 pra −5 de saldo

        Assert.Null(await c.JogoDaAsync(c.Y));
        var depois = await c.JogoDaAsync(c.Z);
        Assert.NotNull(depois);
        Assert.Equal(antes.Id, depois!.Id);
        Assert.Equal((antes.HorarioPrevisto, antes.NomeQuadra), (depois.HorarioPrevisto, depois.NomeQuadra));
        Assert.Equal(quantos, (await c.MataMataAsync()).Count);

        // O palpite apontava pra dupla que saiu do jogo.
        Assert.Empty(c.Ctx.PalpitesPartida);
        Assert.Contains("mata-mata", lapis.TempData["Sucesso"]?.ToString());
    }

    [Fact]
    public async Task Com_o_jogo_da_dupla_ja_em_quadra_so_avisa()
    {
        using var c = await MontarAsync();
        var semi = await c.Ctx.Partidas.FindAsync((await c.JogoDaAsync(c.Y))!.Id);
        semi!.Status = "AoVivo";
        await c.Ctx.SaveChangesAsync();

        var lapis = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        await c.CorrigirAsync(lapis, 9, 2);

        Assert.Equal(semi.Id, (await c.JogoDaAsync(c.Y))?.Id);
        Assert.Null(await c.JogoDaAsync(c.Z));
        Assert.Contains("confira", lapis.TempData["Erro"]?.ToString());
    }

    [Fact]
    public async Task Correcao_que_nao_muda_a_classificacao_nao_mexe_na_chave()
    {
        using var c = await MontarAsync();
        var antes = await c.MataMataAsync();
        c.Ctx.PalpitesPartida.Add(new PalpitePartida
            { PartidaId = (await c.JogoDaAsync(c.Y))!.Id, JogadorId = c.Org.Id, DuplaEscolhidaId = c.Y.Id });
        await c.Ctx.SaveChangesAsync();

        var lapis = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        await c.CorrigirAsync(lapis, 8, 6);   // o mesmo saldo pros dois: a ordem é a mesma

        Assert.Equal(antes.Select(p => (p.Id, p.Dupla1Id, p.Dupla2Id)),
            (await c.MataMataAsync()).Select(p => (p.Id, p.Dupla1Id, p.Dupla2Id)));
        Assert.Single(c.Ctx.PalpitesPartida);
        Assert.Null(lapis.TempData["Erro"]);
    }

    [Fact]
    public async Task Trocar_o_vencedor_do_jogo_de_grupo_tambem_troca_no_lugar()
    {
        // Y vence X: Y fica com duas vitórias e passa em 1º; X (que era 1º) disputa com Z.
        using var c = await MontarAsync();
        var antes = await c.MataMataAsync();

        var lapis = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        await c.CorrigirAsync(lapis, 2, 9);

        var depois = await c.MataMataAsync();
        Assert.Equal(antes.Select(p => p.Id), depois.Select(p => p.Id));   // os mesmos jogos
        var naChave = depois.SelectMany(p => new[] { p.Dupla1Id, p.Dupla2Id }).ToList();
        Assert.Contains(c.Y.Id, naChave);
        Assert.Contains(c.Z.Id, naChave);
        Assert.DoesNotContain(c.X.Id, naChave);
        Assert.Equal(naChave.Count, naChave.Distinct().Count());

        // E Y está onde o 1º do grupo estava.
        var ondeEraX = antes.Single(p => p.Dupla1Id == c.X.Id || p.Dupla2Id == c.X.Id).Id;
        Assert.Equal(ondeEraX, (await c.JogoDaAsync(c.Y))!.Id);
    }

    [Fact]
    public async Task Jogo_de_outro_grupo_em_quadra_nao_segura_a_troca()
    {
        // Quatro grupos, quatro quartas: uma delas já começou e não tem ninguém do grupo corrigido.
        using var c = await MontarAsync(qtdDuplas: 12);
        var doGrupo = new[] { c.X.Id, c.Y.Id, c.Z.Id };
        var alheia = (await c.MataMataAsync())
            .First(p => !doGrupo.Contains(p.Dupla1Id) && !doGrupo.Contains(p.Dupla2Id));
        (await c.Ctx.Partidas.FindAsync(alheia.Id))!.Status = "AoVivo";
        await c.Ctx.SaveChangesAsync();
        var antes = (await c.JogoDaAsync(c.Y))!;

        await c.CorrigirAsync(TestInfra.NovoPartidasController(c.Ctx, c.Org.Id), 9, 2);

        Assert.Equal(antes.Id, (await c.JogoDaAsync(c.Z))?.Id);
        Assert.Null(await c.JogoDaAsync(c.Y));
        Assert.Equal("AoVivo", (await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == alheia.Id)).Status);
    }

    [Fact]
    public async Task WO_lancado_depois_sobre_um_jogo_de_grupo_tambem_chega_na_chave()
    {
        // X já tinha vencido Y por 9 x 7; o W.O. grava 9 x 0 com o mesmo vencedor.
        using var c = await MontarAsync();
        var antes = (await c.JogoDaAsync(c.Y))!;

        await TestInfra.NovoPartidasController(c.Ctx, c.Org.Id).RegistrarWo(c.JogoXY.Id, c.Y.Id);

        Assert.Null(await c.JogoDaAsync(c.Y));
        Assert.Equal(antes.Id, (await c.JogoDaAsync(c.Z))?.Id);
    }

    // ── NO MATA-MATA ──────────────────────────────────────────────────────────────────────

    // Quatro quartas; a 1 e a 4 acabam e a Semifinal 1 nasce. O organizador marca hora e quadra nela.
    private static async Task<(Cenario C, Partida Quartas, Partida Semi)> ComSemifinalAsync()
    {
        var c = await MontarAsync(qtdDuplas: 12);
        var quartas = ReservasDeHorario.PorNumeroNaFase(await c.MataMataAsync());
        var mesa = TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id);
        foreach (var quarta in new[] { quartas[0], quartas[3] })
            await TestInfra.FinalizarComPlacarAsync(c.Ctx, mesa, (await c.Ctx.Partidas.FindAsync(quarta.Id))!, 9, 2);

        var semi = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.Categoria.Id && p.Fase == "Semifinal");
        semi.HorarioPrevisto = new DateTime(2026, 12, 6, 21, 37, 0);
        semi.NomeQuadra = "Quadra do combinado";
        await c.Ctx.SaveChangesAsync();
        return (c, quartas[0], semi);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // o W.O. lançado depois faz o mesmo caminho
    public async Task Trocar_o_vencedor_das_quartas_troca_a_dupla_da_semi_na_mesma_hora_e_quadra(bool porWo)
    {
        var (c, quartas, semi) = await ComSemifinalAsync();
        using var _ = c;
        int outroLado = semi.Dupla1Id == quartas.Dupla1Id ? semi.Dupla2Id : semi.Dupla1Id;

        var lapis = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        if (porWo) await lapis.RegistrarWo(quartas.Id, quartas.Dupla1Id);
        else await lapis.ControlePlacar(quartas.Id, "Finalizada", 5, 9, null, null);

        var depois = await c.Ctx.Partidas.AsNoTracking()
            .SingleAsync(p => p.CategoriaId == c.Categoria.Id && p.Fase == "Semifinal");
        Assert.Equal(semi.Id, depois.Id);
        Assert.Equal(new[] { quartas.Dupla2Id, outroLado }.Order(), new[] { depois.Dupla1Id, depois.Dupla2Id }.Order());
        Assert.Equal((new DateTime(2026, 12, 6, 21, 37, 0), "Quadra do combinado"), (depois.HorarioPrevisto, depois.NomeQuadra));
    }

    [Fact]
    public async Task Jogo_de_fase_que_a_chave_nao_conhece_nao_mexe_em_outro_jogo()
    {
        using var c = await MontarAsync(qtdDuplas: 12);
        var antes = await c.MataMataAsync();
        var deFora = antes.First(p => p.Dupla1Id != c.X.Id && p.Dupla2Id != c.X.Id).Dupla1Id;
        var extra = new Partida
        {
            TorneioId = c.Torneio.Id, CategoriaId = c.Categoria.Id, Codigo = "EXTRA1", Fase = "Repescagem",
            Dupla1Id = c.X.Id, Dupla2Id = deFora, Status = "Finalizada", GamesDupla1 = 9, GamesDupla2 = 3, VencedorId = c.X.Id,
        };
        c.Ctx.Partidas.Add(extra);
        await c.Ctx.SaveChangesAsync();

        var lapis = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        await lapis.ControlePlacar(extra.Id, "Finalizada", 3, 9, null, null);

        Assert.Equal(deFora, (await c.Ctx.Partidas.FindAsync(extra.Id))!.VencedorId);
        Assert.Null(lapis.TempData["Erro"]);
        Assert.Equal(antes.Select(p => (p.Id, p.Dupla1Id, p.Dupla2Id)),
            (await c.MataMataAsync()).Where(p => p.Id != extra.Id).Select(p => (p.Id, p.Dupla1Id, p.Dupla2Id)));
    }

    [Fact]
    public async Task Reabrir_um_jogo_de_grupo_nao_e_impedido_por_mata_mata_de_outros_grupos()
    {
        // Com o mata-mata nascendo grupo a grupo, uma quartas de dois OUTROS grupos pode estar em
        // quadra: ela não saiu deste jogo, então não segura o Reabrir nem é apagada por ele.
        using var c = await MontarAsync(qtdDuplas: 12);
        var doGrupo = new[] { c.X.Id, c.Y.Id, c.Z.Id };
        var chave = await c.MataMataAsync();
        var alheias = chave.Where(p => !doGrupo.Contains(p.Dupla1Id) && !doGrupo.Contains(p.Dupla2Id)).ToList();
        Assert.Equal(2, alheias.Count);
        (await c.Ctx.Partidas.FindAsync(alheias[0].Id))!.Status = "AoVivo";
        await c.Ctx.SaveChangesAsync();

        var lista = TestInfra.NovoPartidasController(c.Ctx, c.Org.Id);
        await lista.ReabrirPartida(c.JogoXY.Id);

        Assert.Null(lista.TempData["Erro"]);
        Assert.Equal("AoVivo", (await c.Ctx.Partidas.FindAsync(c.JogoXY.Id))!.Status);
        Assert.Equal(alheias.Select(p => p.Id).Order(), (await c.MataMataAsync()).Select(p => p.Id));

        // Confirmado de novo, os dois jogos do grupo voltam, cada um no seu número.
        await c.CorrigirAsync(TestInfra.NovoPartidasController(c.Ctx, c.Org.Id), 9, 7);
        var refeita = await c.MataMataAsync();
        Assert.Equal(4, refeita.Count);
        Assert.Equal(new[] { 1, 2, 3, 4 }, ReservasDeHorario.NumeroNaFase(refeita).Values.Order());
        Assert.NotNull(await c.JogoDaAsync(c.X));
        Assert.NotNull(await c.JogoDaAsync(c.Y));
    }
}
