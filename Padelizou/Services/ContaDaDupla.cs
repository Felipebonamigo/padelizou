using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Services;

// UMA CONTA SÓ POR INSCRIÇÃO DE DUPLA (26/12/2026): quanto ela deve, quanto entrou e quanto falta.
//
// O dinheiro chega por dois caminhos: o app (Pagamento confirmado) e a mão de quem organiza
// (PagamentoManualDoJogador). Cada tela somava um dos dois. `Dupla.Pago` passou a ser o RESULTADO daqui,
// gravado quando algo muda, porque chave, lembrete e pendências filtram por ele no banco.
//
// O que a marca de um jogador vale: a parte dele. E todos acertados, com ao menos um pela mão de quem
// organiza, é inscrição quitada: quem recebeu por fora sabe o que o sistema não sabe.
public sealed record ContaDaDupla(decimal Devido, decimal Falta, bool TemDinheiro, bool TemParceiro,
    PagamentoPorJogador.Situacao Jogadores, IReadOnlyList<ContaDaDupla.Entrada> Entradas)
{
    public sealed record Entrada(int JogadorId, decimal Valor, bool PeloApp);

    public decimal Entrou => Devido - Falta;
    public bool Quitada => TemDinheiro && Falta <= 0m;
    public bool Parcial => TemDinheiro && Falta > 0m;

    // Quanto cobrar de cada um: quem já acertou não deve, e se só um deve, ele deve tudo o que falta.
    public decimal Falta1 => !TemParceiro ? Falta : Jogadores.Jogador1Pago && !Jogadores.Jogador2Pago ? 0m
        : Jogadores.Jogador2Pago ? Falta : Math.Min(Jogadores.Parte1, Falta);
    public decimal Falta2 => !TemParceiro ? 0m : Jogadores.Jogador2Pago && !Jogadores.Jogador1Pago ? 0m
        : Jogadores.Jogador1Pago ? Falta : Math.Min(Jogadores.Parte2, Falta);

    // `valeAPalavra`: "Pago" sem dinheiro no app nem marca é a palavra de quem organiza, de antes desta
    // conta existir, e vale. Quem está RECALCULANDO o "Pago" passa false, senão ele se provaria sozinho.
    public static ContaDaDupla Calcular(Torneio torneio, Dupla dupla, PagamentoPorJogador.Situacao jogadores,
        IEnumerable<PagamentoManualDoJogador> marcas, IEnumerable<Pagamento> confirmados, bool valeAPalavra = true)
    {
        var devido = PrecoDaInscricao.DaDupla(torneio, dupla);
        var peloApp = confirmados.ToList();
        var app = QuitacaoDaInscricao.JaPago(peloApp);

        var atuais = new List<(int Id, decimal Parte)> { (dupla.Jogador1Id, jogadores.Parte1) };
        if (dupla.Jogador2Id is int j2) atuais.Add((j2, jogadores.Parte2));

        decimal DoApp(int id) => peloApp.Where(p => p.JogadorId == id).Sum(p => p.Valor);
        var idsMarcados = marcas.Select(m => m.JogadorId).ToHashSet();
        var marcados = atuais.Where(a => idsMarcados.Contains(a.Id)).ToList();
        var porFora = marcados.Select(m => new Entrada(m.Id, Math.Max(0m, m.Parte - DoApp(m.Id)), PeloApp: false)).ToList();

        decimal falta =
            valeAPalavra && dupla.Pago && app <= 0m ? 0m
            : marcados.Count > 0 && atuais.All(a => idsMarcados.Contains(a.Id) || DoApp(a.Id) > 0m) ? 0m
            : QuitacaoDaInscricao.Falta(devido, app + porFora.Sum(e => e.Valor));

        return new ContaDaDupla(devido, falta,
            TemDinheiro: app > 0m || marcados.Count > 0 || (valeAPalavra && dupla.Pago),
            TemParceiro: dupla.Jogador2Id != null,
            jogadores,
            peloApp.Select(p => new Entrada(p.JogadorId, p.Valor, PeloApp: true)).Concat(porFora.Where(e => e.Valor > 0m)).ToList());
    }

    // `ignorar`: o pagamento que está sendo desfeito. `chegando`: o que acabou de confirmar e ainda não
    // está gravado com o vínculo.
    public static async Task<Dictionary<int, ContaDaDupla>> DeAsync(DbPadelContext ctx, Torneio torneio,
        IReadOnlyCollection<Dupla> duplas, bool valeAPalavra = true, int? ignorar = null, Pagamento? chegando = null)
    {
        if (duplas.Count == 0) return new();

        var ids = duplas.Select(d => d.Id).ToList();
        var marcas = await ctx.PagamentosManuaisDeJogador.Where(m => ids.Contains(m.DuplaId)).ToListAsync();
        var confirmados = (await CobrancaDaDupla.ConfirmadosDe(ctx, ids).ToListAsync())
            .Where(p => p.Id != ignorar && p.Id != chegando?.Id).ToList();
        if (chegando != null) confirmados.Add(chegando);

        // A parte de cada um depende de quem repete no torneio, e pra isso é preciso ver as outras
        // inscrições dele, não só as pedidas.
        var paraAParte = duplas.ToList();
        if (torneio.PermiteMultiplasCategorias && torneio.PrecoSegundaInscricao != null)
            paraAParte.AddRange(await ctx.Duplas.AsNoTracking()
                .Where(d => d.Categoria.TorneioId == torneio.Id && d.NomeTime == null && !ids.Contains(d.Id))
                .ToListAsync());

        var retrato = PagamentoPorJogador.Retrato(torneio, paraAParte, marcas, confirmados);

        return duplas.ToDictionary(d => d.Id, d => Calcular(torneio, d, retrato[d.Id],
            marcas.Where(m => m.DuplaId == d.Id),
            confirmados.Where(p => p.ReferenciaId == d.Id), valeAPalavra));
    }

    public static async Task<ContaDaDupla> DeAsync(DbPadelContext ctx, Torneio torneio, Dupla dupla,
        bool valeAPalavra = true, int? ignorar = null, Pagamento? chegando = null) =>
        (await DeAsync(ctx, torneio, new[] { dupla }, valeAPalavra, ignorar, chegando))[dupla.Id];
}
