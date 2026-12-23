using Microsoft.AspNetCore.Mvc;

namespace padelizou.Controllers
{
    // Liga/desliga a Gestão Padelizou de um torneio (ver Torneio.GestaoPadelizou). Só o RAIZ:
    // muda a taxa que o clube paga, e taxa é dinheiro — mesma régua de PodeVerDinheiro.
    //
    // ⚠️ Vale pras cobranças CRIADAS DEPOIS. Cada Pagamento grava a própria comissão quando
    // nasce, então o que já foi cobrado fica com a taxa de quando foi cobrado.
    public partial class AdminController
    {
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AlternarGestaoPadelizou(int torneioId, bool ligar)
        {
            if (await ObterJogadorAdminRaizAsync() == null) return Forbid();

            var torneio = await _context.Torneios.FindAsync(torneioId);
            if (torneio == null) return NotFound();

            // Por fora não há split: os 20% não teriam de onde sair.
            if (ligar && torneio.FormaPagamento == Padelizou.Services.FormaDePagamentoDoTorneio.Externo)
            {
                TempData["Erro"] = "A Gestão Padelizou precisa do pagamento pelo site — este torneio recebe por fora.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            torneio.GestaoPadelizou = ligar;
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = ligar
                ? "Gestão Padelizou ligada: as próximas inscrições pagam a taxa da gestão."
                : "Gestão Padelizou desligada: as próximas inscrições voltam à taxa da forma de recebimento.";
            return RedirectToAction("Details", "Torneios", new { id = torneioId });
        }
    }
}
