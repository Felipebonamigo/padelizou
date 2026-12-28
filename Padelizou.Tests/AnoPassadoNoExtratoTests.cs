using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using NSubstitute;
using Padelizou.Controllers;
using padelizou.Controllers;   // AdminController ficou no namespace legado, em minúsculo
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — o extrato do organizador, o CSV pro contador e o caixa do Padelizou só tinham
// "este mês", "este ano" e "sempre". À meia-noite de 31/12 o total de 2026 deixaria de existir em
// qualquer tela — e é ele que a declaração anual do MEI pede, até maio.
//
// Os três cortes eram a mesma conta escrita três vezes; viraram PeriodoDoFinanceiro.DoExtrato.
public class AnoPassadoNoExtratoTests
{
    private static readonly int EsteAno = DateTime.Now.Year;

    [Fact]
    public void Ano_passado_tem_comeco_e_fim()
    {
        var (nome, de, ate) = PeriodoDoFinanceiro.DoExtrato("anopassado", new DateTime(2027, 1, 5, 10, 0, 0));

        Assert.Equal("anopassado", nome);
        Assert.Equal(new DateTime(2026, 1, 1), de);
        Assert.Equal(new DateTime(2027, 1, 1), ate); // fim exclusivo: 31/12 às 23:59 entra
    }

    [Theory]
    [InlineData("mes", "mes", "2027-03-01")]
    [InlineData(" ANO ", "ano", "2027-01-01")]
    [InlineData("sempre", "sempre", null)]
    [InlineData(null, "sempre", null)]
    [InlineData("qualquer coisa", "sempre", null)]
    public void Os_periodos_de_antes_nao_mudaram(string? pedido, string nome, string? inicio)
    {
        var faixa = PeriodoDoFinanceiro.DoExtrato(pedido, new DateTime(2027, 3, 20));

        Assert.Equal(nome, faixa.Nome);
        Assert.Equal(inicio == null ? null : DateTime.Parse(inicio, System.Globalization.CultureInfo.InvariantCulture), faixa.De);
        Assert.Null(faixa.Ate);
    }

    [Fact]
    public async Task Extrato_do_ano_passado_soma_so_o_ano_passado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (eu, _) = Semear(ctx);

        var vm = Assert.IsType<ExtratoFinanceiroVM>(Assert.IsType<ViewResult>(await Extrato(ctx, eu.Id).Meus("anopassado")).Model);

        Assert.Equal("anopassado", vm.Periodo);
        Assert.Equal(90m, vm.Recebido); // só o de 31/12
        Assert.Equal("no ano passado", vm.PeriodoRotulo);
    }

    [Fact]
    public async Task Csv_do_ano_passado_traz_so_o_ano_passado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (eu, _) = Semear(ctx);

        var csv = Encoding.UTF8.GetString(Assert.IsType<FileContentResult>(await Extrato(ctx, eu.Id).ExportarCsv("anopassado")).FileContents);

        Assert.Contains("31/12/" + (EsteAno - 1), csv);
        Assert.DoesNotContain("01/01/" + EsteAno, csv);
    }

    [Fact]
    public async Task Caixa_do_padelizou_no_ano_passado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, raiz) = Semear(ctx);
        ctx.DespesasRegistradas.AddRange(
            new DespesaRegistrada { Descricao = "Servidor", Valor = 30, Data = new DateTime(EsteAno - 1, 12, 31) },
            new DespesaRegistrada { Descricao = "Servidor", Valor = 70, Data = new DateTime(EsteAno, 1, 1) });
        ctx.SaveChanges();

        var painel = Painel(ctx, raiz.Id);
        await painel.Financeiro("anopassado");

        Assert.Equal("anopassado", painel.ViewBag.Periodo);
        Assert.Equal(30m, Assert.Single((List<DespesaRegistrada>)painel.ViewBag.Despesas).Valor);
        Assert.Single((List<Pagamento>)painel.ViewBag.Entradas);
    }

    [Fact]
    public void As_duas_telas_tem_o_botao()
    {
        Assert.Contains("UrlPeriodo(\"anopassado\")", CssDoSite.View("Pagamentos", "Meus.cshtml"));
        Assert.Contains("UrlPeriodo(\"anopassado\")", CssDoSite.View("Admin", "Financeiro.cshtml"));
    }

    // Achado no mesmo código: a tela lia só os 500 pagamentos mais novos e somava ESSES. Do 501º
    // em diante o "Recebido" ficava menor que o real, e o CSV (que lê tudo) dizia outro número.
    [Fact]
    public async Task O_total_recebido_conta_todos_os_pagamentos()
    {
        using var ctx = TestInfra.NovoContexto();
        var eu = new Jogador { Nome = "Organizador", Cpf = "1" };
        var pagador = new Jogador { Nome = "Pagador", Cpf = "2" };
        ctx.AddRange(eu, pagador);
        ctx.SaveChanges();
        ctx.Pagamentos.AddRange(Enumerable.Range(0, 510).Select(i => new Pagamento
        {
            Tipo = "Torneio", JogadorId = pagador.Id, RecebedorId = eu.Id, Valor = 10, ValorRepasse = 9, Comissao = 1,
            Status = "Confirmado", CriadoEm = DateTime.Now.AddMinutes(-i), ConfirmadoEm = DateTime.Now.AddMinutes(-i),
        }));
        ctx.SaveChanges();

        var vm = Assert.IsType<ExtratoFinanceiroVM>(Assert.IsType<ViewResult>(await Extrato(ctx, eu.Id).Meus(null)).Model);

        Assert.Equal(510 * 9m, vm.Recebido);
        Assert.Equal(510, vm.QtdRecebimentos);
        Assert.Equal(500, vm.Movimentos.Count); // a LISTA continua com teto
    }

    private static (Jogador eu, Jogador raiz) Semear(DbPadelContext ctx)
    {
        var eu = new Jogador { Nome = "Organizador", Cpf = "1" };
        var raiz = new Jogador { Nome = "Dono", Cpf = "2", IsAdminRaiz = true };
        var pagador = new Jogador { Nome = "Pagador", Cpf = "3" };
        ctx.AddRange(eu, raiz, pagador);
        ctx.SaveChanges();
        foreach (var quando in new[] { new DateTime(EsteAno - 1, 12, 31, 23, 58, 0), new DateTime(EsteAno, 1, 1, 0, 5, 0) })
            ctx.Pagamentos.Add(new Pagamento
            {
                Tipo = "Aula", JogadorId = pagador.Id, RecebedorId = eu.Id, Valor = 100, ValorRepasse = 90, Comissao = 10,
                Status = "Confirmado", CriadoEm = quando, ConfirmadoEm = quando,
            });
        ctx.SaveChanges();
        return (eu, raiz);
    }

    private static PagamentosController Extrato(DbPadelContext ctx, int quem) => new(ctx, Options.Create(new AsaasSettings()),
        Substitute.For<IPagamentoInscricaoService>(), Substitute.For<IAsaasService>(),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<PagamentosController>.Instance)
    {
        ControllerContext = Logado(quem),
    };

    private static AdminController Painel(DbPadelContext ctx, int quem) => new(ctx, Substitute.For<IPushNotificationService>(),
        new ConfigurationBuilder().Build(), Options.Create(new RegistroResultadosSettings()))
    {
        ControllerContext = Logado(quem),
    };

    private static ControllerContext Logado(int quem) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, quem.ToString())], "Teste")),
        },
    };
}
