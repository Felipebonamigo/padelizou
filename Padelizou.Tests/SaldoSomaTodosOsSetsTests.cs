using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using padelizou.Models;

namespace Padelizou.Tests;

// 🗣️ Felipe, 26/12/2026: "Pode fazer" — o saldo do grupo em jogo de vários sets soma os games de
// TODOS os sets. Até aqui contava só o último, que é o que sobra nos contadores da partida.
public class SaldoSomaTodosOsSetsTests
{
    private static Dupla D(int id) => new() { Id = id, Grupo = "A" };

    private static Partida Jogo(int d1, int d2, string? sets, int g1, int g2, int s1, int s2) => new()
    {
        Dupla1Id = d1, Dupla2Id = d2, PlacarDosSets = sets, GamesDupla1 = g1, GamesDupla2 = g2,
        SetsDupla1 = s1, SetsDupla2 = s2, Fase = "Fase de Grupos", Status = "Finalizada",
    };

    [Theory]
    [InlineData("6-3 6-4", 6, 4, 2, 0, 12, 7)]
    [InlineData("6-3 4-6 6-2", 6, 2, 2, 1, 16, 11)]
    [InlineData("6-3 4-6 [10-8]", 0, 0, 2, 1, 10, 9)]   // super tie-break decide o jogo, não é game
    [InlineData(null, 6, 4, 2, 0, 6, 4)]                // jogo antigo: só existe o último set
    [InlineData(null, 9, 4, 0, 0, 9, 4)]                // jogo de um set não muda
    public void Games_do_jogo_somam_os_sets(string? sets, int g1, int g2, int s1, int s2, int pro, int contra)
    {
        var tabela = ClassificacaoDeGrupos.Ordenar(
            [D(1), D(2)], [Jogo(1, 2, sets, g1, g2, s1, s2)], new Dictionary<int, int>());

        var vencedora = tabela.Single(l => l.Dupla.Id == 1);
        Assert.Equal((1, pro, contra, pro - contra),
            (vencedora.Vitorias, vencedora.GamesPro, vencedora.GamesContra, vencedora.Saldo));
        Assert.Equal(contra - pro, tabela.Single(l => l.Dupla.Id == 2).Saldo);
    }

    // Três duplas com 1 vitória: pelo último set a 1 passava; somando os sets, passa a 3.
    [Fact]
    public void O_primeiro_do_grupo_sai_da_soma()
    {
        var jogos = new[]
        {
            Jogo(1, 2, "7-6 6-0", 6, 0, 2, 0),
            Jogo(2, 3, "6-4 6-4", 6, 4, 2, 0),
            Jogo(3, 1, "6-0 6-4", 6, 4, 2, 0),
        };
        Assert.Equal(3, ClassificacaoDeGrupos.Ordenar([D(1), D(2), D(3)], jogos, new Dictionary<int, int>())[0].Dupla.Id);
    }

