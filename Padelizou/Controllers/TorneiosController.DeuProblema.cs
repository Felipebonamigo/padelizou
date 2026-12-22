using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Controllers
{
    public partial class TorneiosController
    {
        // Só leitura: quem age são as ações de sempre, cada uma com a própria checagem de dono.
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> DeuProblema(int id, string? o = null, string? quadra = null)
        {
            if (!await _context.Torneios.AnyAsync(t => t.Id == id)) return NotFound();
            if (!await EhOrganizadorAsync(id, ObterJogadorIdLogado() ?? 0)) return Forbid();

            var torneio = await _context.Torneios.AsNoTracking()
                .Include(t => t.Categorias)
                .FirstAsync(t => t.Id == id);

            // Antes de a chave sair não há jogo em que dar problema: tudo se resolve no painel.
            if (!AprovacaoDeChaves.ChavePublicada(torneio)) return RedirectToAction("Details", new { id });

            var jogos = await _context.Partidas.AsNoTracking()
                .Include(p => p.Categoria)
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
                .Where(p => p.TorneioId == id)
                .ToListAsync();

            return View(new DeuProblemaVM
            {
                Torneio = torneio,
                Opcao = Services.DeuProblema.Opcoes.FirstOrDefault(x => x.Chave == o),
                Jogos = jogos,
                Quadras = await QuadrasEmUsoAsync(id),
                QuadraEscolhida = quadra,
                Agora = DateTime.Now,
            });
        }
    }
}
