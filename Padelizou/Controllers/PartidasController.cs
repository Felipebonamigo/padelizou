using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using System.Security.Claims;

namespace Padelizou.Controllers
{
    public class PartidasController : Controller
    {
        private readonly DbPadelContext _context;
        private readonly IPalpiteService _palpites;
        private readonly IReacaoService _reacoes;
        private readonly IPushNotificationService _pushService;
        private readonly ILogger<PartidasController> _logger;
        private readonly EncerramentoDaPartida _encerramento;

        public PartidasController(
            DbPadelContext context,
            IPalpiteService palpites,
            IReacaoService reacoes,
            IPushNotificationService pushService,
            ILogger<PartidasController> logger,
            EncerramentoDaPartida encerramento)
        {
            _context = context;
            _palpites = palpites;
            _reacoes = reacoes;
            _pushService = pushService;
            _logger = logger;
            _encerramento = encerramento;
        }

        private int? ObterJogadorIdLogado()
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(claim, out var id) ? id : null;
        }

        // Só quem organiza o torneio mexe no placar. Partida sem torneio (jogo avulso)
        // não tem dono definido, então fica com o mesmo critério: precisa estar logado.
        //
        // ⚠️ O ADMIN DA PLATAFORMA entra junto — e faltava só aqui. Todo o resto do sistema
        // (TorneiosController.EhOrganizadorAsync, DuplasController) já dava passagem a
        // IsAdminRaiz/IsAdminGeral, justamente pra socorrer organizador travado sem depender
        // dele. Este ponto ficou de fora, e o efeito era o pior possível: a Mesa de Controle
        // ABRIA pro admin (ela usa o outro critério), com todos os botões à vista, e aí
        // "Começar o jogo" e "Salvar placar" respondiam 403 — no meio do torneio, no clube,
        // com a quadra esperando.
        // Quem ORGANIZA o torneio (ou é admin) — sem o marcador, que opera o placar mas não é a
        // organização. Usado pelo "ocultar quem votou" (Torneio.OcultarQuemPalpitou).
        private async Task<bool> OrganizaOTorneioAsync(int torneioId)
        {
            var jogadorId = ObterJogadorIdLogado();
            if (jogadorId == null) return false;
            return await _context.TorneioOrganizadores.AnyAsync(o => o.TorneioId == torneioId && o.JogadorId == jogadorId)
                || await _context.Jogadores.AnyAsync(j => j.Id == jogadorId && (j.IsAdminRaiz || j.IsAdminGeral));
        }

        private async Task<bool> PodeControlarPlacarAsync(Partida partida)
        {
            var jogadorId = ObterJogadorIdLogado();
            if (jogadorId == null) return false;
            if (partida.TorneioId == null) return true;

            if (await _context.TorneioOrganizadores
                    .AnyAsync(o => o.TorneioId == partida.TorneioId && o.JogadorId == jogadorId))
                return true;

            // O MARCADOR do torneio entra aqui: controlar placar é o trabalho dele. É o
            // espelho de TorneiosController.PodeOperarODiaDeJogoAsync — os dois critérios
            // precisam andar juntos, senão a Mesa abre e os botões respondem 403 (o mesmo
            // defeito que o admin já viveu, ver o comentário acima).
            if (await _context.TorneioMarcadores
                    .AnyAsync(m => m.TorneioId == partida.TorneioId && m.JogadorId == jogadorId))
                return true;

            return await _context.Jogadores
                .AnyAsync(j => j.Id == jogadorId && (j.IsAdminRaiz || j.IsAdminGeral));
        }

        // A régua de MARCAR: a mesa inteira (acima) OU quem o torneio liberou pela escolha
        // do organizador (Torneio.QuemMarcaPlacar). Vale só pra marcar placar e iniciar
        // jogo — W.O., reabrir e voltar pra agendado seguem na régua cheia, e quem entra
        // só por aqui não mexe em quadra nem transmissão (ver o POST do ControlePlacar).
        private async Task<bool> PodeMarcarPlacarAsync(Partida partida) =>
            await PodeControlarPlacarAsync(partida) || await LiberadoPeloTorneioAsync(partida);

        // O que a escolha do organizador abre além da mesa. Regras em Services/QuemMarcaOPlacar
        // — aqui é a versão que pergunta ao banco; a versão pura (pras telas desenharem o
        // lápis) está no serviço, e as duas precisam dizer a mesma coisa.
        private async Task<bool> LiberadoPeloTorneioAsync(Partida partida)
        {
            var jogadorId = ObterJogadorIdLogado();
            if (jogadorId == null || partida.TorneioId == null) return false;

            var modo = await _context.Torneios
                .Where(t => t.Id == partida.TorneioId)
                .Select(t => t.QuemMarcaPlacar)
                .FirstOrDefaultAsync();
            if (modo != QuemMarcaOPlacar.JogadoresEmQuadra && modo != QuemMarcaOPlacar.Inscritos)
                return false;

            // Os 4 em quadra entram nos dois modos abertos — inclusive no Inscritos, porque
            // dupla de TIME e chave direta jogam sem inscrição própria pelo site.
            if (await _context.Duplas
                    .Where(d => d.Id == partida.Dupla1Id || d.Id == partida.Dupla2Id)
                    .AnyAsync(d => d.Jogador1Id == jogadorId || d.Jogador2Id == jogadorId))
                return true;

            if (modo != QuemMarcaOPlacar.Inscritos) return false;

            // Qualquer inscrito do torneio, fora lista de espera (quem espera não joga).
            if (await _context.Duplas.AnyAsync(d =>
                    d.Categoria.TorneioId == partida.TorneioId && !d.EmListaDeEspera
                    && (d.Jogador1Id == jogadorId || d.Jogador2Id == jogadorId)))
                return true;

            if (await _context.InscricoesAmericanas.AnyAsync(i =>
                    i.Categoria.TorneioId == partida.TorneioId && !i.EmListaDeEspera
                    && i.JogadorId == jogadorId))
                return true;

            // Assistente do Padelizou: a flag é de leitura por contrato (PoderesNoSistema),
            // e esta é a exceção deliberada — só no modo em que o organizador abriu pra
            // todo mundo, pra equipe do "nós registramos os resultados" poder trabalhar.
            return await _context.Jogadores.AnyAsync(j => j.Id == jogadorId && j.IsAssistente);
        }

