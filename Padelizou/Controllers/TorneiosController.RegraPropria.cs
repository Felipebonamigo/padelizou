using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Services;

namespace Padelizou.Controllers
{
    // A TELA DA CATEGORIA COM REGRA PRÓPRIA (01/12/2026) — PR 4 de 4. 🗣️ Felipe: "Professor e Aluno" e
    // "Professor e Presidente", *"como se fosse um torneio à parte"*. O que cada campo faz mora em
    // Models/Categoria (blocos de pontuação, TodosContraTodos, ForaDoRanking, HorariosPreferidos).
    public partial class TorneiosController
    {
        // Os mesmos tetos de sempre pra um jogo de padel: até 5 sets, até 15 games.
        private const int MaximoDeSetsDaCategoria = 5;
        private const int MaximoDeGamesDaCategoria = 15;

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarRegraPropria(int categoriaId, bool todosContraTodos, bool foraDoRanking,
            int? setsGrupos, int? gamesGrupos, int? tbGrupos,
            int? setsMataMata, int? gamesMataMata, int? tbMataMata,
            int? setsFinal, int? gamesFinal, int? tbFinal,
            DateTime[] faixaDia, TimeSpan?[] faixaDe, TimeSpan?[] faixaAte)
        {
            var categoria = await _context.Categorias.FirstOrDefaultAsync(c => c.Id == categoriaId);
            if (categoria == null) return NotFound();
            if (!await EhOrganizadorAsync(categoria.TorneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();

            var avisos = new List<string>();

            // ⚠️ FORMATO E RANKING SÓ ANTES DO SORTEIO DA CATEGORIA: com jogo criado, ligar o todos
            // contra todos desmancharia grupos e mata-mata, e tirar do ranking deixaria o Padelímetro
            // com pontos já aplicados de jogos que "não contam". A pontuação pode mudar a qualquer hora
            // (vale pros jogos que ainda vão ser marcados, como o formato trocado na hora).
            bool jaSorteou = await _context.Partidas.AnyAsync(p => p.CategoriaId == categoriaId);
            if (jaSorteou && (todosContraTodos != categoria.TodosContraTodos || foraDoRanking != categoria.ForaDoRanking))
                avisos.Add("Formato (todos contra todos) e ranking não mudam depois do sorteio da categoria.");
            else
            {
                categoria.TodosContraTodos = todosContraTodos;
                categoria.ForaDoRanking = foraDoRanking;
            }

            (int? Sets, int? Games, int? TieBreak) Bloco(string nome, int? sets, int? games, int? tb)
            {
                if (games is not int g) return (null, null, null);   // vazio = segue o torneio
                int s = sets ?? 1;
                if (g < 1 || g > MaximoDeGamesDaCategoria || s < 1 || s > MaximoDeSetsDaCategoria)
                {
                    avisos.Add($"{nome}: use de 1 a {MaximoDeSetsDaCategoria} sets e de 1 a {MaximoDeGamesDaCategoria} games — ficou seguindo o torneio.");
                    return (null, null, null);
                }
                return (s, g, TieBreakDoJogo.AlvoValido(tb ?? TieBreakDoJogo.Desligado));
            }

            (categoria.SetsGruposProprio, categoria.GamesGruposProprio, categoria.PontosTieBreakGruposProprio) =
                Bloco("Grupos", setsGrupos, gamesGrupos, tbGrupos);
            (categoria.SetsMataMataProprio, categoria.GamesMataMataProprio, categoria.PontosTieBreakMataMataProprio) =
                Bloco("Mata-mata", setsMataMata, gamesMataMata, tbMataMata);
            (categoria.SetsFinalProprio, categoria.GamesFinalProprio, categoria.PontosTieBreakFinalProprio) =
                Bloco("Final", setsFinal, gamesFinal, tbFinal);

            // As faixas: linha incompleta (sem as duas horas) é linha em branco do formulário; fim
            // antes do início é erro de digitação e não vira faixa — vira aviso.
            var faixas = new List<(DateTime Inicio, DateTime Fim)>();
            for (int i = 0; i < faixaDia.Length; i++)
            {
                var de = i < faixaDe.Length ? faixaDe[i] : null;
                var ate = i < faixaAte.Length ? faixaAte[i] : null;
                if (de is not TimeSpan inicio || ate is not TimeSpan fim) continue;
                if (fim <= inicio)
                {
                    avisos.Add($"Faixa de {faixaDia[i]:dd/MM} com o fim antes do início ({inicio:hh\\:mm} até {fim:hh\\:mm}) — não entrou.");
                    continue;
                }
                faixas.Add((faixaDia[i].Date + inicio, faixaDia[i].Date + fim));
            }
            categoria.HorariosPreferidos = HorariosPreferidosDaCategoria.Escrever(faixas);

            await _context.SaveChangesAsync();

            if (avisos.Count > 0) TempData["Erro"] = string.Join(" ", avisos);
            else TempData["Sucesso"] = $"Regra própria de \"{categoria.Nome}\" salva.";
            return RedirectToAction("Details", "Torneios", new { id = categoria.TorneioId }, fragment: $"categoria-{categoria.Id}");
        }
    }
}
