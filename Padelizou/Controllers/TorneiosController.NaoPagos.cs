using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Controllers
{
    // A DECISÃO SOBRE QUEM NÃO PAGOU, no fechamento das inscrições.
    //
    // ⚠️ A caixinha "quem não pagar perde a vaga" prometia exclusão automática e o sistema nunca
    // a cumpriu — ela vivia só no modelo e na tela de criação. O conserto NÃO foi passar a
    // excluir sozinho: aqui quem decide é o organizador, olhando a lista, no botão. Ver
    // Services/DecisaoSobreQuemNaoPagou.
    public partial class TorneiosController
    {
        // A lista de quem está devendo, com as duas saídas.
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> NaoPagos(int id)
        {
            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();

            var jogadorId = ObterJogadorIdLogado() ?? 0;
            if (!await EhOrganizadorAsync(id, jogadorId)) return Forbid();

            ViewBag.PodeRemover = DecisaoSobreQuemNaoPagou.PodeRemoverAgora(torneio);
            ViewBag.PorQueNaoPodeRemover = DecisaoSobreQuemNaoPagou.PorQueNaoPodeRemover;

            return View(await MontarNaoPagosAsync(torneio));
        }

        // "Vou acertar pessoalmente": ninguém sai.
        //
        // A resposta dele DESLIGA a caixinha, e isso não é atalho — é o que ela significa. Ele
        // acabou de dizer que não quer que a falta de pagamento tire ninguém; deixá-la ligada
        // faria a mesma pergunta voltar no próximo torneio copiado deste.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManterNaoPagos(int id)
        {
            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();

            var jogadorId = ObterJogadorIdLogado() ?? 0;
            if (!await EhOrganizadorAsync(id, jogadorId)) return Forbid();

            torneio.ExcluirSeNaoPagar = false;
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = "Combinado: ninguém sai por falta de pagamento. "
                + "Você pode marcar quem pagou pela aba Gerenciar, a qualquer momento.";
            return RedirectToAction("Details", new { id });
        }

        // "Remover quem não pagou": libera as vagas.
        //
        // ⚠️ AÇÃO DESTRUTIVA, e por isso ela pede a lista de volta: o formulário devolve os ids
        // que o organizador VIU na tela, e só esses saem. Sem isso, alguém que pagou entre a
        // abertura da página e o clique — Pix cai em segundos — sairia junto, e a tela dele
        // nunca teria mostrado esse nome.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoverNaoPagos(int id, int[] duplaIds, int[] americanaIds,
            int[]? comDinheiroIds = null)
        {
            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();

            var jogadorId = ObterJogadorIdLogado() ?? 0;
            if (!await EhOrganizadorAsync(id, jogadorId)) return Forbid();

            if (!DecisaoSobreQuemNaoPagou.PodeRemoverAgora(torneio))
            {
                TempData["Erro"] = DecisaoSobreQuemNaoPagou.PorQueNaoPodeRemover;
                return RedirectToAction("Details", new { id });
            }

            var motivo = $"Sua inscrição em {torneio.Nome} foi removida porque não foi paga até o "
                       + "prazo. Se você já tinha acertado, fale com o organizador.";

            // ⚠️ A condição de "não pago" é conferida DE NOVO aqui, contra o banco. A lista da
            // tela diz o que ELE quis remover; quem manda sobre o pagamento é o banco no instante
            // do clique. Confiar só no formulário deixaria a remoção a um POST montado à mão de
            // distância de tirar gente paga.
            var duplas = await _context.Duplas
                .Where(d => duplaIds.Contains(d.Id) && d.Categoria.TorneioId == id
                         && !d.Pago && !d.EmListaDeEspera && d.NomeTime == null)
                .Include(d => d.Jogador1).Include(d => d.Jogador2)
                .ToListAsync();

            // Quem pagou só uma parte sai apenas se a tela mostrou isso: Pix cai em segundos, e remover
            // calado deixaria dinheiro a devolver que ninguém viu.
            var contas = await ContaDaDupla.DeAsync(_context, torneio, duplas);
            var pagaramAgora = duplas
                .Where(d => contas[d.Id].Falta <= 0m || (contas[d.Id].TemDinheiro && comDinheiroIds?.Contains(d.Id) != true))
                .ToList();
            duplas = duplas.Except(pagaramAgora).ToList();

            foreach (var dupla in duplas)
                // ⚠️ O motivo é `NaoPagou` mesmo sendo o organizador quem clica: no histórico
                // o que importa é POR QUE a vaga abriu, e aqui foi o prazo do pagamento. O
                // `quemPediuId` guarda quem apertou, que é outra pergunta.
                await TirarDuplaDoTorneioAsync(dupla, torneio, motivo,
                    MotivoDaSaida.NaoPagou, ObterJogadorIdLogado());

            var americanas = await _context.InscricoesAmericanas
                .Where(i => americanaIds.Contains(i.Id) && i.Categoria.TorneioId == id
                         && !i.Pago && !i.EmListaDeEspera)
                .ToListAsync();

            if (americanas.Count > 0)
            {
                var avisados = americanas.Select(i => i.JogadorId).ToList();
                // As categorias afetadas, ANTES do remove — depois dele não dá mais pra
                // perguntar "de qual categoria essa inscrição era". Com repetição: três que saem chamam três.
                var categoriasAfetadas = americanas.Select(i => i.CategoriaId).ToList();

                _context.InscricoesAmericanas.RemoveRange(americanas);
                await _context.SaveChangesAsync();
                await _pagamentos.CancelarFaturasSemMotivoAsync(id);
                await AvisarAsync(avisados, "Você saiu do torneio", motivo, id, alcance: AlcanceDoAviso.AppSemEmail);

                // ⚠️ Achado de 21/08/2026: até então esta varredura em lote nunca chamava a
                // lista de espera — quem esperava vaga numa categoria de Americano continuava
                // esperando mesmo depois de vagas terem se aberto aqui. Mesma régua da remoção
                // individual (TirarDuplaDoTorneioAsync → PromoverDaListaDeEsperaAsync).
                foreach (var categoriaId in categoriasAfetadas)
                    await PromoverDaListaDeEsperaAsync(categoriaId, torneio);
            }

            int total = duplas.Count + americanas.Count;

            // A pergunta foi respondida; a caixinha não precisa voltar a perguntar neste torneio. Se
            // sobrou quem pagou só uma parte, ela não foi.
            if (pagaramAgora.All(d => contas[d.Id].Falta <= 0m)) torneio.PerguntaDeNaoPagosEm ??= DateTime.Now;
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = total == 0
                ? pagaramAgora.Count > 0 ? "Nenhuma inscrição foi removida." : "Nenhuma inscrição foi removida — nesse meio-tempo os pagamentos foram acertados."
                : total == 1
                    ? "1 inscrição removida e a vaga liberada."
                    : $"{total} inscrições removidas e as vagas liberadas.";
            if (pagaramAgora.Count > 0)
                TempData["Sucesso"] += " Entrou pagamento nesse meio-tempo e não saíram: "
                    + $"{string.Join(", ", pagaramAgora.Select(d => d.NomeDeExibicao))}. Confira de novo.";

            return RedirectToAction("Details", new { id });
        }

        private async Task<NaoPagosVM> MontarNaoPagosAsync(Torneio torneio)
        {
            // ⚠️ No Americano individual a tabela Dupla guarda o PAR DA RODADA, não a inscrição —
            // varrê-la ali ofereceria pra remoção uma partida jogada. Mesma régua do lembrete.
            var duplas = LembreteDeInscricaoNaoPaga.AInscricaoEhDupla(torneio)
                ? await _context.Duplas
                    .Include(d => d.Jogador1).Include(d => d.Jogador2).Include(d => d.Categoria)
                    .Where(d => d.Categoria.TorneioId == torneio.Id
                             && !d.Pago && !d.EmListaDeEspera && d.NomeTime == null)
                    .OrderBy(d => d.Categoria.Nome).ThenBy(d => d.Id)
                    .ToListAsync()
                : new List<Dupla>();

            var americanas = await _context.InscricoesAmericanas
                .Include(i => i.Jogador).Include(i => i.Categoria)
                .Where(i => i.Categoria.TorneioId == torneio.Id && !i.Pago && !i.EmListaDeEspera)
                .OrderBy(i => i.Categoria.Nome).ThenBy(i => i.Id)
                .ToListAsync();

            var contas = await ContaDaDupla.DeAsync(_context, torneio, duplas);
            string QuemPagou(Dupla d) => string.Join("; ", contas[d.Id].Entradas.Select(e =>
                (e.JogadorId == d.Jogador1Id ? d.Jogador1.ComoChamar
                    : e.JogadorId == d.Jogador2Id ? d.Jogador2!.ComoChamar : "quem saiu da dupla")
                + $" pagou {e.Valor:C} " + (e.PeloApp ? "pelo app" : "por fora")));

            return new NaoPagosVM
            {
                Torneio = torneio,
                Duplas = duplas.Where(d => contas[d.Id].Falta > 0m).Select(d => new NaoPagosVM.Linha
                {
                    Id = d.Id,
                    Nome = d.NomeDeExibicao,
                    Categoria = d.Categoria.Nome,
                    Valor = contas[d.Id].Falta,
                    JaEntrou = contas[d.Id].Entrou,
                    QuemPagou = QuemPagou(d),
                }).ToList(),
                Americanas = americanas.Select(i => new NaoPagosVM.Linha
                {
                    Id = i.Id,
                    Nome = i.Jogador.NomeNaTela,
                    Categoria = i.Categoria.Nome,
                    Valor = PrecoDaInscricao.DaInscricaoAmericana(torneio, i),
                }).ToList(),
            };
        }
    }
}