        // POST: Partidas/Votar — palpitômetro (voto do jogador logado em quem vai ganhar a partida)
        //
        // `placar1`/`placar2` são OPCIONAIS e vêm na orientação do jogo (lado 1 = Dupla1): sem
        // eles é o palpite de sempre, só de vencedor. Quem confere se aquele placar fecha um
        // jogo daquele formato — e se ele aponta a mesma dupla do voto — é o serviço.
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Votar(int partidaId, int duplaId, int? placar1 = null, int? placar2 = null)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                return Json(DoPalpitometro(await _palpites.RegistrarVotoAsync(partidaId, jogadorId, duplaId, placar1, placar2)));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { sucesso = false, erro = ex.Message });
            }
        }

        // POST: Partidas/RetirarPalpite — tirar o próprio palpite deste jogo.
        //
        // 🗣️ Felipe, 10/09/2026: *"tambem permita retirar o palpite colocado"*. Dava pra trocar
        // de dupla e trocar a ficha; não dava pra sair.
        //
        // ⚠️ REGRA 0: [HttpPost] + [Authorize] + dono. A checagem de dono é ESTRUTURAL — o
        // serviço procura a linha por (partida, jogador) e o jogador vem da claim, então não há
        // parâmetro por onde pedir o palpite de outra pessoa. A janela (só enquanto o jogo está
        // agendado) também é do serviço, que é quem o POST montado à mão encontra.
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> RetirarPalpite(int partidaId)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                return Json(DoPalpitometro(await _palpites.RetirarPalpiteAsync(partidaId, jogadorId)));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { sucesso = false, erro = ex.Message });
            }
        }

        // A resposta que a tela do palpitômetro sabe pintar. UMA só, e é de propósito: votar,
        // trocar a ficha e retirar terminam todos no mesmo `atualizarPalpitometro` do JS —
        // dois formatos de resposta virariam dois caminhos de repintura, e o que faltasse num
        // deles ficaria congelado na tela até o F5.
        private static object DoPalpitometro(Padelizou.ViewModels.PalpiteResumoVM resumo) => new
        {
            sucesso = true,
            votosDupla1 = resumo.VotosDupla1,
            votosDupla2 = resumo.VotosDupla2,
            totalVotos = resumo.TotalVotos,
            percentualDupla1 = resumo.PercentualDupla1,
            percentualDupla2 = resumo.PercentualDupla2,
            meuVotoDuplaId = resumo.MeuVotoDuplaId,
            meuPlacarLado1 = resumo.MeuPlacarLado1,
            meuPlacarLado2 = resumo.MeuPlacarLado2,
            placarEmSets = resumo.PlacarEmSets,
            // A leitura da galera muda com o meu palpite — se não voltasse aqui, a
            // frase "a galera crava 6x4" ficaria congelada na página até o F5.
            placarMaisPalpitadoLado1 = resumo.PlacarMaisPalpitadoLado1,
            placarMaisPalpitadoLado2 = resumo.PlacarMaisPalpitadoLado2,
            placarMaisPalpitadoVotos = resumo.PlacarMaisPalpitadoVotos,
            palpitesComPlacar = resumo.PalpitesComPlacar
        };

        // GET: Partidas/VerVotos — quem votou em quem no palpitômetro (público, qualquer logado)
        [HttpGet]
        public async Task<IActionResult> VerVotos(int partidaId)
        {
            // ⚠️ O `partidaId` vem congelado no HTML do botão, e o jogo não: regerar a chave,
            // regerar o americano e mudar um resultado do mata-mata APAGAM partidas. Quem estava
            // com a lista aberta na hora fica com um botão apontando pro que não existe mais —
            // e isso é 404, não erro do sistema (foram três 500 no vigia em 11/09/2026).
            var votantes = await _palpites.ObterVotantesAsync(partidaId);
            if (votantes == null) return NotFound();

            // "OCULTAR QUEM VOTOU" (21/11/2026, Torneio.OcultarQuemPalpitou): com a opção ligada, só
            // quem organiza (ou o admin) recebe os nomes. ⚠️ É AQUI que vale — esconder o botão sem
            // recusar a lista deixaria os nomes a um GET de distância.
            //
            // E ANTES DO JOGO COMEÇAR, SÓ O ADMIN (05/12/2026, Services/QuemVotouNoPalpitometro). 🗣️
            // Felipe: *"só vai mostrar quem votou em quem quando começar os jogos, antes disso,
            // somente eu vejo"*.
            var jogoDosVotos = await _context.Partidas.Where(p => p.Id == partidaId)
                .Select(p => new { p.TorneioId, p.Status })
                .FirstOrDefaultAsync();
            var meuId = ObterJogadorIdLogado();
            bool souAdmin = meuId != null
                && await _context.Jogadores.AnyAsync(j => j.Id == meuId && (j.IsAdminRaiz || j.IsAdminGeral));
            bool ocultou = jogoDosVotos?.TorneioId is int idDoTorneio
                && await _context.Torneios.AnyAsync(t => t.Id == idDoTorneio && t.OcultarQuemPalpitou);
            bool organiza = ocultou && jogoDosVotos?.TorneioId is int idOrg && await OrganizaOTorneioAsync(idOrg);
            if (!QuemVotouNoPalpitometro.PodeVer(souAdmin, jogoDosVotos?.Status, ocultou, organiza))
                return Forbid();

            return Json(votantes);
        }

        // ── REAGIR COM EMOJI (12/09/2026) ────────────────────────────────────────────────
        //
        // 🗣️ Felipe: *"aqui, a cada jogo, permita a pessoa 'reagir' tipo o que tem aqui no
        // discord, com emojis"* e *"e ao clicar no emoji, veja quem colocou o que, igual no
        // whats app"*.
        //
        // ⚠️ REGRA 0: [HttpPost] + [Authorize] + dono. A checagem de dono é ESTRUTURAL — o
        // serviço acha a linha por (partida, jogador, emoji) e o jogador vem da claim, então
        // não há parâmetro por onde reagir no lugar de outra pessoa. O carimbo
        // antifalsificação vem do filtro global (Program.cs).
        //
        // ⚠️ DUAS AÇÕES, e não um toggle só — mesma forma do Curtir/Descurtir do mural. As
        // duas são idempotentes, então o segundo POST do toque duplo não desfaz o primeiro:
        // num toggle, o toque duplo num alvo de 32px deixaria a pessoa SEM reação enquanto a
        // tela diz que ela reagiu.
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Reagir(int partidaId, string? emoji)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            try
            {
                return Json(await _reacoes.ReagirAsync(partidaId, jogadorId, emoji));
            }
            catch (InvalidOperationException ex)
            {
                // A frase importa: a recusa mais comum é "isso não é um emoji", e é sobre o que
                // a pessoa acabou de digitar no campo. O painel a mostra ao lado do campo.
                return BadRequest(new { sucesso = false, erro = ex.Message });
            }
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> TirarReacao(int partidaId, string? emoji)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return Json(await _reacoes.TirarReacaoAsync(partidaId, jogadorId, emoji));
        }

        // GET: Partidas/QuemReagiu — quem colocou o quê (público, como o VerVotos).
        //
        // ⚠️ 404 QUANDO O JOGO NÃO EXISTE MAIS, e não 500: o `partidaId` vem congelado no HTML
        // do botão e regerar a chave APAGA partidas. Quem está com a lista velha aberta aponta
        // pro que não existe — e isso é resposta, não defeito (foram três 500 no vigia em
        // 11/09 pela mesma porta, no botão de ver quem votou).
        [HttpGet]
        public async Task<IActionResult> QuemReagiu(int partidaId)
        {
            // ⚠️ `ObterJogadorIdLogado()` e NÃO `int.Parse` da claim: este GET é PÚBLICO (como o
            // VerVotos), então anônimo chega aqui e a claim não existe. Sem login nenhuma pílula
            // vem marcada, que é a resposta certa — quem não tem conta vê a contagem e não tem
            // reação própria.
            var quem = await _reacoes.ObterQuemReagiuAsync(partidaId, ObterJogadorIdLogado());
            if (quem == null) return NotFound();

            return Json(quem);
        }

        public IActionResult Index()
        {
            return View();
        }

        // GET: Partidas/ControlePlacar/5
        [Authorize]
        public async Task<IActionResult> ControlePlacar(int id)
        {
            var partida = await _context.Partidas
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
                .Include(p => p.Categoria)
                .FirstOrDefaultAsync(p => p.Id == id);

            if (partida == null) return NotFound();
            if (!await PodeMarcarPlacarAsync(partida)) return Forbid();

            // Quem entra só pela liberação do torneio marca o JOGO: a tela esconde quadra,
            // transmissão e W.O., e o POST ignora esses campos mesmo que venham na mão.
            ViewBag.EhDaMesa = await PodeControlarPlacarAsync(partida);

            ViewBag.Quadras = await _context.Quadras
                .Where(q => q.TorneioId == partida.TorneioId)
                .OrderBy(q => q.Nome)
                .ToListAsync();

            // Com mais de um clube, o seletor de quadra é agrupado por clube — sem isso o
            // organizador move o jogo pro outro prédio com um clique. Ver Services/LugarDoJogo.
            ViewData[LugarDoJogo.ChaveNaTela] = partida.TorneioId is int comSede
                ? await SedesDoTorneio.CarregarAsync(_context, comSede)
                : SedesDoTorneio.Nenhuma;

            // O link da câmera é da QUADRA: escolher a quadra já traz o link dela, e o jogo
            // que nasceu depois do "usar este link em todos os próximos" para de chegar sem
            // transmissão. Ver Services/TransmissaoDaQuadra.
            ViewBag.LinksDasQuadras = partida.TorneioId is int doTorneio
                ? TransmissaoDaQuadra.PorQuadra(
                    await _context.Partidas.Where(p => p.TorneioId == doTorneio).ToListAsync())
                : new Dictionary<string, string>();

            // Até quantos games vai ESTE jogo (a fase manda). A tela tinha max="9" cravado,
            // igual a Mesa tinha — o organizador configurava 4 e nada respeitava.
            var torneio = partida.TorneioId is int torneioId
                ? await _context.Torneios.FindAsync(torneioId)
                : null;
            ViewBag.Formato = FormatoDaPartida.De(torneio, partida);

            return View(partida);
        }

        // SUGESTÃO DE INÍCIO na tela: acabou o jogo da Quadra 3, a Quadra 3 já aparece com o
        // próximo dela e um botão de começar.
        //
        // Numa noite de 5 quadras e jogo curto, "achar o próximo jogo daquela quadra" era uma
        // busca visual numa lista de 80 linhas, a cada 11 minutos, cinco vezes. A quadra fica
        // parada enquanto o organizador procura — e é justamente o tempo que não sobra.
        //
        // A regra de QUAL é o próximo é a mesma do push (Services/AvisosDoDiaDeJogo): a
        // primeira agendada na mesma quadra. Uma segunda conta aqui e a tela sugeriria um jogo
        // diferente do que o jogador recebeu no celular.
        private async Task SugerirProximoDaQuadraAsync(Partida terminada)
        {
            if (terminada.TorneioId == null) return;

            var agendadas = await _context.Partidas
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2!)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2!)
                .Where(p => p.TorneioId == terminada.TorneioId && p.Status == "Agendada")
                .ToListAsync();

            var proxima = AvisosDoDiaDeJogo.ProximaNaQuadra(terminada, agendadas);
            if (proxima == null) return;

            TempData["ProximoJogoId"] = proxima.Id;
            // O nome CRU da quadra, além da frase: é ele que diz se o aviso pode perguntar
            // direto ("começar na Quadra 1?") ou se precisa abrir o modal pra escolher onde.
            TempData["ProximoJogoQuadra"] = proxima.NomeQuadra;
            TempData["ProximoJogoOnde"] = string.IsNullOrWhiteSpace(proxima.NomeQuadra)
                ? "A quadra vagou"
                : $"A {proxima.NomeQuadra} vagou";
            TempData["ProximoJogoQuem"] =
                $"{proxima.Dupla1.NomeDeExibicao} × {proxima.Dupla2.NomeDeExibicao}";
            TempData["ProximoJogoQuando"] =
                $"{proxima.Categoria?.Nome ?? proxima.Fase} · previsto {proxima.HorarioPrevisto:HH:mm}";
        }

        // POST: Partidas/ColocarNoAr/5
        //
        // Um clique pra começar a partida, direto da lista de Jogos. Existe porque no dia do
        // torneio o organizador tem 4 quadras virando ao mesmo tempo e gente esperando: abrir
        // a tela de placar, escolher o status e salvar, uma partida por vez, é atrito na hora
        // errada. O placar continua na tela de sempre — aqui só se dá a largada.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        //
        // ⚠️ `nomeQuadra` e `linkTransmissao` (11/09/2026) existem porque no "por ordem de
        // liberação" o jogo chega em quadra SEM quadra, de propósito: quem joga é quem a quadra
        // que vagou chamar. Dizer onde é custava uma segunda tela, no pior momento do dia.
        public async Task<IActionResult> ColocarNoAr(int id, string? voltarPara = null,
            string? nomeQuadra = null, string? linkTransmissao = null, string? filtros = null)
        {
            var partida = await _context.Partidas.FindAsync(id);
            if (partida == null) return NotFound();
            // Régua de MARCAR, não a da mesa: dar a largada no próprio jogo é parte de
            // marcar o placar quando o organizador abriu essa porta.
            if (!await PodeMarcarPlacarAsync(partida)) return Forbid();

            // Lista aberta há minutos ainda mostra o play de um jogo que começou e acabou. Voltá-lo pro
            // ar por aqui deixava de pé o vencedor, o Padelímetro e a fase seguinte (25/12/2026): quem
            // desfaz um resultado é o Reabrir.
            if (partida.Status == "Finalizada")
            {
                TempData["Erro"] = $"O jogo {partida.Codigo} já foi encerrado. Se foi sem querer, "
                    + "a organização desfaz pelo botão Reabrir, na lista de jogos.";
                return VoltarDaLargada(partida, id, voltarPara, filtros);
            }

            // A quadra só é escolhida na LARGADA, e só pra jogo que ainda NÃO tem uma. Jogo com
            // quadra já tem a tela de mudar de quadra, que sabe avisar quem perdeu o lugar;
            // deixar este POST remanejar seria uma segunda porta pro mesmo estrago, sem avisos.
            if (!string.IsNullOrWhiteSpace(nomeQuadra)
                && string.IsNullOrWhiteSpace(partida.NomeQuadra)
                && partida.TorneioId.HasValue)
            {
                if (await DarAQuadraNaLargadaAsync(partida, nomeQuadra.Trim()) is { } motivo)
                {
                    // NÃO começa. Ver "no ar" e sair pra cuidar de outro jogo, com a quadra que
                    // a pessoa acabou de escolher no chão, é pior do que não ter começado.
                    TempData["Erro"] = motivo;
                    return VoltarDaLargada(partida, id, voltarPara, filtros);
                }
            }

            // O que foi DIGITADO ganha do que a câmera da quadra sugeriu: TransmissaoDaQuadra é
            // um palpite bom, mas quem está no balcão olhando a tela sabe mais. Campo vazio não
            // apaga link nenhum — pra TIRAR a transmissão existe o Controle de Partida.
            partida.LinkTransmissao = TransmissaoDaQuadra.Endereco(linkTransmissao) ?? partida.LinkTransmissao;

            // Idempotente: dois toques no botão (celular, dedo grande, 3G lento) não podem
            // zerar o cronômetro de uma partida que já começou.
            if (partida.Status != "AoVivo")
            {
                partida.Status = "AoVivo";
                partida.HorarioInicioReal ??= DateTime.Now;
                partida.HorarioFimReal = null;
                partida.SendoTransmitida = !string.IsNullOrEmpty(partida.LinkTransmissao);
                // Jogo em quadra tem alguém sacando (Services/SaqueDoJogo). Qual dupla é
                // indiferente — o card é que não pode nascer sem bolinha.
                SaqueDoJogo.DefinirNaLargada(partida);

                TempData["Sucesso"] = "Partida no ar!";
            }

            // ⚠️ O SAVE SAIU DE DENTRO DO `if`. Quadra e link são gravados ANTES dele, e num
            // jogo que já estava no ar o `if` não roda -- a escolha morria na memória, sem erro
            // nenhum. Sem mudança pendente isto não toca no banco.
            await _context.SaveChangesAsync();

            // Partida fora de torneio não tem lista de Jogos pra onde voltar.
            //
            // ⚠️ E quem veio da PÁGINA DO TORNEIO volta pra lá: mandar todo mundo pra
            // /Torneios/Jogos fazia as abas mãe (Inscritos, Grupos, Chaves) sumirem debaixo
            // do organizador — a mesma queixa que o salvar placar e o trocar quadra já
            // resolveram. Lista fechada de destinos: campo de formulário nunca vira
            // redirecionamento pra qualquer lugar.
            return VoltarDaLargada(partida, id, voltarPara, filtros);
        }

        // A QUADRA ESCOLHIDA NA LARGADA. Null = deu certo; texto = o motivo, na língua de quem
        // organiza (mesmo contrato do TrocaDeQuadra.MotivoParaNaoMudar).
        //
        // ⚠️ ATALHO DELIBERADO: esta orquestração é irmã da de TorneiosController.TrocarQuadra —
        // mesma sequência de ocupante, reserva e câmera, chamando os mesmos helpers. Não foi
        // extraída porque o TrocarQuadra é código do DIA DE JOGO, em produção, com torneio
        // rodando (11/09/2026): mexer nele pra servir um botão novo é exatamente o que quebra o
        // dia. O teto: se aparecer uma TERCEIRA porta, ou se as duas precisarem divergir numa
        // regra, aí vale extrair as duas de uma vez. Enquanto forem duas, os testes de
        // IniciarEscolhendoAQuadraTests e os de troca de quadra seguram as duas pontas.
        private async Task<string?> DarAQuadraNaLargadaAsync(Partida partida, string quadra)
        {
            var torneioId = partida.TorneioId!.Value;
            var doTorneio = await _context.Partidas.Where(p => p.TorneioId == torneioId).ToListAsync();

            // A lista de nomes é a MESMA que a grade e o "mudar de quadra" usam: o que os jogos
            // já escrevem, completado pelo cadastro (Services/NomesDeQuadra). Uma lista própria
            // aqui seria a quarta porta do nome de quadra — a terceira está documentada no
            // ControlePlacar, e nome fora da lista some da grade e atrai link de homônima.
            var nosJogos = doTorneio
                .Where(p => !string.IsNullOrWhiteSpace(p.NomeQuadra))
                .Select(p => p.NomeQuadra!)
                .Distinct()
                .OrderBy(n => n)
                .ToList();

            var quadras = NomesDeQuadra.Disponiveis(
                nosJogos,
                await _context.Quadras.Where(q => q.TorneioId == torneioId).Select(q => q.Nome).ToListAsync(),
                await _context.Torneios.Where(t => t.Id == torneioId).Select(t => t.QuantidadeQuadras).FirstOrDefaultAsync());

            if (TrocaDeQuadra.MotivoParaNaoMudar(partida, quadra, torneioId, quadras) is { } motivo)
                return motivo;

            var ocupante = TrocaDeQuadra.QuemOcupa(partida, quadra, doTorneio);

            // A quadra pode estar RESERVADA pra uma eliminatória que ainda vai nascer
            // (Models/ReservaDeHorario): olhando só os jogos reais ela parece livre, o jogo entra
            // e a final nasce em cima dele. Mesma saída do dono real — a reserva cede o lugar e
            // fica com a quadra que este jogo tinha, que na largada é nenhuma.
            if (ocupante == null)
            {
                var reservas = await ReservasDeHorario.DoTorneio(_context, torneioId).ToListAsync();
                var reservada = ReservasDeHorario.QuemReservou(reservas,
                    ReservasDeHorario.JogosQueExistem(doTorneio),
                    partida.HorarioPrevisto, quadra);

                if (reservada != null) reservada.NomeQuadra = partida.NomeQuadra;
            }

            // A câmera é da QUADRA e não viaja com o jogo — o mapa sai dos jogos como estão
            // AGORA, antes da troca (Services/TransmissaoDaQuadra).
            TrocaDeQuadra.Mudar(partida, quadra, ocupante, TransmissaoDaQuadra.PorQuadra(doTorneio));
            return null;
        }

        // Pra onde a largada volta — o mesmo destino do caminho feliz, escrito uma vez só.
        // Lista fechada: campo de formulário nunca vira redirecionamento pra qualquer lugar.
        // ⚠️ `filtros` desde 12/09/2026: o recorte da tela volta junto. 🗣️ Felipe: *"ele sai da
        // tela, ele tem q sempre se manter na tela da alteracao"*. Com a grade filtrada numa
        // categoria, dar a largada devolvia o torneio inteiro por cima dela. Lista fechada de
        // chaves em Services/FiltrosDaListaDeJogos — campo de formulário não monta rota.
        private IActionResult VoltarDaLargada(Partida partida, int id, string? voltarPara, string? filtros = null)
        {
            if (!partida.TorneioId.HasValue) return RedirectToAction("ControlePlacar", new { id });

            var rota = FiltrosDaListaDeJogos.Reaproveitar(filtros);
            rota["id"] = partida.TorneioId.Value;

            return voltarPara == "Details"
                ? RedirectToAction("Details", "Torneios", rota, fragment: "jogosDoTorneio")
                : RedirectToAction("Jogos", "Torneios", rota);
        }


        // DESFAZER o play: o jogo volta pra fila como se nunca tivesse sido chamado.
        // De celular, no balcão, com fila esperando, tocar no play do jogo de baixo acontece —
        // e até agora não tinha volta.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VoltarParaAgendado(int id)
        {
            var partida = await _context.Partidas.FindAsync(id);
            if (partida == null) return NotFound();
            if (!await PodeControlarPlacarAsync(partida)) return Forbid();

            if (DesfazerDoJogo.MotivoParaNaoVoltarParaAgendado(partida) is { } motivo)
            {
                TempData["Erro"] = motivo;
            }
            else
            {
                DesfazerDoJogo.VoltarParaAgendado(partida);
                await _context.SaveChangesAsync();
                TempData["Sucesso"] = $"O jogo {partida.Codigo} voltou pra agendado — hora e quadra continuam as mesmas.";
            }

            return partida.TorneioId.HasValue
                ? RedirectToAction("Jogos", "Torneios", new { id = partida.TorneioId.Value })
                : RedirectToAction("ControlePlacar", new { id });
        }

        // REABRIR uma partida finalizada.
        //
        // ⚠️ Muito mais que trocar o status: finalizar carimba a fase do perdedor, move o
        // Padelímetro dos 4 jogadores e MANDA O ROBÔ CRIAR A FASE SEGUINTE quando aquele era o
        // último jogo da fase. Reabrir sem desfazer isso deixaria a categoria com uma
        // semifinal montada a partir de um resultado apagado.
        //
        // A recusa vem de Services/DesfazerDoJogo: se algo que veio depois já saiu do papel,
        // não se reabre — nesse ponto a correção virou decisão de quem organiza, e o caminho
        // certo é corrigir o placar.
        // W.O.: ALGUÉM NÃO APARECEU.
        //
        // Passa pelo MESMO `EncerramentoDaPartida` de qualquer outro fim de jogo — é a regra
        // deste projeto desde 06/08/2026, e o motivo é que encerramento escrito no chamador é
        // encerramento que uma das telas não tem. Aqui isso importa em concreto: sem o
        // serviço, o W.O. da última partida de uma fase não geraria a fase seguinte, e o
        // torneio ficaria parado esperando um jogo que nenhum robô ia criar.
        //
        // Quem decide o placar e o vencedor é Services/EncerramentoPorWo; este método só
        // acha o formato da fase, chama a régua e avisa.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarWo(int id, int duplaQueNaoCompareceuId, string? voltarPara = null)
        {
            // UM FINALIZAR DE CADA VEZ POR TORNEIO (ensaio do Er, 10/09/2026, anomalia C1 — ver
            // EncerramentoDaPartida.UmDeCadaVezPorTorneioAsync): a trava vem ANTES da carga, que
            // é a primeira leitura desta partida neste contexto, e segura até o último `return`.
            var torneioDaPartida = await _context.Partidas
                .Where(p => p.Id == id)
                .Select(p => p.TorneioId)
                .FirstOrDefaultAsync();
            using var travaDoTorneio = await EncerramentoDaPartida.UmDeCadaVezPorTorneioAsync(torneioDaPartida);

            var partida = await _context.Partidas
                .Include(p => p.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(p => p.Id == id);
            if (partida == null) return NotFound();
            if (!await PodeControlarPlacarAsync(partida)) return Forbid();

            if (EncerramentoPorWo.MotivoParaNaoRegistrar(partida, duplaQueNaoCompareceuId) is { } impedimento)
            {
                TempData["Erro"] = impedimento;
                return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
            }

            bool acabouDeTerminar = partida.Status != "Finalizada";
            int? vencedorAntes = partida.VencedorId;
            // A foto de quem passava, pra acertar a chave depois de gravar (RoboDoChaveamento.Correcao).
            var passavam = acabouDeTerminar ? new List<int>() : await _encerramento.Robo.QuemPassaAsync(partida);

            EncerramentoPorWo.Registrar(partida, duplaQueNaoCompareceuId,
                FormatoDaPartida.De(partida.Categoria?.Torneio, partida));

            bool woTardioTrocouVencedor = !acabouDeTerminar && partida.VencedorId != vencedorAntes;

            // ⚠️ W.O. TARDIO sobre um jogo que já tinha placar de VERDADE (achado de
            // 21/08/2026, mesma receita da correção de placar em ControlePlacar):
            // PadelimetroService.Conta exclui W.O. do Padelímetro (ninguém entrou em quadra),
            // mas se este jogo já era "Finalizada" com um placar real, ele pode já ter uma
            // linha no extrato de QUANDO FOI UM JOGO DE VERDADE. Virar W.O. agora não desfaz
            // isso sozinho — o guard de idempotência de AplicarAsync só olha "existe linha?",
            // então sem isto o nível dos 4 jogadores ficava com o efeito de um jogo que
            // acabou de deixar de existir. Sem custo se nunca tinha entrado no Padelímetro.
            if (!acabouDeTerminar)
            {
                await PadelimetroService.DesfazerPartidaAsync(_context, partida.Id);
            }

            // W.O. TARDIO NA FINAL que troca o vencedor: o terceiro caminho que re-coroa
            // (junto do ControlePlacar e do reabrir), e o único que ainda deixava o
            // EX-campeão com o bônus de campanha no extrato. Mesma receita: desfaz aqui
            // (regra única em PadelimetroService.DesfazerCampanhaAsync), o SaveChanges
            // logo abaixo grava, e o gancho do CoroarCampeao no encerramento reaplica
            // com o carimbo certo.
            if (woTardioTrocouVencedor && partida.Fase == "Final")
            {
                await PadelimetroService.DesfazerCampanhaAsync(_context, partida.CategoriaId);
            }

            // Só o fim: quem não foi pra quadra não começou (25/12/2026). É pelo início que se sabe se a
            // quadra vagou (AvisosDoDiaDeJogo) e de onde o relógio conta se o W.O. for reaberto.
            partida.HorarioFimReal ??= DateTime.Now;
            partida.SendoTransmitida = false;

            // O carimbo de em que fase o perdedor caiu — o mesmo que o encerramento normal
            // faz. Quem levou W.O. foi eliminado ali igual a quem perdeu jogando.
            int perdedorId = duplaQueNaoCompareceuId;
            if (!FasesTorneio.EhFaseDeGrupos(partida.Fase))
            {
                var perdedor = await _context.Duplas.FindAsync(perdedorId);
                if (perdedor != null) perdedor.UltimaFase = partida.Fase;

                // W.O. TARDIO que troca o vencedor: o resultado ORIGINAL já tinha carimbado
                // alguém como perdedor desta fase (a linha acima, na primeira vez). Se esse
                // alguém é agora o novo VENCEDOR, o carimbo velho fica mentindo — "eliminado
                // aqui" numa dupla que continua viva. Mesmo ajuste que ControlePlacar já faz
                // ao corrigir placar de jogo finalizado (ver `novoDono` logo abaixo neste
                // arquivo). Achado de 21/08/2026: até então só o ramo do ControlePlacar
                // corrigia isso — o W.O. tardio deixava o carimbo velho de pé.
                if (woTardioTrocouVencedor)
                {
                    var novoVencedor = await _context.Duplas.FindAsync(partida.VencedorId);
                    if (novoVencedor != null && novoVencedor.UltimaFase == partida.Fase)
                        novoVencedor.UltimaFase = "Grupos";
                }
            }

            await _context.SaveChangesAsync();

            // W.O. TARDIO muda quem passa como qualquer correção de placar: quem já tinha avançado com o
            // resultado velho sai do jogo seguinte. Até 21/08/2026 isto não existia aqui, e a fase
            // seguinte ficava com a dupla errada, em silêncio.
            var acerto = acabouDeTerminar ? null : await _encerramento.Robo.AcertarAChaveAsync(partida, passavam);

            if (partida.TorneioId.HasValue)
            {
                await _encerramento.AplicarAsync(partida, acabouDeTerminar,
                    new EncerramentoDaPartida.LinksDoAviso(
                        Url.Action("Details", "Torneios", new { id = partida.TorneioId }),
                        Url.Action("Jogos", "Torneios", new { id = partida.TorneioId })));
            }

            var faltou = await _context.Duplas.FindAsync(duplaQueNaoCompareceuId);
            var mensagemBase = $"W.O. registrado no jogo {partida.Codigo}: "
                + $"{faltou?.NomeDeExibicao ?? "a dupla"} não compareceu. "
                + "O resultado vale pra chave e pra classificação, e NÃO mexe no Padelímetro de ninguém.";

            TempData[acerto is { Avisar: true } ? "Erro" : "Sucesso"] = $"{mensagemBase} {acerto?.Recado}".TrimEnd();

            return partida.TorneioId.HasValue
                ? RedirectToAction("Jogos", "Torneios", new { id = partida.TorneioId.Value })
                : RedirectToAction(nameof(ControlePlacar), new { id });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarWoEmTodos(int duplaId)
        {
            var torneioId = await _context.Duplas.Where(d => d.Id == duplaId)
                .Select(d => (int?)d.Categoria.TorneioId).FirstOrDefaultAsync();
            if (torneioId is not int id) return NotFound();
            using var travaDoTorneio = await EncerramentoDaPartida.UmDeCadaVezPorTorneioAsync(id);

            // Os jogos que FALTAM; os feitos continuam valendo (Felipe, 23/12/2026).
            var faltam = DeuProblema.PorAcabar(await _context.Partidas
                .Include(p => p.Categoria).ThenInclude(c => c.Torneio)
                .Where(p => p.TorneioId == id && (p.Dupla1Id == duplaId || p.Dupla2Id == duplaId))
                .ToListAsync());
            foreach (var jogo in faltam)
                if (!await PodeControlarPlacarAsync(jogo)) return Forbid();

            if (faltam.Count == 0)
            {
                TempData["Erro"] = "Essa dupla não tem jogo por jogar.";
                return RedirectToAction("Jogos", "Torneios", new { id });
            }

            var links = new EncerramentoDaPartida.LinksDoAviso(
                Url.Action("Details", "Torneios", new { id }), Url.Action("Jogos", "Torneios", new { id }));
            var dupla = await _context.Duplas.Include(d => d.Jogador1).Include(d => d.Jogador2).FirstAsync(d => d.Id == duplaId);
            foreach (var jogo in faltam)
            {
                EncerramentoPorWo.Registrar(jogo, duplaId, FormatoDaPartida.De(jogo.Categoria?.Torneio, jogo));
                jogo.HorarioFimReal ??= DateTime.Now;
                jogo.SendoTransmitida = false;
                if (!FasesTorneio.EhFaseDeGrupos(jogo.Fase)) dupla.UltimaFase = jogo.Fase;
                await _context.SaveChangesAsync();
                // Um por um, como o W.O. de um jogo só: é aqui que a fase seguinte nasce.
                await _encerramento.AplicarAsync(jogo, true, links);
            }

            TempData["Sucesso"] = $"W.O. em {(faltam.Count == 1 ? "1 jogo" : $"{faltam.Count} jogos")} de {dupla.NomeDeExibicao}. "
                + "Os jogos que ela já fez continuam valendo, e o W.O. não mexe no Padelímetro de ninguém."
                + (faltam.Any(j => FasesTorneio.EhFaseDeGrupos(j.Fase)) ? " Se ela ainda se classificar, dê W.O. também no jogo seguinte." : "");
            return RedirectToAction("Jogos", "Torneios", new { id });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReabrirPartida(int id)
        {
            // Mesma trava do finalizar (ver ControlePlacar): reabrir apaga a fase que o robô cria.
            var torneioDaPartida = await _context.Partidas
                .Where(p => p.Id == id)
                .Select(p => p.TorneioId)
                .FirstOrDefaultAsync();
            using var travaDoTorneio = await EncerramentoDaPartida.UmDeCadaVezPorTorneioAsync(torneioDaPartida);

            var partida = await _context.Partidas.FindAsync(id);
            if (partida == null) return NotFound();
            if (!await PodeControlarPlacarAsync(partida)) return Forbid();

            bool eraWo = EncerramentoPorWo.Foi(partida);
            var (motivo, jogosDesfeitos) = await DesfazerOResultadoAsync(partida);
            if (motivo != null)
            {
                TempData["Erro"] = motivo;
            }
            else
            {
                await _context.SaveChangesAsync();

                TempData["Sucesso"] = $"O jogo {partida.Codigo} voltou pra AO VIVO. " +
                    (jogosDesfeitos > 0
                        ? $"A fase seguinte ({jogosDesfeitos} jogo(s)) foi desfeita e nasce de novo quando este resultado for confirmado."
                        : eraWo ? "O W.O. saiu, e o jogo recomeça sem placar."
                        : "O placar continua na tela pra você corrigir.");
            }

            return partida.TorneioId.HasValue
                ? RedirectToAction("Jogos", "Torneios", new { id = partida.TorneioId.Value })
                : RedirectToAction("ControlePlacar", new { id });
        }

        // TIRAR O RESULTADO de um jogo encerrado, com tudo que ele gerou. É o que o botão Reabrir faz e
        // o que o lápis faz quando alguém escolhe outra situação num jogo encerrado (25/12/2026). Quem
        // chama é que grava. Devolve o motivo da recusa (nulo = desfez) e quantos jogos sumiram junto.
        private async Task<(string? Motivo, int JogosDesfeitos)> DesfazerOResultadoAsync(Partida partida)
        {
            var daCategoria = await _context.Partidas
                .Where(p => p.CategoriaId == partida.CategoriaId)
                .ToListAsync();

            bool pelaCampanha = AberturaPelaCampanha.Ligada(await _context.Categorias.FindAsync(partida.CategoriaId));
            if (DesfazerDoJogo.MotivoParaNaoReabrir(partida, daCategoria, pelaCampanha) is { } motivo) return (motivo, 0);

            // 1. A fase que este resultado gerou some — ela era consequência dele. E o título, quando sai
            //    da tabela em vez de uma final (Americano, todos contra todos).
            var geradosDepois = DesfazerDoJogo.GeradosDepois(partida, daCategoria, pelaCampanha);
            if (geradosDepois.Count > 0) _context.Partidas.RemoveRange(geradosDepois);
            await _encerramento.Robo.TirarOTituloDaTabelaAsync(partida);

            // 2. O carimbo de eliminação do perdedor volta a ficar em aberto, e o campeão
            //    deixa de ser campeão (ele volta a ser só finalista).
            var perdedorId = partida.VencedorId == partida.Dupla1Id ? partida.Dupla2Id : partida.Dupla1Id;
            var envolvidas = await _context.Duplas
                .Where(d => d.Id == partida.Dupla1Id || d.Id == partida.Dupla2Id)
                .ToListAsync();
            foreach (var dupla in envolvidas)
            {
                // ⚠️ "Grupos", NÃO null: a coluna é NOT NULL no banco, e o valor neutro é o
                // padrão do modelo (Dupla.UltimaFase = "Grupos"), que quer dizer "ainda não
                // foi eliminada". Isto explodiu em produção no meio do torneio — o teste
                // passou porque o provedor EM MEMÓRIA não impõe NOT NULL. Regra pra levar
                // adiante: campo obrigatório se "limpa" voltando ao PADRÃO, não pra nulo.
                if (dupla.Id == perdedorId && !FasesTorneio.EhFaseDeGrupos(partida.Fase)) dupla.UltimaFase = "Grupos";
                if (dupla.Id == partida.VencedorId && dupla.UltimaFase == "Campeao") dupla.UltimaFase = "Final";
            }

            // 3. Se era a FINAL, o AJUSTE DE CAMPANHA da categoria desanda junto: o bônus do
            //    campeão e as penas de chave nasceram deste resultado (RANKING.md, "A campanha
            //    também move o número"). Tudo aqui desfaz por SUBTRAÇÃO DE DELTA, então a
            //    ordem entre campanha e linhas do jogo não importa mais. Campanha não conta
            //    como jogo, então JogosDePadelimetro fica quieto.
            //
            //    A regra mora em PadelimetroService.DesfazerCampanhaAsync (subtração de delta,
            //    pra não apagar o que veio depois) — a MESMA da correção de placar e do W.O.
            //    tardio da final.
            if (partida.Fase == "Final")
            {
                await PadelimetroService.DesfazerCampanhaAsync(_context, partida.CategoriaId);
            }

            // 4. O Padelímetro desanda o que aplicou: some a linha do extrato e o nível dos 4
            //    volta pro que era. Como o desfazer acontece minutos depois do erro, esta é a
            //    última partida aplicada e a subtração é exata; se não for, o replay do admin
            //    reconstrói tudo do zero (PadelimetroService.RecalcularTudoAsync). A regra
            //    mora em PadelimetroService.DesfazerPartidaAsync — a MESMA usada pela
            //    correção de placar sem reabrir e pelo W.O. tardio (ver os dois lá embaixo
            //    e em RegistrarWo).
            await PadelimetroService.DesfazerPartidaAsync(_context, partida.Id);

            // 5. O torneio deixa de estar finalizado se era esta final que o encerrava.
            if (partida.Fase == "Final" && partida.TorneioId is int torneioId)
            {
                var torneio = await _context.Torneios.FindAsync(torneioId);
                if (torneio != null && torneio.Status == "Finalizado") torneio.Status = "Fase de Grupos";
            }

            // 6. E aí sim o jogo volta pra quadra.
            partida.Status = "AoVivo";
            partida.VencedorId = null;
            partida.HorarioFimReal = null;
            partida.HorarioInicioReal ??= DateTime.Now;
            // Reabrir devolve o jogo PRA QUADRA, e jogo em quadra tem alguém sacando: sem isto
            // o placar corrigido volta ao vivo com o card sem bolinha (Services/SaqueDoJogo).
            SaqueDoJogo.DefinirNaLargada(partida);

            // Reabrir um W.O. desfaz o W.O. junto: o jogo volta a ser um jogo por acontecer, e o
            // placar convencional sai com ele — ninguém jogou aqueles games.
            if (EncerramentoPorWo.Foi(partida))
            {
                partida.GamesDupla1 = null;
                partida.GamesDupla2 = null;
                EncerramentoPorWo.Limpar(partida);
            }

            return (null, geradosDepois.Count);
        }

        // PASSAR O SAQUE PRA OUTRA DUPLA, de um toque, no próprio card AO VIVO.
        //
        // 🗣️ Felipe, 11/09/2026: *"permita o organizador/marcador alterar a bolinha"* — e o
        // contexto de por que isso não podia morar só na tela do lápis: *"normalmente (nao é
        // sempre), se marca a bolinha na primeira virada de quadra (normalmente se vira após o
        // 3º game, depois de 2 em 2, até finalizar a partida)"*. Ou seja: o saque muda MUITAS
        // vezes por jogo, e cada mudança não pode custar abrir tela, salvar e voltar.
        //
        // ⚠️ NÃO automatizei a virada a cada game de propósito: ele mesmo disse que "não é
        // sempre" (tie-break, dupla que erra a ordem, jogo que retoma depois da chuva). Régua
        // automática aqui escreveria na tela do torcedor uma informação que ninguém conferiu.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TrocarSaque(int id, int duplaId, string? voltarPara = null, string? filtros = null)
        {
            var partida = await _context.Partidas.FindAsync(id);
            if (partida == null) return NotFound();

            // A MESMA régua de quem já podia marcar saque pelo Controle de Partida: organização,
            // marcador do torneio, admin, e quem o organizador liberou (Services/QuemMarcaOPlacar).
            // Uma régua própria aqui seria a quarta porta do mesmo dado.
            if (!await PodeMarcarPlacarAsync(partida)) return Forbid();

            // ⚠️ SÓ JOGO EM QUADRA. A bolinha responde "quem está sacando AGORA" — num jogo
            // agendado ela promete o que não existe, e é exatamente o estado que o
            // Services/DesfazerDoJogo limpa quando o jogo sai da quadra.
            if (partida.Status != "AoVivo") return BadRequest();
            if (!SaqueDoJogo.EhDesteJogo(partida, duplaId)) return BadRequest();

            partida.DuplaSacandoId = duplaId;
            await _context.SaveChangesAsync();

            // Quem veio por `fetch` (o toque na bolinha, que não recarrega a página) leva o
            // estado gravado de volta em JSON — o servidor tem a última palavra, igual ao −/+
            // do placar. E o TIPO da resposta é o sinal de sucesso do outro lado: sessão
            // vencida responde 302 pra tela de login, que o `fetch` segue e entrega como 200.
            if (Request.Headers.XRequestedWith == "XMLHttpRequest")
                return Json(new { partidaId = partida.Id, duplaSacandoId = partida.DuplaSacandoId });

            // Sem JavaScript o toque é um POST comum: volta pra lista de onde veio.
            return VoltarDaLargada(partida, id, voltarPara, filtros);
        }

        // POST: Partidas/ControlePlacar/5
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        // `voltarPara`: o organizador que veio da página do torneio volta pra ela. Sem isto,
        // mudar quadra ou qualquer informação aqui o despejava em /Torneios/Jogos — as abas
        // mãe (Inscritos, Grupos, Chaves) sumiam e ele achava que tinha perdido o caminho.
        public async Task<IActionResult> ControlePlacar(int id, string status, int? gamesDupla1, int? gamesDupla2, string? nomeQuadra, string? linkTransmissao, bool aplicarLinkNaQuadra = false, int? duplaSacandoId = null, string? voltarPara = null, string? filtros = null,
            // A CONTAGEM DO TIE-BREAK (12/09/2026). Nulo = a tela não mandou o campo — aba aberta
            // antes deste deploy, ou torneio sem tie-break configurado. Nesse caso o que está
            // gravado FICA: zerar aqui apagaria a contagem da quadra num salvar que só queria
            // trocar a quadra ou o link da câmera.
            int? pontosTieBreak1 = null, int? pontosTieBreak2 = null, bool fecharSet = false,
            [Bind(Prefix = "visto")] PlacarVisto? visto = null)
        {
            // UM FINALIZAR DE CADA VEZ POR TORNEIO (ensaio do Er, 10/09/2026, anomalia C1 — ver
            // EncerramentoDaPartida.UmDeCadaVezPorTorneioAsync): a trava vem ANTES do FindAsync,
            // que é a primeira leitura desta partida neste contexto, e segura até o último
            // `return`. Vale pra todo POST desta tela, e não só pro "Finalizada", de propósito:
            // um salvar de placar que entrasse no meio de um finalizar do mesmo torneio veria
            // metade do estado.
            var torneioDaPartida = await _context.Partidas
                .Where(p => p.Id == id)
                .Select(p => p.TorneioId)
                .FirstOrDefaultAsync();
            using var travaDoTorneio = await EncerramentoDaPartida.UmDeCadaVezPorTorneioAsync(torneioDaPartida);

            var partida = await _context.Partidas.FindAsync(id);
            if (partida == null) return NotFound();

            // Sem isto, qualquer um que alcançasse a rota mudava o placar de qualquer jogo.
            bool ehDaMesa = await PodeControlarPlacarAsync(partida);
            if (!ehDaMesa && !await LiberadoPeloTorneioAsync(partida)) return Forbid();

            // São as três da tela. Uma quarta deixaria o jogo fora de todas as listas.
            if (status is not ("Agendada" or "AoVivo" or "Finalizada")) return BadRequest();

            // ⚠️ SÓ VALE O QUE A PESSOA MUDOU (25/12/2026, ViewModels/PlacarVisto). A tela fica aberta
            // enquanto o jogo anda: quem entrava no 3 x 2 pra trocar a quadra devolvia o 3 x 2 num jogo
            // que já estava 5 x 3, e quem abria com o jogo agendado o tirava da quadra. Campo igual ao
            // que a tela mostrava fica com o que está gravado — o "não toquei neste lado" da Mesa.
            if (visto?.Status != null)
            {
                bool mexeuNoJogo = status != visto.Status
                    || gamesDupla1 != visto.Games1 || gamesDupla2 != visto.Games2;

                // Placar ou situação escolhidos olhando um jogo que já mudou de situação: não dá pra
                // adivinhar o que a pessoa faria vendo o de agora, então quem responde é ela.
                if (mexeuNoJogo && partida.Status != visto.Status)
                {
                    TempData["Erro"] = $"O jogo {partida.Codigo} "
                        + partida.Status switch
                        {
                            "Finalizada" => "foi encerrado",
                            "AoVivo" => "entrou em quadra",
                            _ => "voltou pra agendado"
                        }
                        + " enquanto esta tela estava aberta, e nada foi salvo. Confira como ele está agora e salve de novo.";
                    return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
                }

                if (status == visto.Status) status = partida.Status;
                if (gamesDupla1 == visto.Games1) gamesDupla1 = partida.GamesDupla1;
                if (gamesDupla2 == visto.Games2) gamesDupla2 = partida.GamesDupla2;
                if (pontosTieBreak1 == visto.Pontos1) pontosTieBreak1 = null;   // nulo = o gravado fica
                if (pontosTieBreak2 == visto.Pontos2) pontosTieBreak2 = null;
                if (duplaSacandoId == visto.Sacando) duplaSacandoId = partida.DuplaSacandoId;
                if (nomeQuadra == visto.Quadra) nomeQuadra = partida.NomeQuadra;
                if (linkTransmissao == visto.Link) linkTransmissao = partida.LinkTransmissao;
            }

            // Quem joga marca o jogo pra FRENTE: dá a largada, lança o placar e encerra. Voltar
            // atrás é da organização — a regra já estava escrita em Services/QuemMarcaOPlacar.
            if (!ehDaMesa && (partida.Status == "Finalizada" || (status == "Agendada" && partida.Status != "Agendada")))
            {
                TempData["Erro"] = partida.Status == "Finalizada"
                    ? "Esse jogo já foi encerrado. Se o placar saiu errado, chame a organização do torneio."
                    : "Esse jogo já está em quadra. Pra voltar pra lista, chame a organização do torneio.";
                return VoltarDaLargada(partida, id, voltarPara, filtros);
            }

            // Quem entra só pela liberação do torneio marca o JOGO: games, saque e status.
            // Quadra e transmissão são operação da mesa — os campos que vierem no POST são
            // ignorados (a tela nem os desenha, mas formulário montado à mão viria por aqui),
            // valendo o que a partida já tem.
            if (!ehDaMesa)
            {
                nomeQuadra = partida.NomeQuadra;
                linkTransmissao = partida.LinkTransmissao;
                aplicarLinkNaQuadra = false;
            }

            // Campo vazio TIRA a transmissão; texto que não é endereço não mexe nela — e o resto do
            // salvar segue, porque o placar é o que a pessoa veio fazer aqui.
            if (!string.IsNullOrWhiteSpace(linkTransmissao))
            {
                var endereco = TransmissaoDaQuadra.Endereco(linkTransmissao);
                if (endereco == null && ehDaMesa)
                    TempData["Erro"] = "O link da transmissão não foi trocado: ele precisa ser um endereço de página, "
                                     + "como https://youtube.com/live/...";
                linkTransmissao = endereco ?? partida.LinkTransmissao;
            }

            // TIRAR UM JOGO DE "FINALIZADA" É REABRIR, também por aqui (25/12/2026): trocar só a situação
            // deixava de pé a fase seguinte, o Padelímetro e o campeão do resultado que acabou de sair.
            if (partida.Status == "Finalizada" && status != "Finalizada")
            {
                var (motivoDoReabrir, _) = await DesfazerOResultadoAsync(partida);
                if (motivoDoReabrir != null)
                {
                    TempData["Erro"] = motivoDoReabrir;
                    return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
                }
            }

            // Guardado ANTES de mexer no status: "acabou de terminar" é diferente de "está
            // terminada". Corrigir o placar de um jogo já encerrado é rotina no meio do
            // torneio, e sem esta distinção cada correção chamaria os jogadores da partida
            // seguinte de novo — e, pior, a seguinte da seguinte, porque a primeira já
            // estaria marcada como avisada.
            bool acabouDeTerminar = status == "Finalizada" && partida.Status != "Finalizada";

            // O FORMATO deste jogo, lido uma vez: decide tie-break, sets e o que se pode finalizar.
            var formatoDoJogo = FormatoDaPartida.De(
                partida.TorneioId is int idDoTorneioDoFormato ? await _context.Torneios.FindAsync(idDoTorneioDoFormato) : null,
                partida);

            // JOGO DE VÁRIOS SETS (19/11/2026, Services/SetsDoJogo): finalizar só com alguém tendo
            // vencido os sets — sem isto, 1x0 em sets no meio do 2º set daria o jogo a quem levou o 1º.
            if (acabouDeTerminar && SetsDoJogo.MotivoParaNaoFinalizar(formatoDoJogo, partida) is { } motivoDosSets)
            {
                TempData["Erro"] = $"Jogo {partida.Codigo}: {motivoDosSets}";
                return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
            }

            // Corrigir um resultado pode mudar quem passa: a foto de antes é comparada depois de gravar.
            bool corrigindo = partida.Status == "Finalizada" && status == "Finalizada";
            var passavam = corrigindo ? await _encerramento.Robo.QuemPassaAsync(partida) : new List<int>();

            bool mudouOPlacar = partida.GamesDupla1 != gamesDupla1 || partida.GamesDupla2 != gamesDupla2;
            // A Mesa recusa toque mais velho que isto (Services/PlacarDaMesa). Correção de jogo encerrado
            // não mexe: é por esta hora que o recálculo do Padelímetro põe os jogos em ordem.
            if (mudouOPlacar && partida.Status != "Finalizada") partida.PlacarMarcadoEm = DateTime.Now;
            partida.GamesDupla1 = gamesDupla1;
            partida.GamesDupla2 = gamesDupla2;

            // OS PONTOS DO TIE-BREAK. ⚠️ Só entram onde o tie-break PODE acontecer
            // (Services/TieBreakDoJogo): alvo configurado, contagem "até" e fase de número
            // ímpar. Num torneio sem contagem, um POST montado à mão não grava nada.
            if (pontosTieBreak1 != null || pontosTieBreak2 != null)
            {
                // O super tie-break do 1x1 (Services/SetsDoJogo) conta nos mesmos campos.
                if (TieBreakDoJogo.PodeAcontecer(formatoDoJogo)
                    || SetsDoJogo.EmSuperTieBreak(formatoDoJogo, partida.SetsDupla1, partida.SetsDupla2))
                {
                    partida.PontosTieBreak1 = TieBreakDoJogo.PontoValido(pontosTieBreak1 ?? partida.PontosTieBreak1 ?? 0);
                    partida.PontosTieBreak2 = TieBreakDoJogo.PontoValido(pontosTieBreak2 ?? partida.PontosTieBreak2 ?? 0);
                }
            }

            // ⚠️ A TERCEIRA PORTA DO NOME DE QUADRA, e a mais silenciosa: aqui ele chega como
            // TEXTO LIVRE do formulário do placar. As outras duas (criar e editar torneio) já
            // recusam nome repetido desde 21/08/2026, mas era por AQUI que um nome fora da
            // lista voltava — e nome fora da lista some da grade (que só conhece as
            // cadastradas) e atrai o link de transmissão de uma quadra homônima.
            //
            // Mesma régua que Services/TrocaDeQuadra já aplica. Torneio sem quadra cadastrada
            // continua aceitando texto livre, como sempre fez.
            if (!string.IsNullOrWhiteSpace(nomeQuadra) && partida.TorneioId != null)
            {
                var doTorneio = await _context.Quadras
                    .Where(q => q.TorneioId == partida.TorneioId)
                    .Select(q => new { q.Nome, q.ClubeId })
                    .ToListAsync();

                var escolhida = doTorneio.FirstOrDefault(q => q.Nome == nomeQuadra);
                if (doTorneio.Count == 0 || escolhida != null)
                {
                    // ⚠️ A QUADRA LEVA O CLUBE JUNTO (06/12/2026). 🗣️ Felipe, na 3ª Etapa EPT: a Quartas 3
                    // foi pro Radar 1 por aqui e ficou com o clube do Er — esta porta trocava só o nome.
                    // Mesma régua da troca de horários (TorneiosController.Chaves): clube da quadra,
                    // senão o do torneio; jogo e quadra sem clube continuam sem.
                    if (escolhida != null && partida.NomeQuadra != nomeQuadra
                        && (partida.ClubeId != null || escolhida.ClubeId != null))
                    {
                        partida.ClubeId = escolhida.ClubeId
                            ?? await _context.Torneios.Where(t => t.Id == partida.TorneioId)
                                .Select(t => t.ClubeId).FirstOrDefaultAsync();
                    }
                    partida.NomeQuadra = nomeQuadra;
                }
            }
            else
            {
                partida.NomeQuadra = nomeQuadra;
            }

            partida.LinkTransmissao = linkTransmissao;

            // ⚠️ PLACAR DIGITADO AQUI DESFAZ O W.O. — a dupla apareceu e o jogo aconteceu.
            // Sem esta linha o jogo ficaria com placar de verdade e marca de W.O. pra sempre,
            // fora do Padelímetro, sem nenhuma tela explicando por quê.
            // Só com placar novo (25/12/2026): salvar a quadra ou o link de um W.O. tirava a marca, e o
            // 6x0 que ninguém jogou entrava no Padelímetro.
            if (mudouOPlacar) EncerramentoPorWo.Limpar(partida);

            // ⚠️ SET VELHO NÃO DECIDE JOGO CORRIGIDO.
            //
            // Esta tela edita só GAMES — quem escreve sets é a Mesa de Controle
            // (Services/PlacarDaMesa). E o vencedor sai dos sets primeiro (QuemVenceu), então
            // corrigir "9x3" para "3x9" aqui trocava os games e deixava o set 1x0 antigo
            // mandando: o placar dizia uma coisa e o vencedor continuava sendo o outro.
            //
            // Foi o que deixou a FINAL do Mata-Mata Geral com o campeão errado no Interno de
            // 05/08/2026 (jogo 416: 6x4 com a vitória gravada pra quem fez 4).
            //
            // Quando o set contradiz o placar que acabou de ser salvo, ele está velho: sai de
            // cena e os games decidem. Set coerente fica onde está — jogo de 2 sets lançado
            // pela Mesa não é desfeito por uma passada aqui.
            // ⚠️ SÓ EM JOGO DE UM SET (19/11/2026): no de vários sets, "sets pra um lado, games pro
            // outro" é o 2º set de quem perdeu o 1º — apagar ali jogava fora o set fechado.
            if (!SetsDoJogo.TemMaisDeUmSet(formatoDoJogo)
                && QuemVenceu.PorSets(partida) is { } porSets && QuemVenceu.PorGames(partida) is { } porGames
                && porSets != porGames)
            {
                partida.SetsDupla1 = null;
                partida.SetsDupla2 = null;
            }

            // Em branco ou empatado ninguém venceu, e o jogo saía com a dupla 1 vencedora. O Finalizar
            // da lista e o da Mesa já recusavam; esta porta não (25/12/2026). Vale pra correção também.
            if (status == "Finalizada" && QuemVenceu.MotivoParaNaoFinalizar(partida) is { } semVencedor)
            {
                TempData["Erro"] = $"Jogo {partida.Codigo}: {semVencedor}";
                return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
            }

            // Decidido em sets, a tela só tem o último set. Inverter os games dele salvava um placar que
            // dizia uma coisa e uma vitória que dizia outra (25/12/2026).
            if (corrigindo && SetsDoJogo.TemMaisDeUmSet(formatoDoJogo)
                && (mudouOPlacar || pontosTieBreak1 != null || pontosTieBreak2 != null)
                && !SetsDoJogo.CorrigirOUltimoSet(partida))
            {
                TempData["Erro"] = $"Jogo {partida.Codigo}: aqui dá pra acertar só o placar do último set, sem trocar "
                    + "quem venceu. Pra corrigir outro set ou o vencedor, salve o jogo como \"Agendada\" e marque os sets de novo.";
                return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
            }

            // Quem saca só pode ser uma das duas duplas DESTE jogo (Services/SaqueDoJogo).
            // Vazio = "não mostrar", e ele continua valendo pro jogo JÁ em quadra: é a saída de
            // quem não sabe quem está sacando e prefere não mentir pro torcedor.
            partida.DuplaSacandoId = SaqueDoJogo.EhDesteJogo(partida, duplaSacandoId) ? duplaSacandoId : null;

            // Aplica o link (e a quadra) a todos os PRÓXIMOS jogos da mesma quadra — a câmera
            // costuma cobrir a quadra o dia inteiro. Só toca jogos ainda não finalizados; os que
            // já aconteceram ficam com o link que já tinham (histórico preservado).
            //
            // ⚠️ LINK VAZIO NÃO SE ESPALHA (04/12/2026): a caixa passou a vir MARCADA, então ela viaja
            // em todo "Salvar" — e salvar o placar de um jogo sem link apagava a câmera de todos os
            // próximos da quadra. Tirar o link de vários jogos é coisa de fazer jogo a jogo.
            if (aplicarLinkNaQuadra && !string.IsNullOrWhiteSpace(linkTransmissao)
                && !string.IsNullOrWhiteSpace(nomeQuadra) && partida.TorneioId.HasValue)
            {
                var proximosDaQuadra = await _context.Partidas
                    .Where(p => p.TorneioId == partida.TorneioId
                             && p.NomeQuadra == nomeQuadra
                             && p.Status != "Finalizada"
                             && p.Id != partida.Id)
                    .ToListAsync();

                foreach (var outra in proximosDaQuadra)
                {
                    outra.LinkTransmissao = linkTransmissao;
                    outra.SendoTransmitida = outra.Status == "AoVivo" && !string.IsNullOrEmpty(linkTransmissao);
                }
            }

            // Transição de Status e Cronômetro
            if (status == "AoVivo" && partida.Status != "AoVivo")
            {
                partida.HorarioInicioReal ??= DateTime.Now;
                partida.HorarioFimReal = null;
                partida.SendoTransmitida = !string.IsNullOrEmpty(linkTransmissao);

                // ⚠️ A LARGADA VENCE O CAMPO VAZIO DO FORMULÁRIO, e é DEPOIS dele de propósito.
                // O "Não mostrar" desta tela vem PRÉ-MARCADO em todo jogo que nunca teve saque
                // — tratá-lo como escolha aqui seria o vazio voltando pela porta dos fundos, em
                // quem deu a largada por este <select> sem nem olhar pra bolinha. Com o jogo já
                // no ar o `if` não roda, e aí o "Não mostrar" é escolha de verdade e é obedecido.
                SaqueDoJogo.DefinirNaLargada(partida);
            }
            else if (status == "Finalizada" && partida.Status != "Finalizada")
            {
                partida.HorarioInicioReal ??= DateTime.Now;
                partida.HorarioFimReal = DateTime.Now;
                partida.SendoTransmitida = false;

                // Quem venceu sai de Services/QuemVenceu — a mesma função que a classificação
                // de grupos usa. A conta que morava aqui comparava os campos NULÁVEIS direto
                // e ignorava sets, então divergia das outras duas cópias da mesma pergunta.
                int vencedorId = QuemVenceu.Da(partida)!.Value;   // garantido pela recusa lá em cima
                partida.VencedorId = vencedorId;

                int perdedorId = (vencedorId == partida.Dupla1Id) ? partida.Dupla2Id : partida.Dupla1Id;

                // Carimba a fase em que o perdedor caiu (útil para o perfil do jogador depois).
                // Aceita as DUAS grafias de fase de grupos ("Fase de Grupos" e "Grupo A/B/...").
                if (!FasesTorneio.EhFaseDeGrupos(partida.Fase))
                {
                    var perdedor = await _context.Duplas.FindAsync(perdedorId);
                    if (perdedor != null) perdedor.UltimaFase = partida.Fase;
                }
            }
            // ⚠️ CORRIGIR O PLACAR DE UM JOGO JÁ FINALIZADO.
            //
            // Este ramo não existia, e era a raiz do "atualizei o placar errado e ele não
            // corrigiu o chaveamento". O vencedor só era calculado na TRANSIÇÃO pra
            // finalizada; depois disso, mexer no placar trocava os games e deixava o
            // `VencedorId` antigo de pé — e a fase seguinte, que nasceu daquele vencedor,
            // seguia com a dupla errada. No Interno de 05/08 isso deixou dois jogos de grupo
            // e a FINAL da chave geral com vencedor contradizendo o próprio placar.
            else if (corrigindo)
            {
                // ⚠️ O PADELÍMETRO PRECISA VOLTAR À ESTACA ZERO ANTES DE QUALQUER OUTRA COISA.
                // Achado de 21/08/2026: até então esta correção mexia em VencedorId/UltimaFase/
                // fase seguinte, mas nunca chamava isto — e AplicarAsync (mais abaixo, dentro
                // do encerramento) via a linha do extrato JÁ EXISTENTE (a do placar velho) e
                // não fazia nada, porque o guard de idempotência olha só "existe linha?", não
                // "a linha bate com o placar de agora?". O nível dos 4 jogadores ficava
                // calculado pelo placar ERRADO até alguém rodar o replay manual — mesmo quando
                // o vencedor não mudou: o delta depende da MARGEM de games
                // (Padelimetro.FatorDeGames), então apertar ou alargar o placar já é motivo
                // pra recalcular. Sem custo se este jogo nunca entrou no Padelímetro (W.O.,
                // torneio restrito etc.) — o método não faz nada quando não há extrato.
                await PadelimetroService.DesfazerPartidaAsync(_context, partida.Id);

                var novoVencedor = QuemVenceu.Da(partida);
                if (novoVencedor != null && novoVencedor != partida.VencedorId)
                {
                    partida.VencedorId = novoVencedor;

                    // Na FINAL, a campanha da categoria nasceu do campeão antigo: desanda
                    // aqui (subtração de delta, uma regra só — PadelimetroService) pro
                    // gancho do CoroarCampeao, que roda de novo no encerramento lá embaixo,
                    // reaplicá-la com o carimbo certo. O SaveChanges deste método acontece
                    // ANTES do encerramento, que é o que o guard de idempotência exige.
                    // Sem isto, o EX-campeão ficava com o "+10 de campanha" no extrato.
                    if (partida.Fase == "Final")
                    {
                        await PadelimetroService.DesfazerCampanhaAsync(_context, partida.CategoriaId);
                    }

                    var perdedorId = novoVencedor == partida.Dupla1Id ? partida.Dupla2Id : partida.Dupla1Id;
                    if (!FasesTorneio.EhFaseDeGrupos(partida.Fase))
                    {
                        var perdedor = await _context.Duplas.FindAsync(perdedorId);
                        if (perdedor != null) perdedor.UltimaFase = partida.Fase;

                        var novoDono = await _context.Duplas.FindAsync(novoVencedor);
                        if (novoDono != null && novoDono.UltimaFase == partida.Fase) novoDono.UltimaFase = "Grupos";
                    }
                }
            }
            // O mesmo que o "Voltar pra agendado" da lista: placar de jogo que não começou é número que
            // ninguém sabe de onde veio.
            else if (status == "Agendada" && partida.Status != "Agendada")
            {
                DesfazerDoJogo.VoltarParaAgendado(partida);
            }

            partida.Status = status;

            // "SALVAR E FECHAR O SET" (19/11/2026, Services/SetsDoJogo): com os games que acabaram de
            // ser digitados. Volta pra esta mesma tela — o próximo set se marca daqui.
            if (fecharSet)
            {
                if (partida.Status == "AoVivo" && SetsDoJogo.PodeFecharSet(formatoDoJogo, partida))
                {
                    SetsDoJogo.Fechar(formatoDoJogo, partida);
                    TempData["Sucesso"] = $"Set fechado — sets {partida.SetsDupla1} x {partida.SetsDupla2} ({partida.PlacarDosSets}). "
                        + (SetsDoJogo.JogoDecidido(formatoDoJogo, partida.SetsDupla1, partida.SetsDupla2)
                            ? "Jogo decidido: é só finalizar."
                            : SetsDoJogo.EmSuperTieBreak(formatoDoJogo, partida.SetsDupla1, partida.SetsDupla2)
                                ? "1 x 1: agora é o super tie-break de 10."
                                : "Próximo set em jogo.");
                }
                else
                {
                    TempData["Erro"] = "Placar salvo, mas o set ainda não terminou — confira o placar.";
                }
                partida.PlacarMarcadoEm = DateTime.Now;
                _context.Update(partida);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(ControlePlacar), new { id, voltarPara });
            }

            _context.Update(partida);
            await _context.SaveChangesAsync();

            // A fase seguinte saiu do resultado que acabou de mudar: quem passa agora entra no lugar.
            if (corrigindo && await _encerramento.Robo.AcertarAChaveAsync(partida, passavam) is { } acerto)
                TempData[acerto.Avisar ? "Erro" : "Sucesso"] = $"Placar corrigido. {acerto.Recado}";

            // ====================================================================
            // O ENCERRAMENTO — O MESMO DA MESA DE CONTROLE
            // ====================================================================
            //
            // ⚠️ Padelímetro, robôs de chaveamento e avisos moram todos em
            // Services/EncerramentoDaPartida. Até 06/08/2026 cada tela tinha a própria
            // versão disto, e o que acontecia no fim de um jogo dependia de POR ONDE o
            // placar tinha sido lançado: esta aqui, por exemplo, não movia o Padelímetro —
            // o nível dos 4 jogadores não mudava e o extrato do perfil ficava sem a linha.
            if (status == "Finalizada" && partida.TorneioId.HasValue)
            {
                await _encerramento.AplicarAsync(partida, acabouDeTerminar,
                    new EncerramentoDaPartida.LinksDoAviso(
                        Url.Action("Details", "Torneios", new { id = partida.TorneioId }),
                        Url.Action("Jogos", "Torneios", new { id = partida.TorneioId })));

                // O banner "a quadra vagou" é estado de TELA (TempData), não de domínio —
                // por isso continua aqui e não no serviço.
                if (acabouDeTerminar) await SugerirProximoDaQuadraAsync(partida);
            }

            // Volta pra tela de onde o organizador veio (a página do torneio tem as abas mãe;
            // /Torneios/Jogos é só a lista). Lista fechada de destinos: campo de formulário
            // nunca pode virar redirecionamento pra qualquer lugar.
            // ⚠️ E o RECORTE da lista volta junto (12/09/2026) — o mesmo `filtros` do
            // VoltarDaLargada aqui em cima, por Services/FiltrosDaListaDeJogos.
            var rotaDaVolta = FiltrosDaListaDeJogos.Reaproveitar(filtros);
            rotaDaVolta["id"] = partida.TorneioId;

            return voltarPara == "Details"
                ? RedirectToAction("Details", "Torneios", rotaDaVolta, fragment: "jogosDoTorneio")
                : RedirectToAction("Jogos", "Torneios", rotaDaVolta);
        }

    }
}