using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Controllers
{
    public partial class TorneiosController
    {
        // Junta o que a Details JÁ calculou (ViewBag) com os jogos. Chamar por último: depende do
        // que veio antes. O que o cartão diz mora em Services/ProximoPasso.
        private async Task<ProximoPasso.Cartao?> MontarProximoPassoAsync(Torneio torneio)
        {
            var partidas = await _context.Partidas.AsNoTracking()
                .Where(p => p.TorneioId == torneio.Id).ToListAsync();

            // A auditoria só interessa enquanto dá pra mexer sem avisar ninguém.
            var achados = torneio.Status == AprovacaoDeChaves.Pendente
                ? AuditoriaDaGrade.Conferir(torneio, partidas,
                    torneio.Categorias.SelectMany(c => c.Duplas).ToList(), await SedesAsync(torneio.Id))
                : new List<AuditoriaDaGrade.Achado>();

            return ProximoPasso.Montar(torneio, new ProximoPasso.Fatos
            {
                NuncaAbriu = ViewBag.InscricoesNuncaAbriram == true,
                PodeVerPagamento = ViewBag.PodeMarcarPorJogador == true,
                PodeVerDinheiro = ViewBag.PodeVerDinheiro == true,
                TaxaPendente = ViewBag.TaxaExternoPendente == true,
                TaxaDevendo = ViewBag.TaxaExternoDevendo == true,
                JogosQueNaoCabem = (ViewBag.PrevisaoGrade as PrevisaoGradeVM)?.JogosQueNaoCabem ?? 0,
                JogosSemHorario = ViewBag.PlanejamentoSemHorario as int? ?? 0,
                JogosNoImpedimento = achados.Count(a => a.Regra == AuditoriaDaGrade.Impedimento),
                PessoasEmDoisJogos = achados.Count(a => a.Regra == AuditoriaDaGrade.PessoaEmDoisJogos),
                PorQueNaoFechaOAmericano = ViewBag.PorQueNaoFechaOAmericano as string,
                Americanas = ViewBag.InscricoesAmericanas as List<InscricaoAmericana> ?? new(),
                Partidas = partidas,
            }, DateTime.Now);
        }
    }
}
