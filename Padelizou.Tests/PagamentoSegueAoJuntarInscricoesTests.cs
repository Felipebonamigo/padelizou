using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;
using System.Security.Claims;
using Xunit;

namespace Padelizou.Tests;

// QUEM JÁ PAGOU CONTINUA PAGO QUANDO DUAS INSCRIÇÕES VIRAM UMA.
//
// 🗣️ Felipe, 19/08/2026: *"se ele já pagou, tem q se manter como pago"*. Juntar apaga a
// inscrição sozinha — e, até aqui, apagava junto o "pago" dela: quem tinha pagado a própria
// inscrição virava DEVEDOR ao fechar dupla, entrava na lista de inadimplentes do organizador,
// levava lembrete de pagamento e seria cobrado de novo na quadra por um dinheiro que já
// estava na conta.
//
// Vale nos TRÊS caminhos que juntam: o aceite (mural e convite por link), a troca de parceiro
// e a inscrição nova.
public class PagamentoSegueAoJuntarInscricoesTests
{
    private static DuplasController Controller(
        DbPadelContext ctx, int usuarioLogadoId, IPagamentoInscricaoService? pagamentos = null)
    {
        var controller = new DuplasController(
            ctx,
            new EstatisticasService(ctx),
            Substitute.For<IPushNotificationService>(),
            pagamentos ?? Substitute.For<IPagamentoInscricaoService>(),
            new ValidacaoPeloRankingRs(ctx, Substitute.For<IRankingRsService>(),
                NullLogger<ValidacaoPeloRankingRs>.Instance),
            new AvisoDeInscricaoNoTorneio(ctx, Substitute.For<IPushNotificationService>()),
            NullLogger<DuplasController>.Instance);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new TempDataDictionary(controller.HttpContext, Substitute.For<ITempDataProvider>());
        controller.Url = TestInfra.UrlDeTeste();
        return controller;
    }

    // O dono inscrito sozinho, o candidato inscrito sozinho E JÁ PAGO, e o chamado feito.
    private static (DbPadelContext ctx, Torneio torneio, Dupla doDono, Dupla doCandidato, Jogador dono, Jogador candidato)
        Cenario(bool candidatoPagou = true, bool donoPagou = false)
    {
        var ctx = TestInfra.NovoContexto();

        // CPFs com dígito verificador de verdade: a troca de parceiro e a inscrição nova
        // recusam CPF inventado (ver Services/Documentos.CpfEhValido).
        var dono = new Jogador { Nome = "Gabriel Dono", Cpf = "11144477735" };
        var candidato = new Jogador { Nome = "Everson Candidato", Cpf = "22255588846" };
        ctx.Jogadores.AddRange(dono, candidato);

        var torneio = new Torneio
        {
            Nome = "The Last Dance", Codigo = "TLD1", Status = "Inscrições Abertas", PrecoInscricao = 100m,
        };
        ctx.Torneios.Add(torneio);
        var categoria = new Categoria { Nome = "5ª Categoria Masculina", Codigo = "C5M", Torneio = torneio };
        ctx.Categorias.Add(categoria);
        ctx.SaveChanges();

        var doDono = new Dupla
        {
            CategoriaId = categoria.Id, Jogador1Id = dono.Id, Jogador2Id = null,
            ValorInscricao = 100m, Pago = donoPagou,
            PagoEm = donoPagou ? new DateTime(2026, 8, 10, 9, 0, 0) : null,
        };
        var doCandidato = new Dupla
        {
            CategoriaId = categoria.Id, Jogador1Id = candidato.Id, Jogador2Id = null,
            ValorInscricao = 100m, Pago = candidatoPagou,
            PagoEm = candidatoPagou ? new DateTime(2026, 8, 12, 15, 30, 0) : null,
        };
        ctx.Duplas.AddRange(doDono, doCandidato);
        ctx.SaveChanges();

        ctx.ChamadosDoMural.Add(new ChamadoDoMural
        {
            DuplaId = doDono.Id, CandidatoId = candidato.Id, CriadoEm = DateTime.Now.AddHours(-1),
        });
        ctx.SaveChanges();

        return (ctx, torneio, doDono, doCandidato, dono, candidato);
    }

    // ═══════════════════ A REGRA ═══════════════════
    //
    // Até 26/12/2026 uma das duas paga fazia a dupla INTEIRA virar paga. Felipe mudou: "mostrar 'falta
    // R$ 125'". O que cada um pagou segue valendo pela parte dele (Services/ContaDaDupla).

