using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Services;

// O DINHEIRO CHEGOU: AINDA DÁ PRA INSCREVER? (28/12/2026)
//
// No torneio que cobra na inscrição, a dupla só nasce quando o pagamento confirma, e até lá o torneio pode ter
// fechado, sorteado ou já ter a pessoa. Devolve o motivo pra não inscrever, ou null.
//
// ⚠️ Lotado NÃO é motivo: quem paga e acha cheio entra na lista de espera, como sempre foi.
public static class PagamentoAtrasado
{
    // Completa a frase "não deu pra inscrever: ...".
    public static async Task<string?> MotivoAsync(DbPadelContext ctx, DadosInscricaoTorneio dados)
    {
        var torneio = await ctx.Torneios.FindAsync(dados.TorneioId);
        if (torneio == null) return "o torneio não existe mais";
        if (torneio.CanceladoEm != null || CancelamentoDoTorneio.EstaCancelado(torneio.Status)) return "o torneio foi cancelado";
        if (!await ctx.Categorias.AnyAsync(c => c.Id == dados.CategoriaId)) return "a categoria não existe mais";

        // Quem organiza inscreve com as inscrições encerradas, até o sorteio (ver DuplasController.Create).
        bool postaPeloOrganizador = torneio.Status == PortaDaInscricao.Fechada && dados.InscritoPorId is int quem
            && await ctx.TorneioOrganizadores.AnyAsync(o => o.TorneioId == torneio.Id && o.JogadorId == quem);
        if (!PortaDaInscricao.EstaAberta(torneio) && !postaPeloOrganizador) return "as inscrições já tinham encerrado";

        if (await ctx.Partidas.AnyAsync(p => p.CategoriaId == dados.CategoriaId)) return "a chave da categoria já tinha saído";

        var ids = dados.Jogador2Id is int j2 ? new[] { dados.Jogador1Id, j2 } : new[] { dados.Jogador1Id };
        if ((await InscricaoRepetida.ProcurarAsync(ctx, dados.CategoriaId, ids)).Count > 0
            || await ctx.InscricoesAmericanas.AnyAsync(i => i.CategoriaId == dados.CategoriaId && ids.Contains(i.JogadorId)))
            return ids.Length > 1 ? "um dos dois já está inscrito nesta categoria" : "a pessoa já está inscrita nesta categoria";

        if (await InscricaoTorneio.MotivoBloqueioMultiplasCategoriasAsync(ctx, torneio, ids) != null)
            return "cada jogador só pode estar em uma categoria, e já há inscrição em outra";

        return null;
    }

    // A aula em grupo. Aqui turma cheia É motivo: ela não cobra mais, então quem paga e acha cheio não ia
    // comprar um lugar na fila.
    public static async Task<string?> MotivoAsync(DbPadelContext ctx, DadosInscricaoAula dados)
    {
        var aula = await ctx.JogosAula.FindAsync(dados.JogoAulaId);
        if (aula == null || aula.Status != "Ativo") return "a aula foi cancelada";
        if (aula.DataHora < DateTime.Now) return "a aula já tinha acontecido";
        if (await ctx.InscricoesJogoAula.AnyAsync(i => i.JogoAulaId == aula.Id && i.JogadorId == dados.JogadorId && !i.EmListaDeEspera))
            return "a pessoa já está inscrita nesta aula";
        return await TurmaCheiaAsync(ctx, aula) ? "a turma encheu antes de o pagamento cair" : null;
    }

    public static async Task<bool> TurmaCheiaAsync(DbPadelContext ctx, JogoAula aula) =>
        aula.LimiteVagas is int limite
        && await ctx.InscricoesJogoAula.CountAsync(i => i.JogoAulaId == aula.Id && !i.EmListaDeEspera) >= limite;
}
