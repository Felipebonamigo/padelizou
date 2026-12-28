using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Filters;
using Padelizou.Models;
using Padelizou.Services;
using System.Security.Claims;

namespace padelizou.Controllers
{
    // Jogo Aula — professor publica uma aula/turma por categoria, com inscrição e lista de
    // espera dentro do app, notificando quem tem NotificarJogoAula marcado.
    [Authorize]
    [ExigePlanoAtivo]
    public class JogoAulaController : Controller
    {
        private readonly DbPadelContext _context;
        private readonly IPushNotificationService _pushService;
        private readonly IPagamentoInscricaoService _pagamentos;
        private readonly PlanoProfessorSettings _plano;
        private readonly ILogger<JogoAulaController> _logger;

        // Sem IEmailService de propósito, mesmo motivo do DuplasController: quem manda e-mail
        // aqui é o funil de avisos. Voltar a injetar isto é o caminho pro envio em dobro.
        public JogoAulaController(DbPadelContext context,
            IPushNotificationService pushService, IPagamentoInscricaoService pagamentos,
            Microsoft.Extensions.Options.IOptions<PlanoProfessorSettings> plano,
            ILogger<JogoAulaController> logger)
        {
            _context = context;
            _pushService = pushService;
            _pagamentos = pagamentos;
            _plano = plano.Value;
            _logger = logger;
        }

        private int ObterJogadorIdLogado() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        private async Task<int?> ObterProfessorLogadoAsync()
        {
            var userId = ObterJogadorIdLogado();
            var jogador = await _context.Jogadores.FindAsync(userId);
            return jogador != null && jogador.IsProfessor ? userId : null;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var jogos = await _context.JogosAula
                .Include(j => j.Professor)
                .Include(j => j.LocalAula)
                .Include(j => j.CategoriaPadrao)
                .Where(j => j.Status == "Ativo" && j.DataHora >= DateTime.Now)
                .OrderBy(j => j.DataHora)
                .ToListAsync();

            return View(jogos);
        }

        [HttpGet]
        public async Task<IActionResult> Detalhes(int id)
        {
            var meuId = ObterJogadorIdLogado();
            var jogo = await _context.JogosAula
                .Include(j => j.Professor)
                .Include(j => j.LocalAula)
                .Include(j => j.CategoriaPadrao)
                .FirstOrDefaultAsync(j => j.Id == id);
            if (jogo == null) return NotFound();

            var inscricoes = await _context.InscricoesJogoAula
                .Include(i => i.Jogador)
                .Where(i => i.JogoAulaId == id)
                .OrderBy(i => i.InscritoEm)
                .ToListAsync();
            ViewBag.Inscricoes = inscricoes;
            ViewBag.MinhaInscricao = await _context.InscricoesJogoAula
                .FirstOrDefaultAsync(i => i.JogoAulaId == id && i.JogadorId == meuId);
            ViewBag.SouOProfessor = jogo.ProfessorId == meuId;
            ViewBag.Pagou = jogo.ProfessorId != meuId ? new Dictionary<int, decimal>()
                : (await PagouAsync(id)).Where(p => inscricoes.Any(i => i.JogadorId == p.Key)).ToDictionary();

            // Valor final anunciado: o aluno precisa ver na tela o mesmo que será cobrado no
            // checkout, e não descobrir a taxa só depois de clicar em inscrever.
            //
            // Professor com condições de assinante: a taxa muda com a forma que o aluno
            // declarar (Pix/boleto mais barato que cartão) — a tela pergunta e mostra o
            // total de cada opção. Avulso: taxa única, forma aberta, nada a perguntar.
            bool condAssinante = PlanoDoProfessor.CondicoesDeAssinante(jogo.Professor, DateTime.Now, _plano);
            bool cobraOnline = _pagamentos.PodeCobrarAula(jogo, jogo.Professor);
            ViewBag.CobraOnline = cobraOnline;
            ViewBag.EscolheFormaAula = condAssinante && cobraOnline;

            var cobrancaPadrao = PlanoDoProfessor.CobrancaDaAula(
                jogo.Professor, CobrancaDoTorneio.EscolhaPix, DateTime.Now, _plano);
            var exibicao = _pagamentos.CalcularExibicao(jogo.Preco ?? 0m, "Aula", jogo.Professor,
                percentual: condAssinante ? cobrancaPadrao.Percentual : null);
            ViewBag.PrecoTotal = exibicao?.Total;
            ViewBag.TaxaServico = exibicao?.Taxa;

            if (condAssinante)
            {
                var cobrancaCartao = PlanoDoProfessor.CobrancaDaAula(
                    jogo.Professor, CobrancaDoTorneio.EscolhaCartao, DateTime.Now, _plano);
                ViewBag.PrecoTotalCartao = _pagamentos.CalcularExibicao(jogo.Preco ?? 0m, "Aula",
                    jogo.Professor, percentual: cobrancaCartao.Percentual)?.Total;
            }

            return View(jogo);
        }

