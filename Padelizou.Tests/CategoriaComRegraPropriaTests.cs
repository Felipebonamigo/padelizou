using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// CATEGORIA COM REGRA PRÓPRIA — PR 1: PONTUAÇÃO POR FASE E FORA DO RANKING (01/12/2026).
// 🗣️ Felipe: *"Professor e Aluno" e "Professor e Presidente" [...] como se fosse um torneio à
// parte [...] o número de games e sets será específico para essa categoria*. Decisões: pontuação
// por fase como a do torneio; a categoria não conta pro ranking.
public class CategoriaComRegraPropriaTests
{
    private static Torneio Torneio() => new()
    {
        Id = 1, Nome = "T", Codigo = "T",
        SetsFaseGrupos = 1, GamesFaseGrupos = 9, PontosTieBreakGrupos = 7,
        SetsFaseMataMata = 1, GamesFaseMataMata = 9,
        SetsFaseFinal = 3, GamesFaseFinal = 6,
    };

    private static Categoria Festiva() => new()
    {
        Id = 10, TorneioId = 1, Nome = "Professor e Aluno", Codigo = "PA",
        SetsGruposProprio = 1, GamesGruposProprio = 4, PontosTieBreakGruposProprio = 7,
        SetsFinalProprio = 1, GamesFinalProprio = 6, PontosTieBreakFinalProprio = 10,
    };

    private static Partida Jogo(Categoria c, string fase) =>
        new() { Id = 1, CategoriaId = c.Id, Categoria = c, Fase = fase, TorneioId = 1 };

    [Fact]
    public void Os_grupos_da_categoria_seguem_a_regra_dela()
    {
        var f = FormatoDaPartida.De(Torneio(), Jogo(Festiva(), "Grupo A"));
        Assert.Equal((1, 4, 7), (f.Sets, f.Games, f.PontosTieBreak));
    }

    [Fact]
    public void A_final_da_categoria_segue_o_bloco_de_final_dela()
    {
        var f = FormatoDaPartida.De(Torneio(), Jogo(Festiva(), "Final"));
        Assert.Equal((1, 6, 10), (f.Sets, f.Games, f.PontosTieBreak));
    }

    [Fact]
    public void Bloco_vazio_na_categoria_segue_o_torneio()
    {
        // Sem regra própria de mata-mata: Quartas e Semifinal são as do torneio.
        Assert.Equal(9, FormatoDaPartida.De(Torneio(), Jogo(Festiva(), "Quartas de Final")).Games);
        Assert.Equal((3, 6), (FormatoDaPartida.De(Torneio(), Jogo(Festiva(), "Semifinal")).Sets,
                              FormatoDaPartida.De(Torneio(), Jogo(Festiva(), "Semifinal")).Games));
    }

    [Fact]
    public void Categoria_comum_nao_muda_nada()
    {
        var comum = new Categoria { Id = 11, TorneioId = 1, Nome = "4ª", Codigo = "4" };
        Assert.Equal(9, FormatoDaPartida.De(Torneio(), Jogo(comum, "Grupo A")).Games);
    }

    [Fact]
    public void O_formato_trocado_no_jogo_ainda_ganha_da_categoria()
    {
        var jogo = Jogo(Festiva(), "Grupo A");
        jogo.GamesDoJogo = 9;
        jogo.SetsDoJogo = 1;
        Assert.Equal(9, FormatoDaPartida.De(Torneio(), jogo).Games);
    }

    // ⚠️ O jogo lido do banco SEM Include de categoria tem que trazer a regra dela — senão a Mesa
    // deixaria marcar até 9 calada numa categoria de 4 games (o defeito que FormatoDaPartida nasceu
    // pra matar). Quem garante é o AutoInclude de Partida.Categoria.
    [Fact]
    public async Task Jogo_lido_do_banco_traz_a_categoria_sozinho()
    {
        using var ctx = TestInfra.NovoContexto();
        var t = Torneio();
        var c = Festiva();
        ctx.Torneios.Add(t);
        ctx.Categorias.Add(c);
        ctx.Partidas.Add(new Partida { Id = 1, CategoriaId = c.Id, TorneioId = t.Id, Fase = "Grupo A", Codigo = "P1", Status = "Agendada", Dupla1Id = 1, Dupla2Id = 2 });
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var lido = await ctx.Partidas.FirstAsync(p => p.Id == 1);
        var torneio = await ctx.Torneios.FirstAsync(x => x.Id == 1);

        Assert.Equal(4, FormatoDaPartida.De(torneio, lido).Games);
    }

    [Fact]
    public void Categoria_fora_do_ranking_nao_conta()
    {
        var c = Festiva();
        c.ForaDoRanking = true;
        c.Torneio = Torneio();

        Assert.False(EstatisticasService.CategoriaContaNoRanking(c));
        Assert.False(EstatisticasService.DuplaContaNoRanking.Compile()(new Dupla { Categoria = c }));
        c.ForaDoRanking = false;
        Assert.True(EstatisticasService.CategoriaContaNoRanking(c));
    }
}
