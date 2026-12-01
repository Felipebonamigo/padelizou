using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// CATEGORIA COM REGRA PRÓPRIA — PR 4: A TELA (01/12/2026). O organizador liga, na linha da categoria
// da gestão, o "todos contra todos", a pontuação por fase, o "fora do ranking" e as faixas de horário.
public class TelaDaRegraPropriaTests
{
    private static (DbPadelContext Ctx, Torneio T, Categoria C, Jogador Org) Montar(int duplas = 0)
    {
        var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, duplas, status: "Inscrições Abertas");
        t.DataInicio = new DateTime(2026, 12, 4, 18, 0, 0);
        t.DataFim = new DateTime(2026, 12, 6);
        ctx.SaveChanges();
        return (ctx, t, c, org);
    }

    private static Task<IActionResult> Salvar(DbPadelContext ctx, int jogadorId, int categoriaId,
        bool todosContraTodos = false, bool foraDoRanking = false,
        int? setsGrupos = null, int? gamesGrupos = null, int? tbGrupos = null,
        int? setsMataMata = null, int? gamesMataMata = null, int? tbMataMata = null,
        int? setsFinal = null, int? gamesFinal = null, int? tbFinal = null,
        DateTime[]? faixaDia = null, TimeSpan?[]? faixaDe = null, TimeSpan?[]? faixaAte = null) =>
        TestInfra.NovoTorneiosController(ctx, jogadorId).SalvarRegraPropria(categoriaId, todosContraTodos, foraDoRanking,
            setsGrupos, gamesGrupos, tbGrupos, setsMataMata, gamesMataMata, tbMataMata, setsFinal, gamesFinal, tbFinal,
            faixaDia ?? Array.Empty<DateTime>(), faixaDe ?? Array.Empty<TimeSpan?>(), faixaAte ?? Array.Empty<TimeSpan?>());

    [Fact]
    public async Task O_organizador_grava_a_regra_inteira()
    {
        var (ctx, _, c, org) = Montar();
        using var _c = ctx;

        await Salvar(ctx, org.Id, c.Id, todosContraTodos: true, foraDoRanking: true,
            setsGrupos: 1, gamesGrupos: 4, tbGrupos: 7, setsFinal: 1, gamesFinal: 6, tbFinal: 10,
            faixaDia: new[] { new DateTime(2026, 12, 5) }, faixaDe: new TimeSpan?[] { new(20, 0, 0) }, faixaAte: new TimeSpan?[] { new(23, 0, 0) });

        var lida = await ctx.Categorias.AsNoTracking().FirstAsync(x => x.Id == c.Id);
        Assert.True(lida.TodosContraTodos);
        Assert.True(lida.ForaDoRanking);
        Assert.Equal((1, 4, 7), (lida.SetsGruposProprio, lida.GamesGruposProprio, lida.PontosTieBreakGruposProprio));
        Assert.Null(lida.GamesMataMataProprio);
        Assert.Equal((1, 6, 10), (lida.SetsFinalProprio, lida.GamesFinalProprio, lida.PontosTieBreakFinalProprio));
        Assert.Equal("2026-12-05T20:00/2026-12-05T23:00", lida.HorariosPreferidos);
    }

    [Fact]
    public async Task Games_vazio_desliga_o_bloco_e_valor_absurdo_e_recusado()
    {
        var (ctx, _, c, org) = Montar();
        using var _c = ctx;

        await Salvar(ctx, org.Id, c.Id, setsGrupos: 1, gamesGrupos: 99);
        Assert.Null((await ctx.Categorias.AsNoTracking().FirstAsync(x => x.Id == c.Id)).GamesGruposProprio);

        await Salvar(ctx, org.Id, c.Id, setsGrupos: 9, gamesGrupos: 4);
        Assert.Null((await ctx.Categorias.AsNoTracking().FirstAsync(x => x.Id == c.Id)).GamesGruposProprio);
    }

    [Fact]
    public async Task Faixa_com_fim_antes_do_inicio_e_recusada()
    {
        var (ctx, _, c, org) = Montar();
        using var _c = ctx;

        await Salvar(ctx, org.Id, c.Id,
            faixaDia: new[] { new DateTime(2026, 12, 5) }, faixaDe: new TimeSpan?[] { new(23, 0, 0) }, faixaAte: new TimeSpan?[] { new(20, 0, 0) });

        Assert.Null((await ctx.Categorias.AsNoTracking().FirstAsync(x => x.Id == c.Id)).HorariosPreferidos);
    }

    // Trocar o formato ou o ranking depois do sorteio desmancharia jogo e ponto já aplicado.
    [Fact]
    public async Task Depois_do_sorteio_formato_e_ranking_nao_mudam_mas_a_pontuacao_muda()
    {
        var (ctx, t, c, org) = Montar(duplas: 3);
        using var _c = ctx;
        ctx.Partidas.Add(new Partida { TorneioId = t.Id, CategoriaId = c.Id, Fase = "Grupo A", Codigo = "P1", Status = "Agendada",
            Dupla1Id = ctx.Duplas.First().Id, Dupla2Id = ctx.Duplas.OrderBy(d => d.Id).Last().Id });
        ctx.SaveChanges();

        await Salvar(ctx, org.Id, c.Id, todosContraTodos: true, foraDoRanking: true, setsGrupos: 1, gamesGrupos: 4);

        var lida = await ctx.Categorias.AsNoTracking().FirstAsync(x => x.Id == c.Id);
        Assert.False(lida.TodosContraTodos);
        Assert.False(lida.ForaDoRanking);
        Assert.Equal(4, lida.GamesGruposProprio);
    }

    [Fact]
    public async Task Quem_nao_organiza_nao_mexe()
    {
        var (ctx, _, c, _) = Montar();
        using var _c = ctx;
        var intruso = TestInfra.NovoJogador(77);
        ctx.Jogadores.Add(intruso);
        ctx.SaveChanges();

        Assert.IsType<ForbidResult>(await Salvar(ctx, intruso.Id, c.Id, todosContraTodos: true));
        Assert.False((await ctx.Categorias.AsNoTracking().FirstAsync(x => x.Id == c.Id)).TodosContraTodos);
    }

    [Fact]
    public void A_linha_da_categoria_tem_a_regra_propria_recolhida()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var raiz = dir?.FullName ?? throw new DirectoryNotFoundException();
        var view = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(raiz, "Padelizou", "Views", "Torneios", "Details.cshtml")));

        int i = view.IndexOf("<details class=\"pdz-regra-propria", StringComparison.Ordinal);
        Assert.True(i >= 0, "não achei a regra própria na linha da categoria");
        Assert.DoesNotContain(" open", view.Substring(i, view.IndexOf('\n', i) - i));
        var bloco = view.Substring(i, view.IndexOf("</details>", i, StringComparison.Ordinal) - i);
        foreach (var campo in new[] { "asp-action=\"SalvarRegraPropria\"", "name=\"todosContraTodos\"", "name=\"foraDoRanking\"",
                                      "name=\"gamesGrupos\"", "name=\"gamesMataMata\"", "name=\"gamesFinal\"", "name=\"faixaDia\"" })
            Assert.Contains(campo, bloco);
        // O nome próprio não fica mais preso a torneio fora do ranking.
        Assert.DoesNotContain("@if (Model.ForaDoRanking)\n                    {\n                        <form asp-controller=\"Torneios\" asp-action=\"AdicionarCategoriaComNomeProprio\"", view);
    }
}
