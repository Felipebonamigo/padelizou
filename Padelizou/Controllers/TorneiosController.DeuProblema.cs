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

            var quadras = await QuadrasEmUsoAsync(id);
            return View(new DeuProblemaVM
            {
                Torneio = torneio,
                Opcao = Services.DeuProblema.Opcoes.FirstOrDefault(x => x.Chave == o),
                Jogos = jogos,
                Quadras = quadras,
                QuadraEscolhida = quadra,
                Plano = quadra != null && quadras.Contains(quadra) ? await PlanejarQuadraAsync(torneio, quadra, jogos) : null,
                Agora = DateTime.Now,
            });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EsvaziarQuadra(int id, string quadra)
        {
            if (!await PodeOperarODiaDeJogoAsync(id, ObterJogadorIdLogado() ?? 0)) return Forbid();
            var torneio = await _context.Torneios.FirstOrDefaultAsync(t => t.Id == id);
            if (torneio == null) return NotFound();

            var jogos = await _context.Partidas.Where(p => p.TorneioId == id).ToListAsync();
            var plano = await PlanejarQuadraAsync(torneio, quadra, jogos);

            // A câmera é da quadra: o mapa sai dos jogos como estão ANTES (Services/TransmissaoDaQuadra).
            var cameras = TransmissaoDaQuadra.PorQuadra(jogos);
            foreach (var (jogo, para) in plano.Jogos)
            {
                TrocaDeQuadra.Mudar(jogo, para, null, cameras);
                ReservasDeHorario.FixarNaMao(_context, jogo, jogos);
            }
            foreach (var (previsto, para) in plano.Previstos) previsto.NomeQuadra = para;
            await _context.SaveChangesAsync();

            var ficaram = plano.SemLugar == 0 ? ""
                : $" {(plano.SemLugar == 1 ? "1 jogo continua" : $"{plano.SemLugar} jogos continuam")} na {quadra}: "
                  + "não há outra quadra livre no horário. Mude à mão ou empurre os horários.";
            if (plano.Saem == 0) TempData["Erro"] = $"Nenhum jogo saiu da {quadra}.{ficaram}";
            else TempData["Sucesso"] =
                $"{(plano.Saem == 1 ? "1 jogo saiu" : $"{plano.Saem} jogos saíram")} da {quadra}, no mesmo horário.{ficaram}";
            return RedirectToAction("Jogos", new { id });
        }

        private async Task<Services.DeuProblema.PlanoDaQuadra> PlanejarQuadraAsync(Models.Torneio torneio, string quadra,
            List<Models.Partida> jogos) =>
            Services.DeuProblema.Esvaziar(torneio, quadra, jogos,
                await ReservasDeHorario.DoTorneio(_context, torneio.Id).ToListAsync(),
                await QuadrasEmUsoAsync(torneio.Id), await SedesAsync(torneio.Id));
    }
}
