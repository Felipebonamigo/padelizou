using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Tests;

// UMA CONTA SÓ POR INSCRIÇÃO (26/12/2026). O que entrou pelo app, as marcas por jogador e o "pago" da
// dupla ficavam em três lugares que não se somavam: João acertado por fora e Pedro pago pelo app davam
// "não paga"; Pedro pago pelo app e "a dupla pagou" davam "falta R$ 125" pros dois.
//
// 🗣️ Felipe: "Sim, pode começar a parte 2 e mostrar 'falta R$ 125'".
public class UmaContaPorInscricaoTests
{
    private sealed record Cena(DbPadelContext Ctx, Torneio Torneio, Dupla Dupla, Jogador Joao, Jogador Pedro, int Org);

    private static Cena Montar(string formaPagamento = FormaDePagamentoDoTorneio.TodasAsFormas, bool comParceiro = true)
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.PrecoInscricao = 125m;
        torneio.FormaPagamento = formaPagamento;
        torneio.PagamentoObrigatorioNaInscricao = false;
        torneio.PermiteMultiplasCategorias = true;
        torneio.DataInicio = DateTime.Today.AddDays(20);
        var joao = new Jogador { Nome = "João Silva", Cpf = "11144477735", Celular = "51999990001" };
        var pedro = new Jogador { Nome = "Pedro Souza", Cpf = "22255588846", Celular = "51999990002" };
        ctx.Jogadores.AddRange(joao, pedro);
        ctx.SaveChanges();
        var dupla = new Dupla
        {
            CategoriaId = categoria.Id, Jogador1Id = joao.Id, Jogador2Id = comParceiro ? pedro.Id : null,
            ValorInscricao = comParceiro ? 250m : 125m, Codigo = "D1",
        };
        ctx.Duplas.Add(dupla);
        ctx.SaveChanges();
        return new Cena(ctx, torneio, dupla, joao, pedro, org.Id);
    }

    private static Pagamento PeloApp(Cena c, Jogador quem, decimal valor, Dupla? dupla = null)
    {
        var alvo = dupla ?? c.Dupla;
        var p = new Pagamento
        {
            Tipo = "TorneioPagarDepois", TorneioId = c.Torneio.Id, JogadorId = quem.Id, Valor = valor, ValorRepasse = valor,
            Status = "Confirmado", ReferenciaId = alvo.Id,
            DadosInscricao = JsonSerializer.Serialize(new DadosPagamentoDeInscricao(c.Torneio.Id, alvo.Id, null)),
        };
        c.Ctx.Pagamentos.Add(p);
        c.Ctx.SaveChanges();
        return p;
    }

    private static async Task<List<InscricaoNaoPagaVM>> FaixaAsync(Cena c, Jogador quem)
    {
        var pagamentos = Substitute.For<IPagamentoInscricaoService>();
        pagamentos.PodeCobrar(Arg.Any<Torneio>(), Arg.Any<Jogador?>()).Returns(true);
        var controller = TestInfra.NovoTorneiosController(c.Ctx, quem.Id, pagamentos);
        await controller.Details(c.Torneio.Id, null, null);
        return controller.ViewBag.MinhasInscricoesNaoPagas as List<InscricaoNaoPagaVM> ?? [];
    }

    // ── os dois casos do desenho ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Um_por_fora_e_o_outro_pelo_app_quita_a_dupla()
    {
        var c = Montar();
        await TestInfra.NovoTorneiosController(c.Ctx, c.Org).AlternarPagamentoJogador(c.Dupla.Id, c.Joao.Id);

        // Antes de o Pedro pagar, a faixa dele já pede só o que falta.
        Assert.Equal(125m, Assert.Single(await FaixaAsync(c, c.Pedro)).Falta);

        await TestInfra.ConfirmarPagamentoDeInscricaoAsync(c.Ctx, c.Torneio, c.Pedro, c.Dupla.Id, 125m);

        Assert.True(c.Dupla.Pago);
        Assert.Empty(await FaixaAsync(c, c.Joao));
    }

    [Fact]
    public async Task Metade_pelo_app_e_a_dupla_pagou_nao_cobra_de_novo()
    {
        var c = Montar();
        await TestInfra.ConfirmarPagamentoDeInscricaoAsync(c.Ctx, c.Torneio, c.Pedro, c.Dupla.Id, 125m);
        await TestInfra.NovoTorneiosController(c.Ctx, c.Org).AlternarPagamentoDupla(c.Dupla.Id);

        Assert.True(c.Dupla.Pago);
        Assert.Empty(await FaixaAsync(c, c.Joao));
        Assert.Empty(await FaixaAsync(c, c.Pedro));

        var pagamentos = Substitute.For<IPagamentoInscricaoService>();
        pagamentos.PodeCobrar(Arg.Any<Torneio>(), Arg.Any<Jogador?>()).Returns(true);
        var controller = TestInfra.NovoTorneiosController(c.Ctx, c.Joao.Id, pagamentos);
        await controller.PagarInscricao(c.Torneio.Id, c.Dupla.Id, null, null, null);
        Assert.Contains("já", controller.TempData["Erro"]?.ToString());
        await pagamentos.DidNotReceiveWithAnyArgs().IniciarCobrancaDeInscricaoAsync(default!, default!, default!, default, default, default!);
    }

    [Fact]
    public async Task Paga_inteira_pelo_app_nao_se_desmarca_na_mao()
    {
        var c = Montar();
        await TestInfra.ConfirmarPagamentoDeInscricaoAsync(c.Ctx, c.Torneio, c.Pedro, c.Dupla.Id, 250m);

        var controller = TestInfra.NovoTorneiosController(c.Ctx, c.Org);
        await controller.AlternarPagamentoDupla(c.Dupla.Id);
        Assert.Contains("pelo app", controller.TempData["Erro"]?.ToString());
        await controller.AlternarPagamentoJogador(c.Dupla.Id, c.Joao.Id);

        Assert.True(c.Dupla.Pago);
    }

    // ── a dupla que se forma ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]    // pago pelo app
    [InlineData(false)]   // marcado por quem organiza
    public async Task Parceiro_entra_e_falta_a_parte_dele(bool peloApp)
    {
        var c = Montar(comParceiro: false);
        c.Dupla.Pago = true;
        c.Dupla.PagoEm = DateTime.Now;
        if (peloApp) PeloApp(c, c.Joao, 125m);
        await c.Ctx.SaveChangesAsync();

        var controller = TestInfra.NovoDuplasController(c.Ctx, c.Joao.Id);
        await controller.TrocarParceiro(c.Dupla.Id, c.Pedro.Cpf, null);
        Assert.Null(controller.TempData["Erro"]);

        Assert.False(c.Dupla.Pago);
        var faixa = Assert.Single(await FaixaAsync(c, c.Pedro));
        Assert.Equal((250m, 125m, 125m), (faixa.Valor, faixa.JaPago, faixa.Falta));
    }

    [Theory]
    [InlineData(true, false, 125)]
    [InlineData(false, true, 125)]
    [InlineData(true, true, 0)]
    public async Task Dois_sozinhos_viram_dupla_e_falta_quem_nao_pagou(bool joaoPagou, bool pedroPagou, int falta)
    {
        var c = Montar(comParceiro: false);
        c.Dupla.Pago = joaoPagou;
        var doPedro = new Dupla { CategoriaId = c.Dupla.CategoriaId, Jogador1Id = c.Pedro.Id, ValorInscricao = 125m, Pago = pedroPagou, Codigo = "D2" };
        c.Ctx.Duplas.Add(doPedro);
        await c.Ctx.SaveChangesAsync();
        if (pedroPagou) PeloApp(c, c.Pedro, 125m, doPedro);

        var controller = TestInfra.NovoDuplasController(c.Ctx, c.Joao.Id);
        await controller.TrocarParceiro(c.Dupla.Id, c.Pedro.Cpf, null, juntarComInscricaoSolo: true);

        Assert.Equal(falta == 0, c.Dupla.Pago);
        Assert.Equal(falta, (await FaixaAsync(c, c.Joao)).Sum(f => f.Falta));
        if (falta > 0 && pedroPagou) Assert.Contains($"falta {125m:C}", controller.TempData["Sucesso"]?.ToString());
    }

    // Quem pagou ficou com o combinado (18/11/2026): o preço que subiu depois não volta pra ele.
    [Fact]
    public async Task Quem_pagou_no_preco_antigo_nao_deve_a_diferenca()
    {
        var c = Montar(comParceiro: false);
        var doPedro = new Dupla { CategoriaId = c.Dupla.CategoriaId, Jogador1Id = c.Pedro.Id, ValorInscricao = 100m, Pago = true, Codigo = "D2" };
        c.Ctx.Duplas.Add(doPedro);
        await c.Ctx.SaveChangesAsync();
        PeloApp(c, c.Pedro, 100m, doPedro);

        await TestInfra.NovoDuplasController(c.Ctx, c.Joao.Id).TrocarParceiro(c.Dupla.Id, c.Pedro.Cpf, null, juntarComInscricaoSolo: true);

        Assert.Equal(125m, Assert.Single(await FaixaAsync(c, c.Joao)).Falta);
    }

    [Fact]
    public async Task Trocar_o_parceiro_de_dupla_quitada_mantem_a_dupla_quitada()
    {
        var c = Montar();
        var organizador = TestInfra.NovoTorneiosController(c.Ctx, c.Org);
        await TestInfra.ConfirmarPagamentoDeInscricaoAsync(c.Ctx, c.Torneio, c.Joao, c.Dupla.Id, 125m);
        await organizador.AlternarPagamentoJogador(c.Dupla.Id, c.Pedro.Id);
        Assert.True(c.Dupla.Pago);
        var caio = new Jogador { Nome = "Caio Lima", Cpf = "52998224725" };
        c.Ctx.Jogadores.Add(caio);
        await c.Ctx.SaveChangesAsync();

        await TestInfra.NovoDuplasController(c.Ctx, c.Joao.Id).TrocarParceiro(c.Dupla.Id, caio.Cpf, null);

        Assert.Equal(caio.Id, c.Dupla.Jogador2Id);
        Assert.True(c.Dupla.Pago);
        Assert.Empty(await FaixaAsync(c, c.Joao));
    }

    // ── o dinheiro que volta ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Estorno_de_um_deixa_o_outro_pago()
    {
        var c = Montar();
        await TestInfra.NovoTorneiosController(c.Ctx, c.Org).AlternarPagamentoJogador(c.Dupla.Id, c.Joao.Id);
        await TestInfra.ConfirmarPagamentoDeInscricaoAsync(c.Ctx, c.Torneio, c.Pedro, c.Dupla.Id, 125m);
        var pagamento = await c.Ctx.Pagamentos.SingleAsync();
        pagamento.Status = "Estornado";
        await c.Ctx.SaveChangesAsync();

        await TestInfra.ServicoDePagamentos(c.Ctx).DesfazerAsync(pagamento);

        Assert.False(c.Dupla.Pago);
        Assert.Equal(125m, Assert.Single(await FaixaAsync(c, c.Pedro)).Falta);
    }

    // Pago duas vezes, por fora e pelo app: devolver a do app não faz a dupla dever.
    [Fact]
    public async Task Estorno_do_que_entrou_a_mais_nao_faz_a_dupla_dever()
    {
        var c = Montar();
        var pagamento = PeloApp(c, c.Pedro, 125m);
        var organizador = TestInfra.NovoTorneiosController(c.Ctx, c.Org);
        c.Ctx.PagamentosManuaisDeJogador.AddRange(
            new PagamentoManualDoJogador { DuplaId = c.Dupla.Id, JogadorId = c.Joao.Id },
            new PagamentoManualDoJogador { DuplaId = c.Dupla.Id, JogadorId = c.Pedro.Id });
        c.Dupla.Pago = true;
        pagamento.Status = "Estornado";
        await c.Ctx.SaveChangesAsync();

        await TestInfra.ServicoDePagamentos(c.Ctx).DesfazerAsync(pagamento);

        Assert.True(c.Dupla.Pago);
    }

    // Devolver R$ 25 dos R$ 125 do João não pode fazer a inscrição da dupla valer R$ 100.
    [Fact]
    public async Task Devolver_parte_de_um_so_desconta_o_devolvido()
    {
        var c = Montar();
        var doJoao = PeloApp(c, c.Joao, 125m);
        EstornoParcial.Aplicar(doJoao, 25m);
        await c.Ctx.SaveChangesAsync();

        await TestInfra.ServicoDePagamentos(c.Ctx).AjustarValorDaInscricaoAsync(doJoao, 25m);

        Assert.Equal(225m, c.Dupla.ValorInscricao);
        Assert.Equal(125m, Assert.Single(await FaixaAsync(c, c.Pedro)).Falta);
    }

    // ── quem não pagou, lembrete e financeiro ────────────────────────────────────────────

    [Fact]
    public async Task Quem_nao_pagou_mostra_a_metade_que_ja_entrou()
    {
        var c = Montar();
        PeloApp(c, c.Pedro, 125m);
        var controller = TestInfra.NovoTorneiosController(c.Ctx, c.Org);

        var linha = Assert.Single(Assert.IsType<NaoPagosVM>(Assert.IsType<ViewResult>(await controller.NaoPagos(c.Torneio.Id)).Model).Duplas);

        Assert.Equal((125m, 125m), (linha.Valor, linha.JaEntrou));
        Assert.Contains("Pedro", linha.QuemPagou);
    }

    // Pix cai em segundos: metade que entrou depois de a tela abrir não pode sair sem ele saber.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Remover_so_tira_quem_pagou_parte_se_a_tela_mostrou(bool aTelaMostrou, bool continua)
    {
        var c = Montar();
        PeloApp(c, c.Pedro, 125m);

        var controller = TestInfra.NovoTorneiosController(c.Ctx, c.Org);
        await controller.RemoverNaoPagos(c.Torneio.Id, [c.Dupla.Id], [], aTelaMostrou ? [c.Dupla.Id] : null);

        // Ainda há quem decidir: a pergunta volta. E o recado diz uma vez só o que aconteceu.
        Assert.Equal(!continua, c.Torneio.PerguntaDeNaoPagosEm != null);
        if (continua) Assert.Equal(2, controller.TempData["Sucesso"]!.ToString()!.Split("nesse meio-tempo").Length);

        Assert.Equal(continua, await c.Ctx.Duplas.AnyAsync(d => d.Id == c.Dupla.Id));
        if (!continua) Assert.True((await c.Ctx.SaidasDoTorneio.SingleAsync()).EstavaPaga);
    }

    [Fact]
    public async Task Lembrete_vai_so_pra_quem_deve_e_com_o_que_falta()
    {
        var c = Montar();
        c.Torneio.PrevisaoEncerramentoInscricoes = DateTime.Today.AddDays(1);
        PeloApp(c, c.Pedro, 125m);
        var push = Substitute.For<IPushNotificationService>();

        await LembreteInscricaoNaoPagaBackgroundService.VarrerAsync(c.Ctx, push, DateTime.Today.AddHours(12));

        await push.Received(1).EnviarParaJogadorAsync(c.Joao.Id, Arg.Any<string>(), Arg.Is<string>(t => t != null && t.Contains("125")),
            Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
        await push.DidNotReceive().EnviarParaJogadorAsync(c.Pedro.Id, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
    }

    [Fact]
    public async Task Financeiro_por_fora_soma_a_metade_e_cobra_quem_deve()
    {
        var c = Montar(formaPagamento: "Externo");
        var controller = TestInfra.NovoTorneiosController(c.Ctx, c.Org);
        await controller.AlternarPagamentoJogador(c.Dupla.Id, c.Joao.Id);

        var vm = Assert.IsType<FinanceiroTorneioVM>(Assert.IsType<ViewResult>(await controller.Financeiro(c.Torneio.Id)).Model);

        Assert.Equal((125m, 125m), (vm.RecebidoPorFora, vm.AReceberPorFora));
        Assert.Equal((125m, 125m), (vm.PorCategoria.Sum(l => l.Arrecadado), vm.PorCategoria.Sum(l => l.AReceber)));
        Assert.Equal(c.Pedro.Celular, Assert.Single(vm.CobrancaPorFora).Celular);
    }

    // Quem ajuda não vê quantia nenhuma, e o selo de "pagou metade" mostrava duas.
    [Fact]
    public void Quem_ajuda_nao_ve_quanto_falta()
    {
        var tela = CssDoSite.SemComentarioDeView(CssDoSite.View("Torneios", "Financeiro.cshtml"));
        Assert.DoesNotContain("pagou @c.JaPago", tela);
        Assert.Contains("pagou uma parte", tela);
    }
}