        [HttpGet]
        [AgendaDoProfessor]
        public async Task<IActionResult> Publicar()
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            ViewBag.MeusLocais = await _context.LocaisAula.Where(l => l.ProfessorId == professorId && l.Ativo).ToListAsync();
            ViewBag.CatalogoCategorias = await _context.CategoriasPadrao.Ativas().OrderBy(c => c.Id).ToListAsync();

            // Diferente do torneio, aqui NÃO se bloqueia: combinar o pagamento na quadra é o
            // jeito normal de dar aula, não um erro. O que faltava era dizer qual dos dois vai
            // acontecer — o professor punha preço e supunha que o app cobraria.
            ViewBag.RecebimentoConectado = _pagamentos.PodeReceberOnline(
                await _context.Jogadores.FindAsync(professorId.Value));

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Publicar(int localAulaId, int categoriaPadraoId, string modalidade,
            DateTime dataHora, decimal? preco, string? observacoes, int? limiteVagas)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            var local = await _context.LocaisAula.FirstOrDefaultAsync(l => l.Id == localAulaId && l.ProfessorId == professorId);
            if (local == null) return Forbid();

            var jogoAula = new JogoAula
            {
                ProfessorId = professorId.Value,
                LocalAulaId = localAulaId,
                CategoriaPadraoId = categoriaPadraoId,
                Modalidade = modalidade,
                DataHora = dataHora,
                Preco = preco,
                Observacoes = observacoes,
                LimiteVagas = limiteVagas,
                Status = "Ativo"
            };
            _context.JogosAula.Add(jogoAula);
            await _context.SaveChangesAsync();

            var jogoCompleto = await _context.JogosAula
                .Include(j => j.Professor)
                .Include(j => j.LocalAula)
                .Include(j => j.CategoriaPadrao)
                .FirstAsync(j => j.Id == jogoAula.Id);

            var elegiveis = await ObterJogadoresElegiveisAsync(jogoCompleto);
            var titulo = $"Jogo Aula: {jogoCompleto.CategoriaPadrao.Nome}";
            var corpo = $"Com Prof. {jogoCompleto.Professor.Nome} em {jogoCompleto.LocalAula.Nome}, {jogoCompleto.DataHora:dd/MM 'às' HH:mm}.";
            var url = Url.Action("Detalhes", "JogoAula", new { id = jogoAula.Id });

            // ⚠️ SEM E-MAIL desde 09/08/2026, e aqui saíam DOIS por pessoa: este laço inline
            // mais o do funil de avisos, que já cobre o canal — a mesma sobra que o
            // DuplasController tinha e que fez a inscrição demorar. Divulgação de jogo é
            // rajada proporcional ao grupo, e nenhum destinatário está esperando por ela.
            // Push e caixa de entrada continuam levando o recado.
            foreach (var jogador in elegiveis)
            {
                try
                {
                    await _pushService.EnviarParaJogadorAsync(jogador.Id, titulo, corpo, url,
                        AlcanceDoAviso.AppSemEmail);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Falha ao enviar push de jogo aula {JogoAulaId} para jogador {JogadorId}", jogoCompleto.Id, jogador.Id);
                }
            }

