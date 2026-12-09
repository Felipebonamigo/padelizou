using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// Pedido do Felipe em 09/12/2026: "ocultar a parte de desafios do sistema". Com o módulo
// desligado ninguém entra (nem admin — ver DesafiosFluxoTests e AbasDoRankingTests), e por
// isso os dois varredores também param: o fechamento confirmaria placar e mandaria push com
// link pra /Desafios/Meus, que daria 404; o vigia tiraria cinturão de quem não tem como
// defender, porque a tela de desafiar está fechada pra todo mundo.
//
// O teste lê o `ExecuteTask` do BackgroundService: desligado, ele termina na hora. Ligado,
// fica parado no PeriodicTimer esperando o primeiro tick (1h e 6h) — e é essa a diferença.
public class DesafiosDesligadosTests
{
    private static IServiceScopeFactory Escopos() =>
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static IOptions<DesafiosSettings> Desafios(bool habilitado) =>
        Options.Create(new DesafiosSettings { Habilitado = habilitado });

    private static async Task<bool> TerminaNaHoraAsync(Microsoft.Extensions.Hosting.BackgroundService servico)
    {
        await servico.StartAsync(CancellationToken.None);
        try
        {
            var tarefa = servico.ExecuteTask!;
            var venceu = await Task.WhenAny(tarefa, Task.Delay(TimeSpan.FromSeconds(2)));
            return venceu == tarefa;
        }
        finally
        {
            await servico.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Desligado_o_fechamento_nao_roda()
    {
        var servico = new FechamentoDeDesafiosBackgroundService(Escopos(),
            NullLogger<FechamentoDeDesafiosBackgroundService>.Instance, Desafios(habilitado: false));

        Assert.True(await TerminaNaHoraAsync(servico));
    }

    [Fact]
    public async Task Ligado_o_fechamento_fica_de_vigia()
    {
        var servico = new FechamentoDeDesafiosBackgroundService(Escopos(),
            NullLogger<FechamentoDeDesafiosBackgroundService>.Instance, Desafios(habilitado: true));

        Assert.False(await TerminaNaHoraAsync(servico));
    }

    [Fact]
    public async Task Desligado_o_vigia_do_cinturao_nao_roda()
    {
        var servico = new VigiaDoCinturaoBackgroundService(Escopos(),
            NullLogger<VigiaDoCinturaoBackgroundService>.Instance, Desafios(habilitado: false));

        Assert.True(await TerminaNaHoraAsync(servico));
    }

    [Fact]
    public async Task Ligado_o_vigia_do_cinturao_fica_de_vigia()
    {
        var servico = new VigiaDoCinturaoBackgroundService(Escopos(),
            NullLogger<VigiaDoCinturaoBackgroundService>.Instance, Desafios(habilitado: true));

        Assert.False(await TerminaNaHoraAsync(servico));
    }
}
