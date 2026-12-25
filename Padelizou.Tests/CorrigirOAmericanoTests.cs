using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// CORRIGIR UM PLACAR DO AMERICANO (25/12/2026).
//
// No Americano quem passa e quem leva o título sai da SOMA DE GAMES, então toda correção pode mudar os
// dois — mesmo com o vencedor do jogo igual. A tabela mudava na hora e o título ficava com quem tinha
// sido coroado antes: um campeão na Classificação e outro no perfil. Reabrir e confirmar de novo dava no
// mesmo. E salvar de novo o jogo de desempate dava um segundo título à mesma pessoa.
public class CorrigirOAmericanoTests
{
    private sealed record Cenario(DbPadelContext Ctx, Torneio Torneio, Categoria Categoria, Jogador Org, List<int> Gente) : IDisposable
    {
        public void Dispose() => Ctx.Dispose();

        public Task<List<Dupla>> CampeoesAsync() => Ctx.Duplas.AsNoTracking()
            .Where(d => d.CategoriaId == Categoria.Id && d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao).ToListAsync();

        public async Task<string> SituacaoAsync() =>
            (await Ctx.Torneios.AsNoTracking().SingleAsync(t => t.Id == Torneio.Id)).Status;

        // O jogo em que `a` e `b` formam dupla.
        public async Task<Partida> JogoAsync(int a, int b) =>
            (await Ctx.Partidas.AsNoTracking().Include(p => p.Dupla1).Include(p => p.Dupla2)
                .Where(p => p.CategoriaId == Categoria.Id).ToListAsync())
            .First(p => Sao(p.Dupla1, a, b) || Sao(p.Dupla2, a, b));

        private static bool Sao(Dupla d, int a, int b) =>
            (d.Jogador1Id == a && d.Jogador2Id == b) || (d.Jogador1Id == b && d.Jogador2Id == a);

        // Grava (ou corrige) o placar do jogo da dupla `a` e `b`: os games delas primeiro.
        public async Task PlacarAsync(int a, int b, int deles, int dosOutros)
        {
            var jogo = await JogoAsync(a, b);
            bool dupla1 = Sao(jogo.Dupla1, a, b);
            await TestInfra.NovoPartidasController(Ctx, Org.Id).ControlePlacar(jogo.Id, "Finalizada",
                dupla1 ? deles : dosOutros, dupla1 ? dosOutros : deles, null, null);
            Ctx.ChangeTracker.Clear();
        }
    }