            // Aula com preço e sem conta conectada: o aluno se inscreve e NADA é cobrado
            // (PodeCobrarAula recusa). O professor precisa sair desta tela sabendo disso —
            // até aqui ele descobria na hora de cobrar o aluno que já tinha jogado.
            TempData["Sucesso"] = preco > 0 && !_pagamentos.PodeCobrarAula(jogoAula, jogoCompleto.Professor)
                ? "Jogo aula publicado! O pagamento você combina direto com o aluno — " +
                  "pra receber pelo app, conecte sua conta em Perfil › Meus Pagamentos."
                : "Jogo aula publicado!";
            return RedirectToAction("Detalhes", new { id = jogoAula.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [SemBloqueioDeProfessor]
        public async Task<IActionResult> Inscrever(int id, string? formaPagamentoEscolhida = null)
        {
            var meuId = ObterJogadorIdLogado();
            var jogo = await _context.JogosAula.FindAsync(id);
            if (jogo == null || jogo.Status != "Ativo") return NotFound();

            if (jogo.DataHora < DateTime.Now)
            {
                TempData["Erro"] = "Esta aula já aconteceu.";
                return RedirectToAction("Detalhes", new { id });
            }

            var minha = await _context.InscricoesJogoAula.FindAsync(id, meuId);
            if (minha is { EmListaDeEspera: false }) return RedirectToAction("Detalhes", new { id });

            var professor = await _context.Jogadores.FindAsync(jogo.ProfessorId);
            var aluno = await _context.Jogadores.FindAsync(meuId);
            bool cobra = aluno != null && _pagamentos.PodeCobrarAula(jogo, professor);
            bool cheia = await PagamentoAtrasado.TurmaCheiaAsync(_context, jogo);

            // Aula paga com recebimento ativado? A inscrição ainda NÃO é criada: o aluno vai pro checkout e
            // ela nasce quando o webhook confirmar o pagamento (PagamentoInscricaoService.EfetivarAsync).
            //
            // ⚠️ SÓ COM VAGA (28/12/2026). Turma cheia cobrava e só depois dizia "lista de espera".
            if (cobra && !cheia)
            {
                var checkout = await _pagamentos.IniciarCobrancaAulaAsync(
                    jogo, professor!, aluno!, new DadosInscricaoAula(id, meuId), formaPagamentoEscolhida);

                if (checkout != null) return Redirect(checkout);

                TempData["Erro"] = "Não foi possível gerar a cobrança agora. Tente novamente em instantes.";
                return RedirectToAction("Detalhes", new { id });
            }

            if (minha != null) minha.EmListaDeEspera = cheia;
            else _context.InscricoesJogoAula.Add(new InscricaoJogoAula { JogoAulaId = id, JogadorId = meuId, EmListaDeEspera = cheia });
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = !cheia ? "Inscrição confirmada!"
                : cobra ? "Vagas esgotadas — você entrou na lista de espera, sem pagar nada. Se abrir vaga, avisamos."
                : "Vagas esgotadas — você entrou na lista de espera.";

            return RedirectToAction("Detalhes", new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [SemBloqueioDeProfessor]
        public async Task<IActionResult> CancelarInscricao(int id)
        {
            var meuId = ObterJogadorIdLogado();
            var inscricao = await _context.InscricoesJogoAula
                .FirstOrDefaultAsync(i => i.JogoAulaId == id && i.JogadorId == meuId);
            if (inscricao == null) return RedirectToAction("Detalhes", new { id });

            bool eraConfirmada = !inscricao.EmListaDeEspera;
            _context.InscricoesJogoAula.Remove(inscricao);
            await _context.SaveChangesAsync();

            if (eraConfirmada) await AbriuVagaAsync(id, meuId);

            TempData["Sucesso"] = "Inscrição cancelada.";
            return RedirectToAction("Detalhes", new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(int id)
        {
            var meuId = ObterJogadorIdLogado();
            var jogo = await _context.JogosAula.FindAsync(id);
            if (jogo == null || jogo.ProfessorId != meuId) return Forbid();
            if (jogo.Status != "Ativo") return RedirectToAction("Detalhes", new { id });

            jogo.Status = "Cancelado";
            await _context.SaveChangesAsync();

            if (await _pagamentos.AulaCanceladaAsync(jogo) > 0)
            {
                TempData["Sucesso"] = "Aula cancelada e turma avisada. Devolva abaixo o dinheiro de quem pagou.";
                return RedirectToAction("Meus", "Pagamentos");
            }

            TempData["Sucesso"] = "Aula cancelada e turma avisada.";
            return RedirectToAction("Detalhes", new { id });
        }

        // Alguém confirmado saiu. Combinada por fora, o primeiro da fila entra. Paga pelo app, a fila inteira é
        // avisada e a vaga é de quem pagar primeiro: segurar pro primeiro pediria guardar até quando ele tem.
        private async Task AbriuVagaAsync(int aulaId, int quemSaiuId)
        {
            var aula = await _context.JogosAula.Include(a => a.Professor).FirstAsync(a => a.Id == aulaId);
            if (aula.Status != "Ativo" || aula.DataHora < DateTime.Now) return;

            var pago = (await PagouAsync(aulaId)).GetValueOrDefault(quemSaiuId);
            if (pago > 0)
            {
                var quem = (await _context.Jogadores.FindAsync(quemSaiuId))?.Nome ?? "Alguém";
                await AvisarAsync(aula.ProfessorId, aula, "Aluno pago saiu da aula",
                    $"{quem} saiu da aula de {aula.DataHora:dd/MM 'às' HH:mm} e tinha pago {pago:C}. Se for devolver, é em Pagamentos.",
                    "/Pagamentos/Meus");
            }

            var fila = await _context.InscricoesJogoAula
                .Where(i => i.JogoAulaId == aulaId && i.EmListaDeEspera)
                .OrderBy(i => i.InscritoEm)
                .ToListAsync();
            if (fila.Count == 0) return;

            if (_pagamentos.PodeCobrarAula(aula, aula.Professor))
            {
                foreach (var i in fila)
                    await AvisarAsync(i.JogadorId, aula, "Abriu vaga na aula",
                        $"Abriu uma vaga na aula de {aula.DataHora:dd/MM 'às' HH:mm}. Ela é de quem pagar primeiro.");
                return;
            }

            fila[0].EmListaDeEspera = false;
            await _context.SaveChangesAsync();
            await AvisarAsync(fila[0].JogadorId, aula, "Abriu vaga — você está dentro!",
                $"Alguém saiu da aula de {aula.DataHora:dd/MM 'às' HH:mm} e a vaga é sua.");
        }

        private async Task AvisarAsync(int jogadorId, JogoAula aula, string titulo, string corpo, string? link = null)
        {
            try
            {
                await _pushService.EnviarParaJogadorAsync(jogadorId, titulo, corpo,
                    link ?? $"/JogoAula/Detalhes/{aula.Id}", AlcanceDoAviso.AppEWhatsApp);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao avisar {JogadorId} sobre a aula {Aula}", jogadorId, aula.Id);
            }
        }

        // Quanto cada um pagou pelo app nesta aula, já sem o que foi devolvido.
        private async Task<Dictionary<int, decimal>> PagouAsync(int aulaId) =>
            (await _context.Pagamentos
                .Where(p => p.Tipo == "Aula" && p.JogoAulaId == aulaId && p.Status == "Confirmado")
                .ToListAsync())
            .GroupBy(p => p.JogadorId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Valor));

        // Elegibilidade: exclui o professor, exige NotificarJogoAula, filtro só por categoria
        // (LocalAula não é a mesma coisa que Clube, não dá pra reaproveitar JogadorClube aqui).
        private async Task<List<Jogador>> ObterJogadoresElegiveisAsync(JogoAula jogo)
        {
            return await _context.Jogadores
                .Where(j => j.Id != jogo.ProfessorId && j.NotificarJogoAula)
                .Where(j => !_context.JogadorCategorias.Any(c => c.JogadorId == j.Id)
                         || _context.JogadorCategorias.Any(c => c.JogadorId == j.Id && c.CategoriaPadraoId == jogo.CategoriaPadraoId))
                .ToListAsync();
        }
    }
}
