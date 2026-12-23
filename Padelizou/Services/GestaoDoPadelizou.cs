using Padelizou.Models;

namespace Padelizou.Services;

// Gestão Padelizou: o que o sistema sabe sobre o plano além da taxa (que mora em
// CobrancaDoTorneio). Ver o comentário de Torneio.GestaoPadelizou.
public static class GestaoDoPadelizou
{
    // Quanto falta pro mínimo do plano, a partir da taxa JÁ CONFIRMADA. Nulo quando o torneio
    // não é da gestão ou o mínimo já foi alcançado — a tela só fala quando há o que acertar.
    //
    // atalho: o mínimo é acertado por fora com o clube (decisão de 23/12/2026); o sistema só
    // avisa. Se virar rotina, a saída é uma cobrança da diferença como a TaxaDoTorneioExterno.
    public static decimal? FaltaParaOMinimo(Torneio torneio, decimal taxaPaga, TaxasExibicao taxas)
    {
        if (!torneio.GestaoPadelizou) return null;
        var falta = taxas.MinimoDaGestao - taxaPaga;
        return falta > 0m ? falta : null;
    }
}