    private static async Task<Cenario> MontarAsync(int pessoas, int grupos = 1, bool desempate = false)
    {
        var ctx = TestInfra.NovoContexto();
        var org = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        var torneio = new Torneio
        {
            Nome = "Americano", Codigo = "AM1", Status = "Chaves em Sorteio", Formato = "Americano",
            QuantidadeQuadras = 4, TempoPrevistoPartidaMinutos = 20, DesempateAmericano = desempate,
            DataInicio = new DateTime(2026, 8, 20, 19, 0, 0),
        };
        var categoria = new Categoria { Nome = "Geral", Codigo = "GER", Torneio = torneio };
        ctx.AddRange(org, torneio, categoria);
        ctx.SaveChanges();
        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = org.Id });
        for (int i = 1; i <= pessoas; i++)
        {
            var j = new Jogador { Nome = $"Jogador {i:00}", Cpf = $"888000000{i:00}" };
            ctx.Jogadores.Add(j);
            ctx.SaveChanges();
            ctx.InscricoesAmericanas.Add(new InscricaoAmericana { CategoriaId = categoria.Id, JogadorId = j.Id });
        }
        ctx.SaveChanges();
        await TestInfra.NovoTorneiosController(ctx, org.Id)
            .GerarRodadasAmericano(torneio.Id, new DateTime(2026, 8, 20, 19, 0, 0), grupos);
        ctx.ChangeTracker.Clear();

        // Do grupo A (ou de todos), na ordem do cadastro.
        var gente = await ctx.InscricoesAmericanas.AsNoTracking()
            .Where(i => i.CategoriaId == categoria.Id && (grupos == 1 || i.Grupo == "A"))
            .OrderBy(i => i.JogadorId).Select(i => i.JogadorId).ToListAsync();
        return new Cenario(ctx, torneio, categoria, org, gente);
    }

    // Quatro pessoas, três jogos. Somas: 1 = 23, 2 = 24, 3 = 13 e 4 = 18 + o que ela fez no 1º jogo (2).
    private static async Task JogarOsTresAsync(Cenario c, int gamesDaTresEQuatro = 2)
    {
        var (um, dois, tres, quatro) = (c.Gente[0], c.Gente[1], c.Gente[2], c.Gente[3]);
        await c.PlacarAsync(um, tres, 5, 9);
        await c.PlacarAsync(um, quatro, 9, 6);
        await c.PlacarAsync(um, dois, 9, gamesDaTresEQuatro);
    }

    [Fact]
    public async Task Corrigir_sem_trocar_o_vencedor_do_jogo_muda_o_titulo()
    {
        using var c = await MontarAsync(4);
        await JogarOsTresAsync(c);
        Assert.Equal(c.Gente[1], Assert.Single(await c.CampeoesAsync()).Jogador1Id);

        await c.PlacarAsync(c.Gente[0], c.Gente[1], 9, 7);   // a 4ª pessoa vai a 25

        Assert.Equal(c.Gente[3], Assert.Single(await c.CampeoesAsync()).Jogador1Id);
        Assert.Equal("Finalizado", await c.SituacaoAsync());
    }

    [Fact]
    public async Task Correcao_que_empata_a_lideranca_tira_o_titulo_e_deixa_com_a_organizacao()
    {
        using var c = await MontarAsync(4);
        await JogarOsTresAsync(c);

        await c.PlacarAsync(c.Gente[0], c.Gente[1], 9, 6);   // 24 a 24

        Assert.Empty(await c.CampeoesAsync());
    }

    [Fact]
    public async Task Titulo_dado_pela_organizacao_fica_quando_a_correcao_nao_muda_quem_esta_empatado()
    {
        using var c = await MontarAsync(4);
        await JogarOsTresAsync(c, gamesDaTresEQuatro: 6);   // 24 a 24
        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id)
            .CoroarCampeaoAmericano(c.Torneio.Id, c.Categoria.Id, c.Gente[3]);
        c.Ctx.ChangeTracker.Clear();

        await c.PlacarAsync(c.Gente[1], c.Gente[3], 10, 5);   // sobe as duas juntas: 25 a 25

        Assert.Equal(c.Gente[3], Assert.Single(await c.CampeoesAsync()).Jogador1Id);
    }

    [Fact]
    public async Task Reabrir_o_ultimo_jogo_tira_o_titulo_e_ele_sai_de_novo_no_fim()
    {
        using var c = await MontarAsync(4);
        await JogarOsTresAsync(c);
        var jogo = await c.JogoAsync(c.Gente[0], c.Gente[1]);

        await TestInfra.NovoPartidasController(c.Ctx, c.Org.Id).ReabrirPartida(jogo.Id);
        c.Ctx.ChangeTracker.Clear();
        Assert.Empty(await c.CampeoesAsync());
        Assert.NotEqual("Finalizado", await c.SituacaoAsync());

        await c.PlacarAsync(c.Gente[0], c.Gente[1], 9, 7);
        Assert.Equal(c.Gente[3], Assert.Single(await c.CampeoesAsync()).Jogador1Id);
        Assert.Equal("Finalizado", await c.SituacaoAsync());
    }

    [Fact]
    public async Task O_jogo_de_desempate_salvo_de_novo_nao_da_outro_titulo_e_corrigido_troca_o_dono()
    {
        using var c = await MontarAsync(4, desempate: true);
        await JogarOsTresAsync(c, gamesDaTresEQuatro: 6);   // 2ª e 4ª pessoas em 24
        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id)
            .CriarDesempateAmericano(c.Torneio.Id, c.Categoria.Id, c.Gente[0], c.Gente[2]);
        c.Ctx.ChangeTracker.Clear();
        var decisao = await c.Ctx.Partidas.AsNoTracking().Include(p => p.Dupla1).Include(p => p.Dupla2)
            .SingleAsync(p => p.Fase == TabelaDoAmericano.FaseDesempate);

        async Task Salvar(int g1, int g2)
        {
            await TestInfra.NovoPartidasController(c.Ctx, c.Org.Id)
                .ControlePlacar(decisao.Id, "Finalizada", g1, g2, null, "https://youtu.be/dQw4w9WgXcQ");
            c.Ctx.ChangeTracker.Clear();
        }

        await Salvar(9, 4);
        await Salvar(9, 4);   // só o link da câmera
        Assert.Equal(decisao.Dupla1.Jogador1Id, Assert.Single(await c.CampeoesAsync()).Jogador1Id);

        await Salvar(4, 9);
        Assert.Equal(decisao.Dupla2.Jogador1Id, Assert.Single(await c.CampeoesAsync()).Jogador1Id);
    }

    [Fact]
    public async Task Correcao_no_grupo_refaz_o_grupo_final_com_quem_passa()
    {
        using var c = await MontarAsync(8, grupos: 2);
        await JogarOsTresAsync(c);
        // O outro grupo, com qualquer placar que feche: o grupo final nasce aqui.
        foreach (var jogo in await c.Ctx.Partidas.AsNoTracking().Where(p => p.Status != "Finalizada").OrderBy(p => p.Id).ToListAsync())
            await TestInfra.NovoPartidasController(c.Ctx, c.Org.Id)
                .ControlePlacar(jogo.Id, "Finalizada", 9, jogo.Id % 7, null, null);
        c.Ctx.ChangeTracker.Clear();

        async Task<HashSet<int>> FinalistasAsync() => (await c.Ctx.Partidas.AsNoTracking()
                .Include(p => p.Dupla1).Include(p => p.Dupla2)
                .Where(p => p.Fase.StartsWith("Americano Final")).ToListAsync())
            .SelectMany(p => new[] { p.Dupla1.Jogador1Id, p.Dupla1.Jogador2Id!.Value, p.Dupla2.Jogador1Id, p.Dupla2.Jogador2Id!.Value })
            .ToHashSet();
        var antes = await FinalistasAsync();
        Assert.Equal(4, antes.Count);
        Assert.Contains(c.Gente[0], antes);
        Assert.DoesNotContain(c.Gente[3], antes);

        await c.PlacarAsync(c.Gente[0], c.Gente[1], 9, 7);   // 4ª = 25, 2ª = 24, 1ª = 23

        var depois = await FinalistasAsync();
        Assert.Equal(4, depois.Count);
        Assert.Contains(c.Gente[3], depois);
        Assert.DoesNotContain(c.Gente[0], depois);
        Assert.Equal(3, await c.Ctx.Partidas.CountAsync(p => p.Fase.StartsWith("Americano Final")));
    }

    // ── DE DUPLAS ─────────────────────────────────────────────────────────────────────────

    private static async Task<(DbPadelContext Ctx, Torneio Torneio, Jogador Org, int A, int B, int C)> DeDuplasAsync(bool desempate)
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, 3);
        torneio.Formato = "AmericanoDuplas";
        torneio.DesempateAmericano = desempate;
        torneio.QuantidadeQuadras = 2;
        torneio.TempoPrevistoPartidaMinutos = 20;
        ctx.SaveChanges();
        await TestInfra.NovoTorneiosController(ctx, org.Id)
            .GerarRodadasAmericanoDuplas(torneio.Id, new DateTime(2026, 8, 20, 19, 0, 0));
        ctx.ChangeTracker.Clear();
        var ids = ctx.Duplas.OrderBy(d => d.Id).Select(d => d.Id).ToList();
        return (ctx, torneio, org, ids[0], ids[1], ids[2]);
    }

    private static async Task PlacarAsync(DbPadelContext ctx, Jogador org, int x, int y, int gamesX, int gamesY)
    {
        var jogo = await ctx.Partidas.AsNoTracking().FirstAsync(p => p.Fase != TabelaDoAmericano.FaseDesempate
            && ((p.Dupla1Id == x && p.Dupla2Id == y) || (p.Dupla1Id == y && p.Dupla2Id == x)));
        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(jogo.Id, "Finalizada",
            jogo.Dupla1Id == x ? gamesX : gamesY, jogo.Dupla1Id == x ? gamesY : gamesX, null, null);
        ctx.ChangeTracker.Clear();
    }

    [Fact]
    public async Task De_duplas_a_correcao_troca_a_dupla_campea()
    {
        var (ctx, torneio, org, a, b, c) = await DeDuplasAsync(desempate: false);
        using var _ = ctx;
        await PlacarAsync(ctx, org, a, b, 6, 2);
        await PlacarAsync(ctx, org, a, c, 6, 3);
        await PlacarAsync(ctx, org, b, c, 6, 4);   // A 12, B 8, C 7
        Assert.Equal(a, ctx.Duplas.Single(d => d.UltimaFase == "Campeao").Id);

        await PlacarAsync(ctx, org, b, c, 11, 4);  // B 13

        ctx.ChangeTracker.Clear();
        Assert.Equal(b, ctx.Duplas.Single(d => d.UltimaFase == "Campeao").Id);
        Assert.Equal("Grupos", ctx.Duplas.Single(d => d.Id == a).UltimaFase);
        Assert.Equal(3, ctx.Duplas.Count());       // a dupla é a inscrição: ninguém some
    }

    [Theory]
    [InlineData("Agendada")]
    [InlineData("AoVivo")]
    public async Task De_duplas_a_correcao_que_desfaz_o_empate_tira_o_desempate_que_ninguem_jogou(string situacao)
    {
        var (ctx, torneio, org, a, b, c) = await DeDuplasAsync(desempate: true);
        using var _ = ctx;
        await PlacarAsync(ctx, org, a, b, 6, 4);
        await PlacarAsync(ctx, org, a, c, 4, 2);
        await PlacarAsync(ctx, org, b, c, 6, 3);   // A 10, B 10
        var decisao = ctx.Partidas.Single(p => p.Fase == TabelaDoAmericano.FaseDesempate);
        decisao.Status = situacao;
        ctx.SaveChanges();
        ctx.ChangeTracker.Clear();

        await PlacarAsync(ctx, org, a, c, 5, 2);   // A 11

        if (situacao == "Agendada")
        {
            Assert.False(ctx.Partidas.Any(p => p.Fase == TabelaDoAmericano.FaseDesempate));
            Assert.Equal(a, ctx.Duplas.Single(d => d.UltimaFase == "Campeao").Id);
        }
        else
        {
            // Já em quadra: não se apaga jogo por baixo de quem está jogando.
            Assert.True(ctx.Partidas.Any(p => p.Fase == TabelaDoAmericano.FaseDesempate));
        }
    }
}