    // AS TRÊS TELAS, UMA RÉGUA. A página do torneio parava no saldo (sem confronto direto) e a de
    // Classificação contava vitória pelos games do último set: 0 x 0 num super tie-break.
    private static (int Torneio, int Categoria, int Org, int[] Duplas) Grupo(DbPadelContext ctx)
    {
        var torneio = new Torneio { Nome = "Dos Sets", Codigo = "SET01", Status = "Fase de Grupos", GamesFaseGrupos = 6, SetsFaseGrupos = 2 };
        var categoria = new Categoria { Nome = "Times", Codigo = "TIMES", Torneio = torneio, DeTimes = true, QuantidadeGrupos = 1 };
        var org = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        ctx.AddRange(torneio, categoria, org);
        ctx.SaveChanges();
        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = org.Id });
        var grupo = new GrupoTorneio { Nome = "A", CategoriaId = categoria.Id };
        ctx.Add(grupo);
        ctx.SaveChanges();
        var duplas = new[] { "Alfa", "Beta", "Gama" }.Select(n => new Dupla
            { CategoriaId = categoria.Id, Jogador1Id = org.Id, NomeTime = n, Grupo = "A", GrupoTorneioId = grupo.Id }).ToArray();
        ctx.AddRange(duplas);
        ctx.SaveChanges();

        // Uma vitória cada: Alfa +3, Beta −1, Gama −2. A Gama venceu a Beta no super tie-break.
        void Jogou(int d1, int d2, string sets, int g1, int g2, int s1, int s2)
        {
            var jogo = Jogo(duplas[d1].Id, duplas[d2].Id, sets, g1, g2, s1, s2);
            (jogo.TorneioId, jogo.CategoriaId, jogo.Codigo) = (torneio.Id, categoria.Id, $"J{d1}{d2}");
            jogo.VencedorId = s1 > s2 ? jogo.Dupla1Id : jogo.Dupla2Id;
            ctx.Add(jogo);
        }
        Jogou(0, 2, "6-4 6-3", 6, 3, 2, 0);          // Alfa +5
        Jogou(2, 1, "6-1 4-6 [10-8]", 0, 0, 2, 1);   // Gama +3
        Jogou(1, 0, "6-4 5-7 7-5", 7, 5, 2, 1);      // Beta +2
        ctx.SaveChanges();
        return (torneio.Id, categoria.Id, org.Id, duplas.Select(d => d.Id).ToArray());
    }

    [Fact]
    public async Task Pagina_do_torneio_ordena_pela_regua_que_monta_a_chave()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org, d) = Grupo(ctx);
        var tela = (Microsoft.AspNetCore.Mvc.ViewResult)await TestInfra.NovoTorneiosController(ctx, org).Details(torneio, null, null);

        var naTela = ((Torneio)tela.Model!).Categorias.Single().GruposTorneio.Single().Duplas.ToList();
        var oficial = ClassificacaoDeGrupos.Ordenar(naTela, ctx.Partidas.ToList(), ClassificacaoDeGrupos.SemPontos);
        Assert.Equal(oficial.Select(l => (l.Dupla.Id, l.Saldo)), naTela.Select(x => (x.Id, x.SaldoGames)));
        Assert.Equal([3, -1, -2], naTela.Select(x => x.SaldoGames));
    }

    [Fact]
    public async Task Pagina_de_classificacao_conta_a_vitoria_no_super_tie_break()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org, _) = Grupo(ctx);
        var tela = (Microsoft.AspNetCore.Mvc.ViewResult)await TestInfra.NovoTorneiosController(ctx, org).Classificacao(torneio, categoria);

        var linhas = ((Dictionary<string, List<ClassificacaoGrupoViewModel>>)tela.Model!)["A"];
        Assert.All(linhas, l => Assert.Equal((2, 1, 1), (l.JogosJogados, l.Vitorias, l.Derrotas)));
        Assert.Equal([3, -1, -2], linhas.Select(l => l.SaldoGames));
    }

    // Empate em vitórias e saldo entre DUAS: passa quem venceu o confronto (05/12/2026). A página do
    // torneio parava no saldo e mostrava a outra em 2º, enquanto a chave levava a certa.
    [Fact]
    public async Task Pagina_do_torneio_aplica_o_confronto_direto()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org, d) = Grupo(ctx);
        foreach (var jogo in ctx.Partidas.ToList())
        {
            var (g1, g2) = jogo.Codigo switch { "J02" => (9, 4), "J21" => (9, 6), _ => (9, 8) };
            (jogo.PlacarDosSets, jogo.SetsDupla1, jogo.SetsDupla2) = (null, null, null);
            (jogo.GamesDupla1, jogo.GamesDupla2, jogo.VencedorId) = (g1, g2, jogo.Dupla1Id);
        }
        ctx.SaveChanges();
        var tela = (Microsoft.AspNetCore.Mvc.ViewResult)await TestInfra.NovoTorneiosController(ctx, org).Details(torneio, null, null);

        // Alfa +4, Beta −2, Gama −2: a Gama ganhou da Beta.
        Assert.Equal([d[0], d[2], d[1]],
            ((Torneio)tela.Model!).Categorias.Single().GruposTorneio.Single().Duplas.Select(x => x.Id));
    }

    // "O que cada um precisa" promete placar de UM set; com a soma, essa promessa não vale mais.
    [Fact]
    public void O_painel_do_que_falta_nao_promete_placar_em_jogo_de_varios_sets()
    {
        var jogos = new[]
        {
            Jogo(1, 2, "6-3 6-4", 6, 4, 2, 0),
            Jogo(2, 3, "6-3 6-4", 6, 4, 2, 0),
            new Partida { Dupla1Id = 1, Dupla2Id = 3, Fase = "Fase de Grupos", Status = "Agendada" },
        };
        Assert.Null(OQuePrecisaParaClassificar.Montar([D(1), D(2), D(3)], jogos, 1,
            new FormatoDaPartida.Formato(2, 6), new Dictionary<int, int>()));
    }
}
