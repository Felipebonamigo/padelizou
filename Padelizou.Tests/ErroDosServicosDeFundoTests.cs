using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;
using padelizou.Models;
using Xunit;

namespace Padelizou.Tests;

// Lembrete, conciliação e varredura que falhavam só escreviam no log do servidor, que ninguém lê.
public class ErroDosServicosDeFundoTests
{
    private static (ServiceProvider Servicos, ErroDosServicosDeFundo Provedor) Montar()
    {
        var banco = Guid.NewGuid().ToString();
        var servicos = new ServiceCollection()
            .AddLogging()
            .AddDbContext<DbPadelContext>(o => o.UseInMemoryDatabase(banco))
            .AddScoped<RegistroDeErros>()
            .AddSingleton(Substitute.For<IPushNotificationService>())
            .BuildServiceProvider();
        return (servicos, new ErroDosServicosDeFundo(servicos.GetRequiredService<IServiceScopeFactory>()));
    }

    private static List<ErroDoSistema> Erros(ServiceProvider servicos)
    {
        using var escopo = servicos.CreateScope();
        return escopo.ServiceProvider.GetRequiredService<DbPadelContext>().ErrosDoSistema.ToList();
    }

    [Fact]
    public async Task Falha_de_um_servico_de_fundo_aparece_no_painel_de_erros()
    {
        var (servicos, provedor) = Montar();

        provedor.CreateLogger(typeof(VarreduraDaChaveBackgroundService).FullName!)
            .LogError(new InvalidOperationException("quebrou"), "Varredura falhou");
        await provedor.UltimoRegistro;

        var erro = Assert.Single(Erros(servicos));
        Assert.Equal("VarreduraDaChaveBackgroundService", erro.Caminho);
        Assert.Equal("quebrou", erro.Mensagem);
    }

    // A varredura passa a cada 3 minutos: quebrada, seriam 480 linhas iguais por dia.
    [Fact]
    public async Task A_mesma_falha_repetida_entra_uma_vez_so()
    {
        var (servicos, provedor) = Montar();
        var log = provedor.CreateLogger(typeof(VarreduraDaChaveBackgroundService).FullName!);

        for (var i = 0; i < 3; i++)
        {
            log.LogError(new InvalidOperationException("quebrou"), "Varredura falhou");
            await provedor.UltimoRegistro;
        }

        Assert.Single(Erros(servicos));
    }

    // O resto do site já tem quem registre (Middleware/CapturaDeErro): duas linhas pra cada erro atrapalha.
    [Fact]
    public async Task O_que_nao_e_servico_de_fundo_fica_de_fora()
    {
        var (servicos, provedor) = Montar();

        provedor.CreateLogger("Padelizou.Services.PushNotificationService").LogError(new Exception("x"), "x");
        provedor.CreateLogger(typeof(VarreduraDaChaveBackgroundService).FullName!).LogWarning(new Exception("x"), "x");
        await provedor.UltimoRegistro;

        Assert.Empty(Erros(servicos));
    }

    // Banco fora do ar é justamente quando os serviços falham: registrar não pode derrubar quem registrou.
    [Fact]
    public async Task Registro_que_falha_nao_derruba_o_servico()
    {
        var provedor = new ErroDosServicosDeFundo(
            new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());

        provedor.CreateLogger(typeof(VarreduraDaChaveBackgroundService).FullName!).LogError(new Exception("x"), "x");

        await provedor.UltimoRegistro;
    }

    [Fact]
    public void O_site_liga_o_registro() =>
        Assert.Contains("ErroDosServicosDeFundo>", File.ReadAllText(Path.Combine(CssDoSite.PastaWeb, "Program.cs")));
}
