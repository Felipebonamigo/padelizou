using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Xunit;

namespace Padelizou.Tests;

// O ORGANIZADOR ALTERA A DUPLA DEPOIS DE ENCERRAR AS INSCRIÇÕES (02/12/2026) — parte 1 de 3.
// 🗣️ Felipe: *"depois que encerrar as inscrições os organizadores podem modificar impedimentos, trocar
// duplas, remover duplas, adicionar duplas"* e, com o print da aba Inscritos: *"permita também que o
// organizador possa remover o inscrito que quiser aqui, ou colocar em outra categoria, ou trocar o
// parceiro também, mas deixe isso minimizado com um botão de 'alterar/excluir essa dupla'"*.
// Regras dele: excluir só ANTES de começar os jogos; mudar de categoria só antes do sorteio. Depois do
// sorteio, adicionar/excluir refaz o chaveamento da categoria (parte 2) e o impedimento tenta trocar só os
// jogos da dupla (parte 3).
public class OrganizadorAlteraDuplaTests
{
    private static (DbPadelContext Ctx, Torneio T, Categoria C, Jogador Org) Encerrado(int duplas = 4)
    {
        var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, duplas, status: "Chaves em Sorteio");   // inscrições encerradas
        return (ctx, t, c, org);
    }

    [Fact]
    public async Task Com_as_inscricoes_encerradas_e_sem_sorteio_o_organizador_exclui()
    {
        var (ctx, t, c, org) = Encerrado();
        using var _c = ctx;
        var alvo = ctx.Duplas.First(d => d.CategoriaId == c.Id);

        await TestInfra.NovoTorneiosController(ctx, org.Id).RemoverDupla(alvo.Id);

        Assert.False(await ctx.Duplas.AnyAsync(d => d.Id == alvo.Id));
    }

    [Fact]
    public async Task Depois_do_sorteio_excluir_nao_acontece_por_esta_porta()
    {
        var (ctx, t, c, org) = Encerrado();
        using var _c = ctx;
        var duplas = ctx.Duplas.Where(d => d.CategoriaId == c.Id).ToList();
        ctx.Partidas.Add(new Partida { TorneioId = t.Id, CategoriaId = c.Id, Fase = "Grupo A", Codigo = "P1", Status = "Agendada",
            Dupla1Id = duplas[0].Id, Dupla2Id = duplas[1].Id });
        ctx.SaveChanges();

        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);
        await controller.RemoverDupla(duplas[0].Id);

        Assert.True(await ctx.Duplas.AnyAsync(d => d.Id == duplas[0].Id));
        Assert.NotNull(controller.TempData["Erro"]);
    }

    [Fact]
    public async Task Com_as_inscricoes_encerradas_o_organizador_inscreve_uma_dupla()
    {
        var (ctx, t, c, org) = Encerrado(duplas: 0);
        using var _c = ctx;
        var a = TestInfra.NovoJogador(81); a.Cpf = "11144477735"; a.Nome = "Felipe Bonamigo";
        var b = TestInfra.NovoJogador(82); b.Cpf = "52998224725"; b.Nome = "Maickel Klein";
        ctx.Jogadores.AddRange(a, b);
        await ctx.SaveChangesAsync();

        await TestInfra.NovoDuplasController(ctx, org.Id).Create(
            torneioId: t.Id, categoriaId: c.Id,
            nome1: a.Nome, cpf1: a.Cpf, celular1: null, cidade1: null, estado1: null,
            nome2: b.Nome, cpf2: b.Cpf, celular2: null, cidade2: null, estado2: null,
            impQuintaNoite: false, impSextaNoite: false, impSabadoManha: false, impSabadoTarde: false);

        Assert.True(await ctx.Duplas.AnyAsync(d => d.CategoriaId == c.Id && d.Jogador1Id == a.Id));
    }

    [Fact]
    public async Task Com_as_inscricoes_encerradas_o_jogador_continua_sem_poder_se_inscrever()
    {
        var (ctx, t, c, _) = Encerrado(duplas: 0);
        using var _c = ctx;
        var a = TestInfra.NovoJogador(81); a.Cpf = "11144477735"; a.Nome = "Felipe Bonamigo";
        var b = TestInfra.NovoJogador(82); b.Cpf = "52998224725"; b.Nome = "Maickel Klein";
        ctx.Jogadores.AddRange(a, b);
        await ctx.SaveChangesAsync();

        await TestInfra.NovoDuplasController(ctx, a.Id).Create(
            torneioId: t.Id, categoriaId: c.Id,
            nome1: a.Nome, cpf1: a.Cpf, celular1: null, cidade1: null, estado1: null,
            nome2: b.Nome, cpf2: b.Cpf, celular2: null, cidade2: null, estado2: null,
            impQuintaNoite: false, impSextaNoite: false, impSabadoManha: false, impSabadoTarde: false);

        Assert.False(await ctx.Duplas.AnyAsync(d => d.CategoriaId == c.Id));
    }

    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Details.cshtml")));
    }

    [Fact]
    public void O_card_do_inscrito_tem_o_alterar_excluir_recolhido_so_pra_quem_organiza()
    {
        var t = Tela();
        int i = t.IndexOf("<details class=\"pdz-alterar-dupla", StringComparison.Ordinal);
        Assert.True(i >= 0, "não achei o 'Alterar/excluir esta dupla' no card do inscrito");
        Assert.DoesNotContain(" open", t.Substring(i, t.IndexOf('\n', i) - i));
        // Dentro da aba Inscritos, e não no Gerenciar.
        Assert.True(i > t.IndexOf("id=\"inscritos\"", StringComparison.Ordinal) && i < t.IndexOf("id=\"inscricao\"", StringComparison.Ordinal));
        // Atrás do portão de quem gerencia.
        int gate = t.LastIndexOf("ViewBag.PodeGerenciar == true", i, StringComparison.Ordinal);
        Assert.True(gate >= 0 && i - gate < 1500);
        var bloco = t.Substring(i, t.IndexOf("data-fim-alterar-dupla", i, StringComparison.Ordinal) - i);
        foreach (var acao in new[] { "asp-action=\"RemoverDupla\"", "asp-action=\"TrocarCategoriaDupla\"",
                                     "asp-action=\"TrocarParceiro\"", "asp-action=\"AlterarImpedimentoOrganizador\"" })
            Assert.Contains(acao, bloco);
        Assert.Contains("Alterar/excluir esta dupla", bloco);
    }

    [Fact]
    public void A_aba_de_inscricao_aparece_pro_organizador_com_as_inscricoes_encerradas()
    {
        var t = Tela();
        int aba = t.IndexOf("id=\"inscricao-tab\"", StringComparison.Ordinal);
        int gate = t.LastIndexOf("@if (", aba, StringComparison.Ordinal);
        Assert.Contains("ViewBag.OrganizadorPodeInscrever", t.Substring(gate, aba - gate));
    }
}
