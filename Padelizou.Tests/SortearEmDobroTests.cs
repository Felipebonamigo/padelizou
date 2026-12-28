using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using padelizou.Models;
using Padelizou.Services;
using static Padelizou.Tests.FinalizarEmDobroNaoDuplicaAFaseTests;

namespace Padelizou.Tests;

// DOIS "SORTEAR" AO MESMO TEMPO SORTEIAM UMA VEZ SÓ (25/12/2026).
//
// Dois toques no botão, ou duas pessoas da organização: os dois pedidos liam "Chaves em Sorteio" antes de
// qualquer um gravar, e a categoria ficava com os grupos e os jogos em dobro. Dois contextos no mesmo
// banco, pelo motivo escrito em FinalizarEmDobroNaoDuplicaAFaseTests.
public class SortearEmDobroTests
{
    [Fact]
    public async Task O_segundo_sorteio_espera_o_primeiro_e_so_mostra_as_chaves()
    {
        var banco = "sortear-em-dobro-" + Guid.NewGuid();
        int torneioId, organizadorId;
        using (var ctx = ContextoSobre(banco))
        {
            var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
            (torneioId, organizadorId) = (torneio.Id, org.Id);
        }

        var segura = new SeguraOSalvar(r => r.Entries<GrupoTorneio>().Any(e => e.State == EntityState.Added));
        using var ctxA = ContextoSobre(banco, segura);
        using var ctxB = ContextoSobre(banco);

        var primeiro = TestInfra.NovoTorneiosController(ctxA, organizadorId).GerarChaves(torneioId);
        await Task.WhenAny(segura.Chegou, primeiro);
        Assert.True(segura.Chegou.IsCompleted, "O primeiro sorteio não chegou a gravar os grupos.");

        // Sem trava o segundo sorteia inteiro aqui; com ela, espera (e o prazo só existe pra esse caso).
        var segundo = TestInfra.NovoTorneiosController(ctxB, organizadorId).GerarChaves(torneioId);
        await Task.WhenAny(segundo, Task.Delay(TimeSpan.FromMilliseconds(400)));
        segura.Liberar();
        await primeiro;
        var resposta = await segundo;

        using var leitura = ContextoSobre(banco);
        Assert.Equal(2, await leitura.Set<GrupoTorneio>().CountAsync());
        Assert.Equal(6, await leitura.Partidas.CountAsync());
        Assert.Equal(AprovacaoDeChaves.Pendente, (await leitura.Torneios.SingleAsync()).Status);
        // Quem tocou duas vezes cai nas chaves, e não numa página de "não encontrado".
        Assert.Equal("Details", Assert.IsType<RedirectToActionResult>(resposta).ActionName);
    }
}
