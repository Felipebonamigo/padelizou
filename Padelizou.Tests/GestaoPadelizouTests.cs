using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using NSubstitute;
using padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 23/12/2026: "faz apenas o gestão completa com nossos marcadores a 20%" e
// "aprovado, implementa e publica". O torneio continua na conta do CLUBE (a parte dele cai
// direto na carteira dele pelo split), e o Felipe liga a "Gestão Padelizou" no torneio: a
// taxa vira 20% em qualquer forma. Mínimo de R$ 600 acertado por fora — a tela só avisa.
public class GestaoPadelizouTests
{
    private static readonly TaxasExibicao Taxas = new();

    private static Torneio Torneio(string forma, bool gestao, string formato = "Padrao") =>
        new() { Nome = "Etapa", FormaPagamento = forma, GestaoPadelizou = gestao, Formato = formato };

    [Theory]
    [InlineData("OnlinePix", null)]
    [InlineData("OnlineTodas", CobrancaDoTorneio.EscolhaPix)]
    [InlineData("OnlineTodas", CobrancaDoTorneio.EscolhaCartao)]
    [InlineData("OnlineTodas", null)]
    public void Com_a_gestao_ligada_a_taxa_e_20_em_qualquer_forma(string forma, string? escolha)
    {
        Assert.Equal(20m, CobrancaDoTorneio.Montar(Torneio(forma, gestao: true), escolha, Taxas).Percentual);
        Assert.Equal(20m, CobrancaDoTorneio.PercentualExibicao(Torneio(forma, gestao: true), Taxas));
    }

    [Fact]
    public void A_gestao_nao_muda_a_forma_que_o_jogador_paga()
    {
        var cobranca = CobrancaDoTorneio.Montar(Torneio("OnlineTodas", gestao: true), CobrancaDoTorneio.EscolhaCartao, Taxas);
        Assert.Equal("CREDIT_CARD", cobranca.BillingType);
    }

    [Fact]
    public void Americano_com_gestao_paga_os_20_porque_o_trabalho_e_o_mesmo()
    {
        var americano = Torneio("OnlinePix", gestao: true, formato: FormatoDoTorneio.Americano);
        Assert.Equal(20m, CobrancaDoTorneio.Montar(americano, null, Taxas).Percentual);
    }

    [Fact]
    public void Sem_a_gestao_nada_muda()
    {
        Assert.Equal(10m, CobrancaDoTorneio.Montar(Torneio("OnlinePix", gestao: false), null, Taxas).Percentual);
        Assert.Equal(15m, CobrancaDoTorneio.PercentualExibicao(Torneio("OnlineTodas", gestao: false), Taxas));
    }

    [Theory]
    [InlineData(0, 600.0)]
    [InlineData(450.50, 149.50)]
    [InlineData(600, null)]
    [InlineData(3600, null)]
    public void Falta_pro_minimo_so_aparece_abaixo_de_600(decimal taxaPaga, double? falta)
    {
        Assert.Equal(falta is null ? null : (decimal)falta,
            GestaoDoPadelizou.FaltaParaOMinimo(Torneio("OnlinePix", gestao: true), taxaPaga, Taxas));
    }

    [Fact]
    public void Sem_gestao_nao_ha_minimo()
    {
        Assert.Null(GestaoDoPadelizou.FaltaParaOMinimo(Torneio("OnlinePix", gestao: false), 0m, Taxas));
    }

    [Fact]
    public async Task O_financeiro_do_torneio_mostra_quanto_falta_pro_minimo()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, organizador) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.FormaPagamento = "OnlinePix";
        torneio.GestaoPadelizou = true;
        await ctx.SaveChangesAsync();

        var resultado = await TestInfra.NovoTorneiosController(ctx, organizador.Id).Financeiro(torneio.Id);

        var vm = Assert.IsType<Padelizou.ViewModels.FinanceiroTorneioVM>(Assert.IsType<ViewResult>(resultado).Model);
        Assert.Equal(600m, vm.FaltaParaMinimoDaGestao);
    }

    // ── O LIGA-DESLIGA: SÓ O RAIZ ─────────────────────────────────────────────────────

    [Fact]
    public async Task So_o_raiz_liga_a_gestao()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, organizador) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.FormaPagamento = "OnlineTodas";
        var nomeado = new Jogador { Nome = "Nomeado", Cpf = "11144477735", IsAdminGeral = true };
        ctx.Jogadores.Add(nomeado);
        await ctx.SaveChangesAsync();

        Assert.IsType<ForbidResult>(await Painel(ctx, nomeado.Id).AlternarGestaoPadelizou(torneio.Id, true));
        Assert.IsType<ForbidResult>(await Painel(ctx, organizador.Id).AlternarGestaoPadelizou(torneio.Id, true));
        Assert.False(ctx.Torneios.Single().GestaoPadelizou);
    }

    [Fact]
    public async Task O_raiz_liga_e_desliga()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, _) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.FormaPagamento = "OnlinePix";
        var felipe = new Jogador { Nome = "Felipe", Cpf = "52998224725", IsAdminRaiz = true };
        ctx.Jogadores.Add(felipe);
        await ctx.SaveChangesAsync();

        await Painel(ctx, felipe.Id).AlternarGestaoPadelizou(torneio.Id, true);
        Assert.True(ctx.Torneios.Single().GestaoPadelizou);

        await Painel(ctx, felipe.Id).AlternarGestaoPadelizou(torneio.Id, false);
        Assert.False(ctx.Torneios.Single().GestaoPadelizou);
    }

    [Fact]
    public async Task Torneio_por_fora_nao_liga_a_gestao()
    {
        // Sem o dinheiro passar pelo site não há split: os 20% não teriam de onde sair.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, _) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.FormaPagamento = "Externo";
        var felipe = new Jogador { Nome = "Felipe", Cpf = "52998224725", IsAdminRaiz = true };
        ctx.Jogadores.Add(felipe);
        await ctx.SaveChangesAsync();

        var controller = Painel(ctx, felipe.Id);
        await controller.AlternarGestaoPadelizou(torneio.Id, true);

        Assert.False(ctx.Torneios.Single().GestaoPadelizou);
        Assert.NotNull(controller.TempData["Erro"]);
    }

    [Fact]
    public void A_acao_e_post_com_antiforgery()
    {
        var metodo = typeof(AdminController).GetMethod(nameof(AdminController.AlternarGestaoPadelizou))!;
        Assert.NotNull(metodo.GetCustomAttributes(typeof(HttpPostAttribute), false).SingleOrDefault());
        Assert.NotNull(metodo.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), false).SingleOrDefault());
    }

    [Fact]
    public void O_botao_na_gestao_do_torneio_e_so_do_raiz()
    {
        var details = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Padelizou", "Views", "Torneios", "Details.cshtml"));
        var i = details.IndexOf("asp-action=\"AlternarGestaoPadelizou\"", StringComparison.Ordinal);
        Assert.True(i > 0, "o formulário da Gestão Padelizou não está na tela do torneio");
        var antes = details[..i];
        Assert.Contains("PoderesNoSistema.PodeVerDinheiro(User)", antes[Math.Max(0, antes.Length - 1500)..]);
    }

    private static AdminController Painel(DbPadelContext ctx, int usuarioLogadoId)
    {
        var controller = new AdminController(ctx, Substitute.For<IPushNotificationService>(),
            new ConfigurationBuilder().Build(), Options.Create(new RegistroResultadosSettings()));
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
        };
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        controller.TempData = new TempDataDictionary(http, Substitute.For<ITempDataProvider>());
        return controller;
    }
}