    private static async Task<(Dupla Dupla, ContaDaDupla Conta)> JuntarAsync(bool donoPagou, bool candidatoPagou)
    {
        var (ctx, torneio, doDono, _, dono, candidato) = Cenario(candidatoPagou, donoPagou);
        await Controller(ctx, dono.Id).AceitarChamado(doDono.Id, candidato.Id);
        var dupla = (await ctx.Duplas.FindAsync(doDono.Id))!;
        Assert.Equal(candidato.Id, dupla.Jogador2Id);
        return (dupla, await ContaDaDupla.DeAsync(ctx, torneio, dupla));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Com_um_so_pago_falta_a_parte_do_outro(bool donoPagou, bool candidatoPagou)
    {
        var (dupla, conta) = await JuntarAsync(donoPagou, candidatoPagou);

        Assert.False(dupla.Pago);
        Assert.Null(dupla.PagoEm);
        Assert.Equal((100m, 100m), (conta.Entrou, conta.Falta));
        // E a cobrança vai pra pessoa certa.
        Assert.Equal(donoPagou ? (0m, 100m) : (100m, 0m), (conta.Falta1, conta.Falta2));
    }

    [Fact]
    public async Task Sem_ninguem_pago_nada_vira_pago()
    {
        var (dupla, conta) = await JuntarAsync(donoPagou: false, candidatoPagou: false);
        Assert.False(dupla.Pago);
        Assert.Equal((0m, 200m), (conta.Entrou, conta.Falta));
    }

    // Os dois já pagos: a dupla nasce quitada, com a data do dinheiro que COMPLETOU a conta, e não a de hoje.
    [Fact]
    public async Task Com_os_dois_pagos_a_dupla_esta_quitada()
    {
        var (dupla, conta) = await JuntarAsync(donoPagou: true, candidatoPagou: true);
        Assert.True(dupla.Pago);
        Assert.Equal(new DateTime(2026, 8, 12, 15, 30, 0), dupla.PagoEm);
        Assert.Equal(0m, conta.Falta);
    }

    // ═══════════════════ O ACEITE DO MURAL ═══════════════════

    [Fact]
    public async Task Aceitar_quem_ja_tinha_pago_diz_quanto_falta()
    {
        var (ctx, _t, doDono, doCandidato, dono, candidato) = Cenario();
        using var _ = ctx;

        var controller = Controller(ctx, dono.Id);
        await controller.AceitarChamado(doDono.Id, candidato.Id);

        var dupla = await ctx.Duplas.FindAsync(doDono.Id);
        Assert.Equal(candidato.Id, dupla!.Jogador2Id);
        Assert.False(dupla.Pago);
        // O que ele pagou não se perdeu com a linha: está na marca dele.
        Assert.Equal(candidato.Id, (await ctx.PagamentosManuaisDeJogador.SingleAsync()).JogadorId);

        // A inscrição sozinha dele saiu mesmo.
        Assert.Null(await ctx.Duplas.FindAsync(doCandidato.Id));

        // E quem aceitou fica sabendo o que ainda falta.
        Assert.Contains($"falta {100m:C}", (string)controller.TempData["Sucesso"]!);
    }

    // Ninguém pagou: nada de "pago" nascendo do nada.
    [Fact]
    public async Task Aceitar_quem_nao_pagou_nao_marca_a_dupla_como_paga()
    {
        var (ctx, _t, doDono, _dc, dono, candidato) = Cenario(candidatoPagou: false);
        using var _ = ctx;

        await Controller(ctx, dono.Id).AceitarChamado(doDono.Id, candidato.Id);

        Assert.False((await ctx.Duplas.FindAsync(doDono.Id))!.Pago);
    }

    // A inscrição de quem aceita já estava paga e a do outro não: a parte de quem pagou continua paga.
    [Fact]
    public async Task Aceitar_nao_apaga_o_que_o_dono_ja_pagou()
    {
        var (ctx, _t, doDono, _dc, dono, candidato) = Cenario(candidatoPagou: false, donoPagou: true);
        using var _ = ctx;

        await Controller(ctx, dono.Id).AceitarChamado(doDono.Id, candidato.Id);

        var dupla = await ctx.Duplas.FindAsync(doDono.Id);
        Assert.False(dupla!.Pago);
        Assert.Equal(dono.Id, (await ctx.PagamentosManuaisDeJogador.SingleAsync()).JogadorId);
    }

    // ⚠️ A COBRANÇA DE "PAGAR DEPOIS" PASSA A APONTAR PRA INSCRIÇÃO QUE FICOU. Sem isto, o
    // pagamento que confirmasse depois do aceite procuraria uma linha apagada: o dinheiro
    // entraria e ninguém ficaria marcado como pago (o serviço só registra no log).
    [Fact]
    public async Task A_cobranca_pendente_da_inscricao_que_saiu_passa_a_apontar_pra_que_ficou()
    {
        var (ctx, torneio, doDono, doCandidato, dono, candidato) = Cenario(candidatoPagou: false);
        using var _ = ctx;

        ctx.Pagamentos.Add(new Pagamento
        {
            Tipo = "TorneioPagarDepois",
            TorneioId = torneio.Id,
            JogadorId = candidato.Id,
            Valor = 100m,
            Status = "Pendente",
            DadosInscricao = JsonSerializer.Serialize(
                new DadosPagamentoDeInscricao(torneio.Id, doCandidato.Id, null)),
        });
        await ctx.SaveChangesAsync();

        await Controller(ctx, dono.Id).AceitarChamado(doDono.Id, candidato.Id);

        var pagamento = await ctx.Pagamentos.FirstAsync();
        var dados = JsonSerializer.Deserialize<DadosPagamentoDeInscricao>(pagamento.DadosInscricao!);
        Assert.Equal(doDono.Id, dados!.DuplaId);
    }

    // ⚠️ O tipo "TorneioDupla" NÃO é repontado, e é de propósito: lá o estorno APAGA a
    // inscrição apontada, e repontar faria o estorno pedido por um derrubar do torneio a dupla
    // inteira — inclusive quem não pediu nada e pode ter pago.
    [Fact]
    public async Task A_cobranca_do_tipo_TorneioDupla_nao_e_repontada()
    {
        var (ctx, torneio, doDono, doCandidato, dono, candidato) = Cenario();
        using var _ = ctx;

        ctx.Pagamentos.Add(new Pagamento
        {
            Tipo = "TorneioDupla",
            TorneioId = torneio.Id,
            JogadorId = candidato.Id,
            Valor = 100m,
            Status = "Confirmado",
            ReferenciaId = doCandidato.Id,
        });
        await ctx.SaveChangesAsync();

        await Controller(ctx, dono.Id).AceitarChamado(doDono.Id, candidato.Id);

        Assert.Equal(doCandidato.Id, (await ctx.Pagamentos.FirstAsync()).ReferenciaId);
    }

    // ═══════════════════ TROCAR PARCEIRO ═══════════════════

    [Fact]
    public async Task Trocar_parceiro_juntando_a_inscricao_paga_dele_guarda_a_parte_dele()
    {
        var (ctx, _t, doDono, doCandidato, dono, candidato) = Cenario();
        using var _ = ctx;

        await Controller(ctx, dono.Id).TrocarParceiro(
            doDono.Id, candidato.Cpf, null, juntarComInscricaoSolo: true);

        var dupla = await ctx.Duplas.FindAsync(doDono.Id);
        Assert.Equal(candidato.Id, dupla!.Jogador2Id);
        Assert.False(dupla.Pago);
        Assert.Equal(candidato.Id, (await ctx.PagamentosManuaisDeJogador.SingleAsync()).JogadorId);
        Assert.Null(await ctx.Duplas.FindAsync(doCandidato.Id));
    }

    // ═══════════════════ INSCRIÇÃO NOVA ═══════════════════

    // Alguém inscreve a dupla e junta a inscrição sozinha JÁ PAGA do parceiro: a inscrição
    // nova nasce com a parte dele paga. Sem isso, o caminho mais comum de juntar (a tela de inscrição) seria
    // justamente o que apaga o pagamento.
    [Fact]
    public async Task Inscricao_nova_que_junta_uma_inscricao_paga_cobra_so_o_que_falta()
    {
        var (ctx, torneio, doDono, doCandidato, dono, candidato) = Cenario();
        using var _ = ctx;

        // O dono desiste da própria linha: aqui quem inscreve a dupla é ele, do zero, e a
        // única inscrição a juntar é a sozinha (paga) do parceiro.
        ctx.Duplas.Remove(doDono);
        torneio.PagamentoObrigatorioNaInscricao = false;
        torneio.FormaPagamento = FormaDePagamentoDoTorneio.TodasAsFormas;
        await ctx.SaveChangesAsync();

        var categoriaId = doCandidato.CategoriaId;
        var pagamentos = Substitute.For<IPagamentoInscricaoService>();
        pagamentos.PodeCobrar(Arg.Any<Torneio>(), Arg.Any<Jogador?>()).Returns(true);
        pagamentos.IniciarCobrancaDeInscricaoAsync(default!, default!, default!, default, default, default!)
            .ReturnsForAnyArgs("https://checkout.exemplo/1");

        await Controller(ctx, dono.Id, pagamentos).Create(
            torneio.Id, categoriaId,
            dono.Nome, dono.Cpf, null, null, null,
            candidato.Nome, candidato.Cpf, null, null, null,
            false, false, false, false,
            juntarComInscricaoSolo: true, quandoPagar: QuandoPagarInscricao.Agora);

        var dupla = await ctx.Duplas.SingleAsync();
        Assert.Equal(dono.Id, dupla.Jogador1Id);
        Assert.Equal(candidato.Id, dupla.Jogador2Id);
        Assert.False(dupla.Pago);
        Assert.Equal(candidato.Id, (await ctx.PagamentosManuaisDeJogador.SingleAsync()).JogadorId);

        // E o checkout não cobra de novo o que já entrou: 100, e não 200.
        await pagamentos.Received(1).IniciarCobrancaDeInscricaoAsync(
            Arg.Any<Torneio>(), Arg.Any<Jogador>(), Arg.Any<Jogador>(), Arg.Any<bool>(),
            Arg.Any<int>(), Arg.Any<DadosPagamentoDeInscricao>(), Arg.Any<string?>(), 100m);
    }
}
