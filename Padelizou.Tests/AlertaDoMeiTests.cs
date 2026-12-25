using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O ALERTA DO TETO DO MEI SAI UMA VEZ POR ANO, ENTÃO NÃO PODE DEPENDER DO E-MAIL.
//
// O EmailService engole a falha de propósito (cota estourada, provedor fora do ar), e este serviço
// marcava "avisado" logo depois: num dia de cota cheia o aviso do ano inteiro sumia calado. Pela
// caixa de avisos ele fica guardado no app, e o e-mail e o push vão atrás.
public class AlertaDoMeiTests
{
    private static readonly DateTime Agora = new(2026, 12, 1, 12, 0, 0);

    private static DbPadelContext ComComissaoDe(decimal comissao)
    {
        var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.Add(new Jogador { Id = 9, Nome = "Raiz", Cpf = "11122233399", Login = "raiz", IsAdminRaiz = true, Email = "raiz@exemplo.com" });
        ctx.Pagamentos.Add(new Pagamento
        {
            Tipo = "Dupla", JogadorId = 9, Status = "Confirmado", Valor = comissao * 10, Comissao = comissao,
            ConfirmadoEm = new DateTime(2026, 8, 1),
        });
        ctx.SaveChanges();
        return ctx;
    }

    [Fact]
    public async Task O_alerta_fica_na_caixa_de_avisos_e_sai_uma_vez_so()
    {
        using var ctx = ComComissaoDe(73_000m);
        var push = Substitute.For<IPushNotificationService>();

        Assert.Equal(1, await AlertaMeiBackgroundService.AvisarAsync(ctx, push, 81_000m, Agora));
        Assert.Equal(0, await AlertaMeiBackgroundService.AvisarAsync(ctx, push, 81_000m, Agora));

        await push.Received(1).EnviarParaJogadorAsync(9, Arg.Is<string>(t => t != null && t.Contains("90%")),
            Arg.Is<string>(c => c != null && c.Contains("73.000,00") && c.Contains("81.000,00")), Arg.Any<string?>(), AlcanceDoAviso.SoApp);
    }

    [Fact]
    public async Task Abaixo_de_70_por_cento_nao_avisa()
    {
        using var ctx = ComComissaoDe(50_000m);
        var push = Substitute.For<IPushNotificationService>();

        Assert.Equal(0, await AlertaMeiBackgroundService.AvisarAsync(ctx, push, 81_000m, Agora));
        Assert.Empty(push.ReceivedCalls());
    }
}
