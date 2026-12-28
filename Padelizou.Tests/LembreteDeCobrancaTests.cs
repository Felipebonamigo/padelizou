using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// "SUA INSCRIÇÃO EXPIRA EM ~1H" SÓ PRA QUEM TINHA DIAS PRA PAGAR.
//
// O lembrete nasceu pra fatura que espera o fechamento das inscrições (Services/PrazoParaPagar).
// Mas o checkout comum dura 60 minutos, que é menos que as 6 horas de antecedência: quem abria a
// tela de pagar recebia o aviso (app, e-mail e WhatsApp) em até 15 minutos, ainda com o Pix na
// frente. E como quadra e aula usam o mesmo checkout, o texto chamava aula de "inscrição".
public class LembreteDeCobrancaTests
{
    private static readonly DateTime Noite = new(2026, 11, 20, 18, 30, 0);

    private static Pagamento Cobranca(DbPadelContext ctx, DateTime criada, DateTime expira)
    {
        var p = new Pagamento
        {
            Tipo = "Dupla", JogadorId = 7, Valor = 120m, Status = "Pendente", CriadoEm = criada, ExpiraEm = expira,
        };
        ctx.Pagamentos.Add(p);
        ctx.SaveChanges();
        return p;
    }

    [Fact]
    public async Task Checkout_de_uma_hora_nao_vira_lembrete()
    {
        using var ctx = TestInfra.NovoContexto();
        Cobranca(ctx, Noite.AddMinutes(-10), Noite.AddMinutes(50));
        var push = Substitute.For<IPushNotificationService>();

        Assert.Equal(0, await PagamentoExpiradoBackgroundService.LembrarAsync(ctx, push, Noite));
        Assert.Empty(push.ReceivedCalls());
    }

    [Fact]
    public async Task Fatura_que_esperou_dias_avisa_uma_vez_no_ultimo_dia()
    {
        using var ctx = TestInfra.NovoContexto();
        Cobranca(ctx, Noite.AddDays(-5), Noite.Date.AddDays(1).AddTicks(-1));
        var push = Substitute.For<IPushNotificationService>();

        Assert.Equal(1, await PagamentoExpiradoBackgroundService.LembrarAsync(ctx, push, Noite));
        Assert.Equal(0, await PagamentoExpiradoBackgroundService.LembrarAsync(ctx, push, Noite.AddMinutes(15)));
        await push.Received(1).EnviarParaJogadorAsync(7, "Pagamento pendente",
            Arg.Is<string>(t => t != null && t.Contains("inscrição")), Arg.Any<string?>(), AlcanceDoAviso.AppEWhatsApp);
    }

    // Mesma régua dos outros avisos de dinheiro: ninguém é cobrado de madrugada.
    [Fact]
    public async Task De_madrugada_espera_amanhecer()
    {
        using var ctx = TestInfra.NovoContexto();
        var fatura = Cobranca(ctx, Noite.AddDays(-5), new DateTime(2026, 11, 20, 8, 59, 0));
        var push = Substitute.For<IPushNotificationService>();

        Assert.Equal(0, await PagamentoExpiradoBackgroundService.LembrarAsync(ctx, push, new DateTime(2026, 11, 20, 3, 30, 0)));
        Assert.Null(fatura.LembreteEnviadoEm);
    }
}
