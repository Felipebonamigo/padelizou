using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// CATEGORIA COM REGRA PRÓPRIA — PR 2: TODOS CONTRA TODOS (01/12/2026).
// 🗣️ Felipe: *"eles poderão ser todos contra todos (como se fosse um americano de duplas, onde
// todos se enfrentam e quem tiver mais vitórias será o campeão)"*; desempate: saldo de games.
public class TodosContraTodosTests
{
    private static async Task<(DbPadelContext Ctx, Torneio Torneio, Categoria Cat, Jogador Org)> SortearAsync(int duplas)
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, cat, org) = TestInfra.MontarTorneio(ctx, duplas);
        torneio.QuantidadeQuadras = 2;
        torneio.TempoPrevistoPartidaMinutos = 30;
        cat.TodosContraTodos = true;
        ctx.SaveChanges();
        await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(torneio.Id);
        return (ctx, torneio, cat, org);
    }

    [Fact]
    public async Task O_sorteio_monta_um_grupo_so_com_todo_mundo_e_nenhum_mata_mata()
    {
        var (ctx, _, cat, _) = await SortearAsync(5);
        using var _c = ctx;

        var categoria = ctx.Categorias.Include(c => c.GruposTorneio).ThenInclude(g => g.Duplas).First(c => c.Id == cat.Id);
        var grupo = Assert.Single(categoria.GruposTorneio);
        Assert.Equal(5, grupo.Duplas.Count);
        var jogos = ctx.Partidas.Where(p => p.CategoriaId == cat.Id).ToList();
        Assert.Equal(10, jogos.Count);                     // 5×4/2
        Assert.All(jogos, p => Assert.True(FasesTorneio.EhFaseDeGrupos(p.Fase)));
    }

    // A vence todos; B e C empatam em 2 vitórias — B com saldo melhor; D perde tudo.
    [Fact]
    public async Task Fechado_o_ultimo_jogo_o_campeao_e_quem_tem_mais_vitorias_sem_mata_mata()
    {
        var (ctx, torneio, cat, _) = await SortearAsync(4);
        using var _c = ctx;
        var duplas = ctx.Duplas.Where(d => d.CategoriaId == cat.Id).OrderBy(d => d.Id).ToList();
        var (a, b, c, d) = (duplas[0].Id, duplas[1].Id, duplas[2].Id, duplas[3].Id);

        // (vencedor, perdedor, games do perdedor)
        var resultados = new Dictionary<(int, int), (int Vence, int GamesPerdedor)>
        {
            [(a, b)] = (a, 5), [(a, c)] = (a, 5), [(a, d)] = (a, 5),
            [(b, c)] = (c, 5), [(b, d)] = (b, 0), [(c, d)] = (c, 5),
        };
        // B: venceu D por 6x0 e perdeu de C por 5x6 → saldo +5; C: venceu B 6x5 e D 6x5 → saldo +2.
        foreach (var p in ctx.Partidas.Where(p => p.CategoriaId == cat.Id).ToList())
        {
            var chave = resultados.ContainsKey((p.Dupla1Id, p.Dupla2Id)) ? (p.Dupla1Id, p.Dupla2Id) : (p.Dupla2Id, p.Dupla1Id);
            var (vence, gamesPerdedor) = resultados[chave];
            p.GamesDupla1 = p.Dupla1Id == vence ? 6 : gamesPerdedor;
            p.GamesDupla2 = p.Dupla2Id == vence ? 6 : gamesPerdedor;
            p.VencedorId = vence;
            p.Status = "Finalizada";
        }
        ctx.SaveChanges();

        await new RoboDoChaveamento(ctx, TestInfra.EstatisticasFalsas()).MontarMataMataDosGruposAsync(cat.Id, torneio.Id);

        Assert.DoesNotContain(ctx.Partidas.Where(p => p.CategoriaId == cat.Id).ToList(), p => !FasesTorneio.EhFaseDeGrupos(p.Fase));
        Assert.Equal(CampeoesDoTorneio.FaseDeCampeao, ctx.Duplas.First(x => x.Id == a).UltimaFase);
        Assert.NotEqual(CampeoesDoTorneio.FaseDeCampeao, ctx.Duplas.First(x => x.Id == b).UltimaFase);
        Assert.Equal("Finalizado", ctx.Torneios.First(t => t.Id == torneio.Id).Status);
    }

    // A coluna não aceita nulo, e o carimbo do campeão antigo saía com nulo: a correção era salva e a
    // tela dava erro 500, com o título ainda em quem não era mais o 1º (25/12/2026).
    [Fact]
    public async Task Placar_corrigido_que_muda_o_1o_da_tabela_passa_o_titulo()
    {
        var (ctx, torneio, cat, org) = await SortearAsync(3);
        using var _c = ctx;
        var duplas = ctx.Duplas.Where(d => d.CategoriaId == cat.Id).OrderBy(d => d.Id).Select(d => d.Id).ToList();
        var (a, b, c) = (duplas[0], duplas[1], duplas[2]);

        async Task Placar(int vence, int perde, int gamesDoPerdedor)
        {
            ctx.ChangeTracker.Clear();
            var jogo = ctx.Partidas.AsNoTracking().Single(p =>
                (p.Dupla1Id == vence && p.Dupla2Id == perde) || (p.Dupla1Id == perde && p.Dupla2Id == vence));
            await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(jogo.Id, "Finalizada",
                jogo.Dupla1Id == vence ? 6 : gamesDoPerdedor, jogo.Dupla1Id == vence ? gamesDoPerdedor : 6, null, null);
        }

        await Placar(a, b, 4);
        await Placar(a, c, 4);
        await Placar(b, c, 4);
        Assert.Equal(a, ctx.Duplas.AsNoTracking().Single(d => d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao).Id);

        await Placar(b, a, 1);   // era o contrário: B venceu as duas

        ctx.ChangeTracker.Clear();
        Assert.Equal(b, ctx.Duplas.Single(d => d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao).Id);
        Assert.Equal("Grupos", ctx.Duplas.Single(d => d.Id == a).UltimaFase);
        Assert.Equal("Finalizado", ctx.Torneios.Single(t => t.Id == torneio.Id).Status);
    }

    [Fact]
    public async Task Reabrir_um_jogo_tira_o_titulo_ate_ele_acabar_de_novo()
    {
        var (ctx, torneio, cat, org) = await SortearAsync(3);
        using var _c = ctx;
        foreach (var id in ctx.Partidas.Select(p => p.Id).ToList())
            await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(id, "Finalizada", 6, 2, null, null);
        Assert.Single(ctx.Duplas.Where(d => d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao));

        await TestInfra.NovoPartidasController(ctx, org.Id).ReabrirPartida(ctx.Partidas.First().Id);

        ctx.ChangeTracker.Clear();
        Assert.Empty(ctx.Duplas.Where(d => d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao));
        Assert.NotEqual("Finalizado", ctx.Torneios.Single(t => t.Id == torneio.Id).Status);
    }

    [Fact]
    public async Task Com_jogo_faltando_ninguem_e_campeao()
    {
        var (ctx, torneio, cat, _) = await SortearAsync(3);
        using var _c = ctx;
        var primeiro = ctx.Partidas.First(p => p.CategoriaId == cat.Id);
        primeiro.GamesDupla1 = 6; primeiro.GamesDupla2 = 2; primeiro.VencedorId = primeiro.Dupla1Id; primeiro.Status = "Finalizada";
        ctx.SaveChanges();

        await new RoboDoChaveamento(ctx, TestInfra.EstatisticasFalsas()).MontarMataMataDosGruposAsync(cat.Id, torneio.Id);

        Assert.DoesNotContain(ctx.Duplas.Where(d => d.CategoriaId == cat.Id).ToList(), d => d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao);
        Assert.Equal(3, ctx.Partidas.Count(p => p.CategoriaId == cat.Id));
    }

    [Fact]
    public void A_previa_por_fase_so_tem_os_jogos_de_todos_contra_todos()
    {
        var t = new Torneio { Id = 1, Nome = "T", Codigo = "T", DataInicio = new DateTime(2026, 12, 5, 8, 0, 0),
            QuantidadeQuadras = 2, TempoPrevistoPartidaMinutos = 30,
            HoraInicioDoDia = new TimeSpan(8, 0, 0), HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0), HoraFimDoDia = new TimeSpan(22, 0, 0) };
        var c = new Categoria { Id = 1, Nome = "Professor e Aluno", Codigo = "PA", TodosContraTodos = true, Torneio = t };
        for (int i = 0; i < 6; i++) c.Duplas.Add(new Dupla { Id = 100 + i, Jogador1Id = 2 * i + 1, Jogador2Id = 2 * i + 2, Categoria = c });
        t.Categorias.Add(c);

        var previa = PreviaPorFase.Montar(t, new[] { "Quadra 1", "Quadra 2" });

        var linha = Assert.Single(previa);
        Assert.Equal((PreviaPorFase.Grupos, 15), (linha.Fase, linha.Jogos));
    }
}
