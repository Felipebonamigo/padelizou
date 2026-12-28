using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Services;

// A FATURA DE "PAGAR DEPOIS" AINDA TEM MOTIVO? (27/12/2026)
//
// Só enquanto a inscrição existe, quem abriu continua nela e o valor é um que ela deve: tudo o que falta
// ou a parte de uma pessoa. Fora disso ela cobra quem já pagou, quem saiu ou o preço de antes.
//
// ⚠️ UMA REGRA SÓ, perguntada por todos (webhook, saída, tela de pagar, lembrete e a conferência do
// PagamentoExpiradoBackgroundService). Lembrar de cancelar em cada porta foi o que não funcionou.
public static class FaturaAberta
{
    public const string Tipo = "TorneioPagarDepois";

    // "Cancelado" fica de fora: a maioria já foi apagada no Asaas, e pedir de novo a cada volta seria à toa.
    public static async Task<List<Pagamento>> SemMotivoAsync(DbPadelContext ctx, int? torneioId = null, int? pagamentoId = null,
        DateTime? venceuDepoisDe = null)
    {
        var abertas = await ctx.Pagamentos
            .Where(p => p.Tipo == Tipo && (p.Status == "Pendente" || p.Status == "Expirado")
                && (torneioId == null || p.TorneioId == torneioId)
                && (pagamentoId == null || p.Id == pagamentoId)
                && (venceuDepoisDe == null || p.ExpiraEm > venceuDepoisDe))
            .ToListAsync();

        var perdidas = new List<Pagamento>();
        foreach (var doTorneio in abertas.GroupBy(p => p.TorneioId))
        {
            var torneio = doTorneio.Key is int id ? await ctx.Torneios.FindAsync(id) : null;
            if (torneio == null) continue;

            var alvos = doTorneio.Select(p => (Fatura: p, Dados: Alvo(p))).Where(a => a.Dados != null).ToList();
            var duplaIds = alvos.Select(a => a.Dados!.DuplaId).OfType<int>().Distinct().ToList();
            var americanaIds = alvos.Select(a => a.Dados!.InscricaoAmericanaId).OfType<int>().Distinct().ToList();

            var duplas = await ctx.Duplas.Where(d => duplaIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id);
            var contas = await ContaDaDupla.DeAsync(ctx, torneio, duplas.Values);
            var americanas = await ctx.InscricoesAmericanas.Where(i => americanaIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);

            foreach (var (fatura, dados) in alvos)
            {
                bool vale = torneio.CanceladoEm == null
                    && (dados!.DuplaId is int d ? duplas.TryGetValue(d, out var dupla) && ValeNaDupla(torneio, dupla, contas[d], fatura)
                        : dados.InscricaoAmericanaId is not int a || (americanas.TryGetValue(a, out var i) && ValeNoAmericano(torneio, i, fatura)));
                if (!vale) perdidas.Add(fatura);
            }
        }

        return perdidas;
    }

    private static bool ValeNaDupla(Torneio torneio, Dupla dupla, ContaDaDupla conta, Pagamento fatura)
    {
        if (fatura.JogadorId != dupla.Jogador1Id && fatura.JogadorId != dupla.Jogador2Id) return false;
        if (conta.Falta <= 0m) return false;

        var preco = Preco(torneio, fatura);
        return preco == conta.Falta
            || (preco < conta.Falta
                && (preco == PrecoDaInscricao.PorPessoa(torneio, false) || preco == PrecoDaInscricao.PorPessoa(torneio, true)));
    }

    // Sem valor gravado (inscrição antiga) não há com o que comparar: fica como está.
    private static bool ValeNoAmericano(Torneio torneio, InscricaoAmericana inscricao, Pagamento fatura) =>
        !inscricao.Pago && fatura.JogadorId == inscricao.JogadorId
        && (inscricao.ValorInscricao == null || inscricao.ValorInscricao == Preco(torneio, fatura));

    // Torneio antigo podia somar a taxa por cima (Models/Torneio.ModoComissao): ali o preço é o repasse.
    private static decimal Preco(Torneio torneio, Pagamento fatura) =>
        torneio.ModoComissao == "Somada" ? fatura.ValorRepasse : fatura.Valor;

    private static DadosPagamentoDeInscricao? Alvo(Pagamento pagamento)
    {
        if (string.IsNullOrWhiteSpace(pagamento.DadosInscricao)) return null;
        try { return JsonSerializer.Deserialize<DadosPagamentoDeInscricao>(pagamento.DadosInscricao); }
        catch (JsonException) { return null; }   // quem lê pra valer já registra no log
    }
}
