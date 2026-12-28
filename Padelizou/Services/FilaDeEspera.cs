using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Services;

// ABRIU VAGA: QUEM É O PRÓXIMO? (28/12/2026)
//
// Eram duas cópias, a da desistência (TorneiosController) e a do estorno (PagamentoInscricaoService), e as duas
// só olhavam a categoria de onde a pessoa saiu. Com o limite no torneio inteiro, a vaga é de todos: a fila da
// própria categoria vem primeiro, e sem ninguém nela, a de quem espera há mais tempo nas outras.
//
// Devolve quem entrou, pra quem chamou avisar. Vazio = ninguém.
public static class FilaDeEspera
{
    public static async Task<List<int>> ChamarAsync(DbPadelContext ctx, Torneio torneio, int categoriaId)
    {
        var daCategoria = ctx.Duplas.Where(d => d.CategoriaId == categoriaId && d.EmListaDeEspera);
        var daCategoriaAmericano = ctx.InscricoesAmericanas.Where(i => i.CategoriaId == categoriaId && i.EmListaDeEspera);

        if (await daCategoria.OrderBy(d => d.Id).FirstOrDefaultAsync() is { } dupla)
        {
            // Vaga de verdade? Trocar de categoria libera a de lá, mas não abre lugar no torneio.
            if (!await TorneioCheioAsync(ctx, torneio, ehDupla: true)) return await EntrarAsync(ctx, dupla);
        }
        else if (await daCategoriaAmericano.OrderBy(i => i.Id).FirstOrDefaultAsync() is { } inscricao)
        {
            if (!await TorneioCheioAsync(ctx, torneio, ehDupla: false)) return await EntrarAsync(ctx, inscricao);
        }
        else if (torneio.LimiteDuplasTotal != null)
        {
            // Categoria com jogo marcado não recebe mais ninguém: a chave dela já saiu.
            var esperando = await ctx.Duplas.Include(d => d.Categoria)
                .Where(d => d.Categoria.TorneioId == torneio.Id && d.EmListaDeEspera
                    && !ctx.Partidas.Any(p => p.CategoriaId == d.CategoriaId))
                .OrderBy(d => d.Id).ToListAsync();
            foreach (var d in esperando)
                if (!await EstaCheioAsync(ctx, d.Categoria, torneio, ehDupla: true)) return await EntrarAsync(ctx, d);

            var esperandoAmericano = await ctx.InscricoesAmericanas.Include(i => i.Categoria)
                .Where(i => i.Categoria.TorneioId == torneio.Id && i.EmListaDeEspera
                    && !ctx.Partidas.Any(p => p.CategoriaId == i.CategoriaId))
                .OrderBy(i => i.Id).ToListAsync();
            foreach (var i in esperandoAmericano)
                if (!await EstaCheioAsync(ctx, i.Categoria, torneio, ehDupla: false)) return await EntrarAsync(ctx, i);
        }

        return [];
    }

    public static async Task<bool> EstaCheioAsync(DbPadelContext ctx, Categoria categoria, Torneio torneio, bool ehDupla)
    {
        if (categoria.LimiteDuplas is int limite)
        {
            int naCategoria = ehDupla
                ? await ctx.Duplas.CountAsync(d => d.CategoriaId == categoria.Id && !d.EmListaDeEspera)
                : await ctx.InscricoesAmericanas.CountAsync(i => i.CategoriaId == categoria.Id && !i.EmListaDeEspera);
            if (naCategoria >= limite) return true;
        }

        return await TorneioCheioAsync(ctx, torneio, ehDupla);
    }

    private static async Task<bool> TorneioCheioAsync(DbPadelContext ctx, Torneio torneio, bool ehDupla) =>
        torneio.LimiteDuplasTotal is int limite
        && limite <= (ehDupla
            ? await ctx.Duplas.CountAsync(d => d.Categoria.TorneioId == torneio.Id && !d.EmListaDeEspera)
            : await ctx.InscricoesAmericanas.CountAsync(i => i.Categoria.TorneioId == torneio.Id && !i.EmListaDeEspera));

    private static async Task<List<int>> EntrarAsync(DbPadelContext ctx, Dupla dupla)
    {
        dupla.EmListaDeEspera = false;
        await ctx.SaveChangesAsync();
        return dupla.Jogador2Id is int j2 ? [dupla.Jogador1Id, j2] : [dupla.Jogador1Id];
    }

    private static async Task<List<int>> EntrarAsync(DbPadelContext ctx, InscricaoAmericana inscricao)
    {
        inscricao.EmListaDeEspera = false;
        await ctx.SaveChangesAsync();
        return [inscricao.JogadorId];
    }
}
