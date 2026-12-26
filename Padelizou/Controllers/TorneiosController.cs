using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using System.Security.Claims;

namespace Padelizou.Controllers
{
    public partial class TorneiosController : Controller
    {
        private readonly DbPadelContext _context;
        private readonly IEstatisticasService _estatisticas;
        private readonly IPalpiteService _palpites;
        private readonly IReacaoService _reacoes;
        private readonly IWebHostEnvironment _env;
        // Sem IEmailService de propósito: e-mail daqui sai pela FilaDeAvisos, junto do push
        // (EnviarParaJogadorAsync enfileira os dois canais). SMTP dentro da requisição foi o
        // "Publicando o torneio…" de minutos de 07/08/2026 — não voltar.
        private readonly IPushNotificationService _pushService;
        private readonly IPagamentoInscricaoService _pagamentos;
        private readonly TaxasExibicao _taxas;
        private readonly RegistroResultadosSettings _registro;
        private readonly ILogger<TorneiosController> _logger;
        private readonly IPadelimetroService _padelimetro;
        private readonly EncerramentoDaPartida _encerramento;
        private readonly AvisoDeInscricaoNoTorneio _avisoDeInscricao;
        private readonly AvisoDePlacarAoVivo _avisoDePlacar;
        // A hora de um jogo mudou com a chave pública: anota aqui, e o aviso sai pelo relógio
        // (Services/AvisoDeHorarioMudado) depois de a grade ficar quieta.
        private readonly AvisosDeHorarioPendentes _avisosDeHorario;

        // Injeta o banco de dados
        public TorneiosController(DbPadelContext context, IEstatisticasService estatisticas, IPalpiteService palpites,
            IReacaoService reacoes,
            IWebHostEnvironment env, IPushNotificationService pushService,
            IPagamentoInscricaoService pagamentos, Microsoft.Extensions.Options.IOptions<TaxasExibicao> taxas,
            Microsoft.Extensions.Options.IOptions<RegistroResultadosSettings> registro,
            ILogger<TorneiosController> logger, IPadelimetroService padelimetro,
            EncerramentoDaPartida encerramento, AvisoDeInscricaoNoTorneio avisoDeInscricao,
            AvisoDePlacarAoVivo avisoDePlacar, AvisosDeHorarioPendentes avisosDeHorario)
        {
            _avisoDeInscricao = avisoDeInscricao;
            _avisosDeHorario = avisosDeHorario;
            _avisoDePlacar = avisoDePlacar;
            _context = context;
            _estatisticas = estatisticas;
            _palpites = palpites;
            _reacoes = reacoes;
            _env = env;
            _pushService = pushService;
            _pagamentos = pagamentos;
            _taxas = taxas.Value;
            _registro = registro.Value;
            _logger = logger;
            _padelimetro = padelimetro;
            _encerramento = encerramento;
        }

        // Notifica quem tem NotificarSeguidosTorneio marcado e segue algum dos jogadores que
        // acabou de se inscrever num torneio (usado por DuplasController seria o ideal, mas o
        // gancho fica aqui perto de InscreverIndividual pra reaproveitar os mesmos campos —
        // ver também o gancho equivalente em DuplasController.Create).
        private async Task NotificarSeguidoresDeInscricaoAsync(int torneioId, IEnumerable<int> jogadoresInscritos)
        {
            var torneio = await _context.Torneios.FindAsync(torneioId);
            if (torneio == null) return;

            var jogadores = await _context.Jogadores
                .Where(j => jogadoresInscritos.Contains(j.Id))
                .ToDictionaryAsync(j => j.Id, j => j.Nome);

            var seguidores = await _context.SeguidoresJogador
                .Include(s => s.Seguidor)
                .Where(s => jogadoresInscritos.Contains(s.SeguidoId) && s.Seguidor.NotificarSeguidosTorneio)
                .ToListAsync();

            var url = Url.Action("Details", "Torneios", new { id = torneioId });

            // Só ENFILEIRA: a FilaDeAvisos entrega por fora da requisição. O e-mail inline que
            // morava aqui saía em dobro (a fila já cobre o canal) e segurava a tela de quem
            // estava se inscrevendo.
            //
            // ⚠️ SEM E-MAIL desde 09/08/2026 — mesma decisão e mesmo motivo do gêmeo em
            // DuplasController: bilhete social não vale uma linha na caixa de entrada de
            // ninguém, e cada um desses gasta cota que a recuperação de senha precisa.
            foreach (var grupo in seguidores.GroupBy(s => s.SeguidorId))
            {
                var seguidor = grupo.First().Seguidor;
                var nomesQueSigo = grupo.Select(s => jogadores.TryGetValue(s.SeguidoId, out var nome) ? nome : "").Where(n => n != "");
                var titulo = "Alguém que você segue se inscreveu num torneio";
                var corpo = $"{string.Join(" e ", nomesQueSigo)} se inscreveu em {torneio.Nome}.";

                await _pushService.EnviarParaJogadorAsync(seguidor.Id, titulo, corpo, url,
                    AlcanceDoAviso.AppSemEmail);
            }
        }

        // Salva a capa do torneio (redimensionada e recodificada) e devolve o caminho relativo
        // pra gravar no banco, ou null se a imagem não pôde ser processada.
        private Task<ResultadoDaImagem> SalvarCapaAsync(IFormFile arquivo) =>
            ImagemEnviada.SalvarAsync(arquivo, _env.WebRootPath, "capas-torneio", FormatoDeImagem.CapaTorneio, _logger);

        // Quem manda neste torneio: o organizador (criador ou adicionado) — e o admin do
        // Padelizou, em QUALQUER torneio.
        //
        // O admin precisa disso pra socorrer organizador travado: no dia do torneio, com as
        // quadras ocupadas, o problema é sempre urgente, e "me adiciona como organizador"
        // depende justamente da pessoa que não está conseguindo mexer no sistema. Antes o
        // único caminho era ir no banco na mão.
        //
        // A checagem é sobre o jogadorId RECEBIDO, não sobre o claim de quem chamou: esta
        // função também responde "fulano já manda aqui?" no AdicionarOrganizador, e ler o
        // claim faria a resposta ser sobre outra pessoa.
        private async Task<bool> EhOrganizadorAsync(int torneioId, int jogadorId)
        {
            if (jogadorId <= 0) return false;

            if (await _context.TorneioOrganizadores
                    .AnyAsync(o => o.TorneioId == torneioId && o.JogadorId == jogadorId))
                return true;

            return await _context.Jogadores
                .AnyAsync(j => j.Id == jogadorId && (j.IsAdminRaiz || j.IsAdminGeral));
        }

        // O MARCADOR opera o dia de jogo: Mesa de Controle, placar, largada, W.O., check-in
        // e o remendo da grade (trocar quadra/horário, refazer). Organizador e admin passam
        // junto — quem pode mais pode o menos. O que o marcador NÃO alcança continua atrás
        // de EhOrganizadorAsync: inscrições, dinheiro, edição, sorteio e comunicado.
        //
        // A lista de onde o marcador entra é escrita gate a gate, de propósito (fail-closed):
        // é a checagem que o inclui, nunca uma linha em TorneioOrganizadores — ver o
        // comentário em Models/TorneioMarcador.
        private async Task<bool> PodeOperarODiaDeJogoAsync(int torneioId, int jogadorId)
        {
            if (jogadorId <= 0) return false;

            if (await _context.TorneioMarcadores
                    .AnyAsync(m => m.TorneioId == torneioId && m.JogadorId == jogadorId))
                return true;

            return await EhOrganizadorAsync(torneioId, jogadorId);
        }

        // Organizar junto não é ver o caixa. Quem CRIOU o torneio (e o admin da plataforma, que
        // precisa disso pra dar suporte) vê dinheiro; quem foi adicionado pra ajudar, não —
        // ver o dinheiro é o único poder que não vem junto (ver AcessoAoDinheiroDoTorneio).
        private async Task<bool> PodeVerDinheiroAsync(int torneioId, int jogadorId)
        {
            if (jogadorId <= 0) return false;

            var nivel = await _context.TorneioOrganizadores
                .Where(o => o.TorneioId == torneioId && o.JogadorId == jogadorId)
                .Select(o => o.NivelAcesso)
                .FirstOrDefaultAsync();

            // ⚠️ MUDOU EM 18/08/2026: era `PodeOlharTudo`, e por isso o administrador nomeado e
            // o assistente liam o caixa de QUALQUER torneio do sistema. Agora é `PodeVerDinheiro`
            // — só o raiz. Quem organiza continua entrando pelo NÍVEL DE ACESSO, que é a régua
            // de sempre: o caixa do torneio dele não passa por aqui.
            //
            // O que o admin nomeado perde junto: socorrer organizador em questão de dinheiro.
            // A porta da gestão continua aberta pra ele (PodeOlharAGestaoAsync) — o que some
            // são os valores dentro dela.
            var quem = await _context.Jogadores.FindAsync(jogadorId);

            return AcessoAoDinheiroDoTorneio.PodeVer(nivel, PoderesNoSistema.PodeVerDinheiro(quem));
        }

        // "Consegue ABRIR a gestão deste torneio?" — separada de EhOrganizadorAsync de
        // propósito, porque aquela é a autoridade de EDITAR e é consultada por todos os POSTs.
        //
        // ⚠️ Somar o assistente lá teria dado a ele o poder de mexer em qualquer torneio do
        // sistema. Aqui ele só ganha a porta: a tela abre em modo leitura (formulários
        // desligados) e o servidor continua recusando toda gravação.
        private async Task<bool> PodeOlharAGestaoAsync(int torneioId, int jogadorId)
        {
            if (await EhOrganizadorAsync(torneioId, jogadorId)) return true;

            var quem = await _context.Jogadores.FindAsync(jogadorId);
            return PoderesNoSistema.PodeOlharTudo(quem);
        }

        private int? ObterJogadorIdLogado()
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return claim != null ? int.Parse(claim) : (int?)null;
        }

        // TELA INICIAL DA ABA "TORNEIO": lista tudo, separado por status
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var torneios = await _context.Torneios.ToListAsync();

            // Torneio OCULTO e torneio AINDA NÃO APROVADO somem da listagem pública — os dois
            // continuam visíveis aqui pra quem organiza (pra não "perder" o próprio torneio de
            // vista) e pro admin. A regra de vitrine mora em Services/PermissaoDeOrganizador.
            var jogadorId = ObterJogadorIdLogado();
            var meusTorneioIds = jogadorId.HasValue
                ? (await _context.TorneioOrganizadores.Where(o => o.JogadorId == jogadorId.Value).Select(o => o.TorneioId).ToListAsync()).ToHashSet()
                : new HashSet<int>();

            // ── QUEM VÊ O TORNEIO FECHADO (20/09/2026) ────────────────────────────────────
            // Restrito e torneio de um time só saem da vitrine (PermissaoDeOrganizador.SeAnuncia).
            // Estes dois são os escapes que impedem o estrago:
            //
            // · A CAMISA: quem é do time continua vendo o torneio DO time dele na lista. Sumir
            //   pra ele tiraria da vitrine justamente quem PODE jogar — é a mesma régua do
            //   aviso de torneio novo, um dia antes.
            // · JÁ INSCRITO: e este NÃO EXISTIA — `meusTorneioIds` só olha quem ORGANIZA. Sem
            //   ele, quem já se inscreveu (e pagou) via o próprio torneio sumir da lista, que é
            //   exatamente o que o escape 3 do VisibilidadeDoTorneio existe pra não deixar
            //   acontecer na página.
            var meuTimeId = jogadorId.HasValue
                ? (await _context.Jogadores.Where(j => j.Id == jogadorId.Value).Select(j => j.TimeId).FirstOrDefaultAsync())
                : null;

            var estouInscritoEm = jogadorId.HasValue
                ? (await _context.Duplas
                        .Where(d => d.Jogador1Id == jogadorId.Value || d.Jogador2Id == jogadorId.Value)
                        .Select(d => d.Categoria.TorneioId)
                        .Concat(_context.InscricoesAmericanas
                            .Where(i => i.JogadorId == jogadorId.Value)
                            .Select(i => i.Categoria.TorneioId))
                        .ToListAsync()).ToHashSet()
                : new HashSet<int>();

            // Admin do Padelizou vê os ocultos também: se ele manda em qualquer torneio, não
            // faz sentido ter que adivinhar o link de um que não aparece na lista.
            bool souAdmin = User.FindFirstValue("IsAdmin") == "true";
            torneios = torneios
                .Where(t => (PermissaoDeOrganizador.ApareceNaVitrine(t)
                             && PermissaoDeOrganizador.ApareceParaQuemTemCamisa(t, meuTimeId))
                            || souAdmin
                            || meusTorneioIds.Contains(t.Id)
                            || estouInscritoEm.Contains(t.Id))
                .ToList();

            // Cancelado some da lista pela MESMA porta do oculto: quem organiza continua vendo
            // (é dele o torneio, e é lá que ele vê quem tem que ser reembolsado), o resto não.
            torneios = torneios
                .Where(t => !CancelamentoDoTorneio.EstaCancelado(t.Status)
                            || souAdmin || meusTorneioIds.Contains(t.Id))
                .ToList();

            // A ORDEM É POR DATA, e ela troca de sentido conforme a seção: o que ainda vai
            // acontecer se lê do mais próximo pro mais distante ("é esse fim de semana?"), e o
            // que já passou se lê do mais recente pro mais antigo. Torneio SEM data marcada cai
            // pro fim dos dois — no decrescente que existia antes, o nulo encabeçava a lista.
            static List<Torneio> DoMaisProximo(IEnumerable<Torneio> lista) =>
                lista.OrderBy(t => t.DataInicio == null).ThenBy(t => t.DataInicio).ToList();
            static List<Torneio> DoMaisRecente(IEnumerable<Torneio> lista) =>
                lista.OrderBy(t => t.DataInicio == null).ThenByDescending(t => t.DataInicio).ToList();

            // ── "Em breve": torneio que ainda NÃO abriu inscrição ──────────────────────
            // Ele não é "aberto" (ninguém consegue entrar) nem "em andamento" (não começou
            // nada), e sem seção própria caía no meio dos que já estão rolando — anunciando
            // como acontecendo um torneio que o organizador ainda está montando.
            //
            // ⚠️ Duas consultas de CONJUNTO, não uma por torneio: a lista já está inteira em
            // memória, e perguntar "tem inscrito?" card a card seria uma ida ao banco por
            // card numa página que qualquer visitante abre.
            var idsNaTela = torneios.Select(t => t.Id).ToList();

            var comInscrito = (await _context.Duplas
                    .Where(d => idsNaTela.Contains(d.Categoria.TorneioId) && d.NomeTime == null)
                    .Select(d => d.Categoria.TorneioId)
                    .Distinct()
                    .ToListAsync())
                .Concat(await _context.InscricoesAmericanas
                    .Where(i => idsNaTela.Contains(i.Categoria.TorneioId))
                    .Select(i => i.Categoria.TorneioId)
                    .Distinct()
                    .ToListAsync())
                .ToHashSet();

            var comPartida = (await _context.Partidas
                    .Where(p => p.TorneioId != null && idsNaTela.Contains(p.TorneioId.Value))
                    .Select(p => p.TorneioId!.Value)
                    .Distinct()
                    .ToListAsync())
                .ToHashSet();

            bool AindaVaiAbrir(Torneio t) =>
                PortaDaInscricao.NuncaAbriu(t, comInscrito.Contains(t.Id), comPartida.Contains(t.Id));

            ViewBag.Abertos = DoMaisProximo(torneios.Where(t => t.Status == "Inscrições Abertas"));
            ViewBag.EmBreve = DoMaisProximo(torneios.Where(AindaVaiAbrir));
            ViewBag.EmAndamento = DoMaisProximo(torneios
                .Where(t => t.Status != "Inscrições Abertas" && t.Status != "Finalizado"
                            && !CancelamentoDoTorneio.EstaCancelado(t.Status)
                            && !AindaVaiAbrir(t)));
            ViewBag.Finalizados = DoMaisRecente(torneios.Where(t => t.Status == "Finalizado"));
            // Bloco próprio: cancelado no meio de "em andamento" faria o organizador achar que
            // o torneio ainda está de pé.
            ViewBag.Cancelados = DoMaisRecente(torneios.Where(t => CancelamentoDoTorneio.EstaCancelado(t.Status)));

            // O convite pra pedir a liberação do torneio Oficial mora AQUI, e não só na tela
            // de criação: esta é a página que a pessoa abre pra ver torneio dos outros, e é
            // olhando ela que dá vontade de fazer o próprio. Na criação o convite chega tarde
            // — ela já entrou querendo criar.
            var euMesmo = jogadorId.HasValue ? await _context.Jogadores.FindAsync(jogadorId.Value) : null;
            ViewBag.EstadoDoPedido = PermissaoDeOrganizador.EstadoDe(euMesmo);
            ViewBag.EstouLogado = euMesmo != null;

            // As cidades que têm torneio, pro bloco de links no rodapé da listagem. Não é
            // enfeite: é por esses links que o buscador (e o visitante) chega às páginas de
            // cidade. Página que ninguém aponta é página que ninguém acha.
            ViewBag.CidadesComTorneio = await TorneiosPorCidade.ListarAsync(_context);

            return View();
        }

        // "Torneios de padel em Porto Alegre" — a página que responde à busca que as pessoas
        // realmente fazem. Ver Services/TorneiosPorCidade pro desenho e pro porquê.
        //
        // A rota é escrita por extenso, e não /Torneios/Cidade/porto-alegre, porque o endereço
        // é a primeira coisa que o buscador e a pessoa leem sobre a página — e este responde a
        // pergunta antes mesmo de abrir.
        [HttpGet("/torneios-de-padel-em-{slug}")]
        public async Task<IActionResult> Cidade(string slug)
        {
            var pagina = await TorneiosPorCidade.AbrirAsync(_context, slug);

            // 404 quando a cidade não tem torneio, de propósito: responder 200 com uma tela
            // vazia ensina o buscador a indexar endereço que não leva a nada, e some com a
            // confiança nas páginas que TÊM conteúdo.
            if (pagina == null) return NotFound();

            ViewBag.Lugar = pagina.Value.Lugar;
            return View(pagina.Value.Torneios);
        }

        // Exemplo de como deve ficar o seu método Details
        [HttpGet]
        // `clubeFiltroId`, `quadraFiltro` e `faseFiltro`: a sequência de jogos por clube, quadra
        // e fase (Services/FiltroDeJogos). Chegam do formulário da aba Jogos; vazio = sem recorte.
        public async Task<IActionResult> Details(int id, int? timeFiltroId, int[]? categoriaFiltroIds, bool soMeusJogos = false,
            int? clubeFiltroId = null, string? quadraFiltro = null, string? faseFiltro = null,
            // ⚠️ NOME PRÓPRIO, e não o `faseFiltro` acima: aquele recorta a LISTA DE JOGOS, este
            // recorta o ranking dos palpiteiros (12/09/2026). Juntar os dois faria filtrar os
            // jogos mexer na tabela de outra aba.
            string? fasePalpiteiros = null)
        {
            var torneio = await _context.Torneios
                .Include(t => t.Categorias)
                    .ThenInclude(c => c.Duplas)
                        .ThenInclude(d => d.Jogador1)
                            .ThenInclude(j => j.Time)
                .Include(t => t.Categorias)
                    .ThenInclude(c => c.Duplas)
                        // `Jogador2!`: dupla sem parceiro é caso normal; o EF só lê a expressão.
                        .ThenInclude(d => d.Jogador2!)
                            .ThenInclude(j => j.Time)
                // O escudo da dupla-TIME (categoria de times) vem do vínculo dela mesma.
                .Include(t => t.Categorias)
                    .ThenInclude(c => c.Duplas)
                        .ThenInclude(d => d.Time)
                // NOVOS INCLUDES: Puxando os Grupos que o algoritmo sorteou!
                .Include(t => t.Categorias)
                    .ThenInclude(c => c.GruposTorneio)
                        .ThenInclude(g => g.Duplas)
                // Numa consulta só, cada dupla vinha repetida uma vez por linha dos grupos.
                .AsSplitQuery()
                .FirstOrDefaultAsync(t => t.Id == id);

            if (torneio == null) return NotFound();

            // ── A PORTA DO TORNEIO OCULTO ──────────────────────────────────────────────
            // Não é "some da lista": o torneio que ainda não foi divulgado não abre nem com o
            // link na mão. Os escapes (organizador, admin, inscrito) e o porquê do 404 estão
            // em Services/VisibilidadeDoTorneio.
            //
            // ⚠️ Fica AQUI, logo na entrada, e não junto do `PodeGerenciar` lá embaixo: a
            // página monta classificação, chaves, histórico e palpite antes daquele ponto, e
            // recusar depois seria pagar a página inteira pra jogá-la fora.
            if (!await VisibilidadeDoTorneio.PodeAbrirAsync(_context, torneio, ObterJogadorIdLogado()))
                return NotFound();

            // O clube e a cidade dele alimentam a descrição que o Google mostra e a ficha de
            // evento (Services/DadosEstruturados) — é o "em Arena Beira Rio, Porto Alegre" que
            // faz este torneio responder a "torneio de padel em <cidade>".
            //
            // ⚠️ Consulta à PARTE, e não `.Include(t => t.Clube)`: Clube é navegação
            // OBRIGATÓRIA, e Include de navegação obrigatória vira INNER JOIN — um torneio
            // cujo clube faltasse sumiria da consulta e a página inteira viraria 404. Foi
            // exatamente o que os 8 testes pegaram na primeira tentativa. Aqui a falta do
            // clube custa no máximo o nome do local na descrição.
            ViewBag.ClubeDoTorneio = await _context.Clubes
                .AsNoTracking()
                .Include(c => c.Cidade)
                .FirstOrDefaultAsync(c => c.Id == torneio.ClubeId);

            // O time que tranca a inscrição, pro aviso aparecer ANTES do formulário. Sem o
            // nome, a pessoa de fora preenche CPF, nome e parceiro pra só então descobrir que
            // não podia entrar — e a recusa em cima do botão é a pior hora de descobrir.
            //
            // ⚠️ Consulta à parte, e não `.Include(t => t.TimeExclusivo)`, pela MESMA razão
            // escrita acima pro clube: a página do torneio é carregada de vários pontos, e um
            // Include esquecido num deles não quebra nada — só apaga o aviso, calado. Aqui a
            // falta custa no máximo o nome do time no aviso, nunca a página.
            ViewBag.TimeExclusivoDoTorneio = torneio.TimeExclusivoId == null ? null
                : await _context.Times.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == torneio.TimeExclusivoId);

            // O torneio em mais de um clube. Vai por ViewData, e não por ViewBag, porque quem
            // consome são as PARCIAIS COMPARTILHADAS de jogo — ver Services/LugarDoJogo.
            ViewData[LugarDoJogo.ChaveNaTela] = await Robo.SedesAsync(torneio.Id);

            // MOTOR MATEMÁTICO DE CLASSIFICAÇÃO
            // 1. Puxa todas as partidas já finalizadas deste torneio
            var partidasFinalizadas = await _context.Partidas
                .Where(p => p.TorneioId == id && p.Status == "Finalizada")
                .ToListAsync();

            // A votação do MVP fica aberta por 24h depois do ÚLTIMO JOGO (ver Services/MvpDoTorneio).
            //
            // ⚠️ Calculado AQUI e não na view: a view não tem as partidas em mãos — o Include
            // do torneio traz categorias, duplas e grupos, e `Categoria.Partidas` chegaria
            // VAZIA. O botão simplesmente não apareceria, sem erro nenhum, em todo torneio do
            // sistema. Aqui a lista já está carregada e a conta sai de graça.
            var ultimoJogoDoTorneio = MvpDoTorneio.UltimoJogo(partidasFinalizadas
                .Where(p => p.VencedorId != null)
                .Select(p => p.HorarioFimReal ?? p.HorarioInicioReal ?? p.HorarioPrevisto));

            ViewBag.TemVotacaoDeMvp = MvpDoTorneio.TemVotacao(
                torneio.UsaVotacaoDeMvp,
                torneio.Status,
                ultimoJogoDoTorneio,
                DateTime.Now,
                torneio.Formato);

            // A ENQUETE do clube segue o mesmo corte de FORMATO do MVP (nada no Americano),
            // mas ignora o INTERRUPTOR: torneio normal com a eleição desligada continua
            // avaliando, e é aí que este link é a única porta pra tela.
            ViewBag.TemEnqueteDoTorneio = EnqueteDoTorneio.Aberta(
                torneio.Status, ultimoJogoDoTorneio, DateTime.Now, torneio.Formato);

            // O RANKING DE PALPITEIROS: a aba e o botão. Duas perguntas, nesta ordem — e é a
            // ordem que segura o custo desta página, a mais visitada do site.
            //
            // 1) A BARATA: existe QUALQUER palpite neste torneio? Um `Any` que não monta nada.
            // 2) Só então a conta inteira, e é o RANKING PRONTO quem decide se a aba aparece.
            //
            // ⚠️ ATÉ 10/09/2026 A PERGUNTA ERA OUTRA: "existe palpite em jogo já TERMINADO?".
            // 🗣️ Felipe, com o 2ª Etapa ER PADEL TOUR no ar e 41 jogos já votados: *"acho que o
            // ranking do palpitometro ja tem que aparecer"*. Na véspera do torneio — justamente
            // quando todo mundo palpita — a aba não existia, porque nenhum jogo tinha terminado.
            //
            // ⚠️ E a troca MATA o falso-positivo que morava aqui: num torneio em que os únicos
            // palpites vieram dos quatro jogadores das PRÓPRIAS partidas (que ficam fora da
            // conta), o botão aparecia e a página respondia 404. Agora as duas telas obedecem
            // ao mesmo `TemRanking`.
            ViewBag.TemRankingDePalpiteiros = false;
            // ⚠️ A PREFERÊNCIA DE QUEM OLHA ENTRA AQUI, ANTES DA CONTA (14/09/2026). Decisão do
            // Felipe: desligar o palpitômetro no perfil some com TUDO, a aba de palpiteiros
            // junto. Antes do `Any` de propósito — quem desligou não paga consulta nenhuma pra
            // não ver aba nenhuma, que é a mesma economia que a `PortaDosDesafios` faz no
            // HubDoRanking.
            if ((await PreferenciaDoPalpitometro.DeAsync(_context, ObterJogadorIdLogado())).VerPalpitometro
                && await RankingDePalpiteiros.PalpitesDoTorneio(_context, id).AnyAsync())
            {
                var palpiteirosDoTorneio = await RankingDePalpiteiros.DoTorneioAsync(
                    _context, id, ObterJogadorIdLogado(), fasePalpiteiros);
                ViewBag.RankingDePalpiteiros = palpiteirosDoTorneio;
                ViewBag.PalpitesDeCadaUmVisiveis = await PalpitesDeCadaUmVisiveisAsync(torneio);
                ViewBag.TemRankingDePalpiteiros = palpiteirosDoTorneio?.TemRanking == true;
            }

            // 2. Roda a contabilidade grupo por grupo
            //
            // ⚠️ SÓ JOGO DE GRUPO ENTRA AQUI, e o filtro é neste ponto e não na consulta de
            // cima: a mesma `partidasFinalizadas` alimenta o MVP, que quer TODOS os jogos do
            // torneio (a votação conta 24h a partir do último, mata-mata incluído).
            //
            // 🗣️ Felipe, 13/09/2026, na virada do primeiro dia do 2ª Etapa ER PADEL TOUR: um
            // grupo de DUAS duplas (um jogo só) mostrando "J=2, 1V, 1D, +3" na 4ª Masculina, e
            // com isso a 2ª do grupo aparecendo em 1º. Sem filtro de fase, cada vitória de
            // mata-mata entrava na linha do grupo — em J, em V, no saldo, e portanto na ORDEM,
            // que é ordenada por esses mesmos números. A chave nunca leu isso (o robô recalcula
            // a classificação a partir das partidas de grupo), então o estrago era só na tela —
            // a mais visitada do site, e a que o jogador usa pra saber se passou.
            var partidasDeGrupo = partidasFinalizadas
                .Where(p => FasesTorneio.EhFaseDeGrupos(p.Fase))
                .ToList();

            foreach (var categoria in torneio.Categorias)
            {
                foreach (var grupo in categoria.GruposTorneio)
                {
                    foreach (var dupla in grupo.Duplas)
                    {
                        // Pega só os jogos DE GRUPO onde esta dupla participou
                        var meusJogos = partidasDeGrupo
                            .Where(p => p.Dupla1Id == dupla.Id || p.Dupla2Id == dupla.Id)
                            .ToList();

                        dupla.Jogos = meusJogos.Count;
                        dupla.Vitorias = meusJogos.Count(p => p.VencedorId == dupla.Id);
                        dupla.Derrotas = dupla.Jogos - dupla.Vitorias;

                        // Saldo de Games = (Games que eu fiz) - (Games que eu levei)
                        dupla.SaldoGames = meusJogos.Sum(p =>
                        {
                            var (games1, games2) = SetsDoJogo.GamesDoJogo(p);
                            return p.Dupla1Id == dupla.Id ? games1 - games2 : games2 - games1;
                        });
                    }

                    // Ordem de partida: vitórias e saldo. Com jogo de grupo terminado, a ordem OFICIAL
                    // (confronto direto, games a favor, ranking) entra mais abaixo, onde os jogos de
                    // grupo já estão carregados.
                    grupo.Duplas = grupo.Duplas
                        .OrderByDescending(d => d.Vitorias)
                        .ThenByDescending(d => d.SaldoGames)
                        .ToList();
                }
            }

            // "Cabe?" — enquanto as chaves não foram sorteadas ainda dá pra mudar quadras,
            // duração ou horário. Depois, remarcar significa avisar todo mundo de novo.
            // A previsão monta grupos + mata-mata, então só vale no formato padrão — os dois
            // Americanos têm a própria conta de rodadas.
            if (torneio.Status == "Chaves em Sorteio" && torneio.Formato == "Padrao")
            {
                var previsao = MontarPrevisaoDaGrade(torneio);

                // ⚠️ O FIM VEM DO ENCAIXE DE VERDADE (02/12/2026). 🗣️ Felipe: *"aqui tá mentindo,
                // o último jogo não termina esse horário"*. A conta de cima enfileira todos os
                // jogos nas quadras sem esperar fase nenhuma (o mata-mata colado nos grupos) e
                // ignora a janela das quadras; a Prévia por fase passa os jogos pelo MESMO
                // LevasDaGrade do sorteio. A contagem de jogos continua vindo de lá de cima.
                if (!torneio.SemHorarioPrevisto && previsao.TotalDeJogos > 0)
                {
                    var quadrasDaPrevia = await QuadrasDoPlanejamentoAsync(id);
                    var linhas = PreviaPorFase.Montar(torneio, quadrasDaPrevia.Count > 0
                            ? quadrasDaPrevia.Select(q => q.Nome).ToList()
                            : Enumerable.Range(1, Math.Max(1, torneio.QuantidadeQuadras)).Select(i => $"Quadra {i}").ToList(),
                        await SedesAsync(id));
                    if (linhas.Where(l => l.Ate != null).OrderBy(l => l.Ate).LastOrDefault() is { Ate: DateTime ultimoInicio } ultima)
                    {
                        previsao.FimPrevisto = ultimoInicio.AddMinutes(DuracaoDaPartida.Minutos(torneio, ultima.Fase));
                        previsao.Dias = PrevisaoDoTorneio.DiasOcupados(previsao.Inicio, ultimoInicio);
                        previsao.EstouraOPrazo = torneio.DataFim != null && ultimoInicio.Date > torneio.DataFim.Value.Date;
                    }
                    previsao.JogosQueNaoCabem = linhas.Sum(l => l.SemHorario);
                }
                ViewBag.PrevisaoGrade = previsao;
            }

            // Torneio "por fora" com inscrições fechadas: o botão de sortear dá lugar ao
            // caminho do pagamento enquanto a taxa não for quitada/negociada.
            ViewBag.TaxaExternoPendente = torneio.Status == "Chaves em Sorteio"
                && await TaxaExternoImpedeChavesAsync(torneio);

            // O fiado: o organizador sorteou com a taxa em aberto. O aviso CONTINUA na tela dele
            // depois de adiar, com a data — sumir faria a dívida desaparecer justamente pra quem
            // deve, e o único lugar que lembraria dela seria o financeiro do Padelizou.
            ViewBag.TaxaExternoDevendo = TaxaDoTorneioExterno.EstaDevendo(torneio);

            // SELOS HISTÓRICOS: títulos de cada jogador nas mesmas categorias (por Categoria.Nome),
            // considerando torneios anteriores a este. Só campeão — ver _SeloHistorico.cshtml.
            var nomesCategorias = torneio.Categorias.Select(c => c.Nome).Distinct().ToList();
            ViewBag.HistoricoJogadores = await _estatisticas.ObterTitulosPorCategoriaAsync(nomesCategorias, excluirTorneioId: id);

            if (torneio.Formato == "Americano")
            {
                var inscricoesAmericanas = await _context.InscricoesAmericanas
                    .Include(i => i.Jogador)
                    .Where(i => i.Categoria.TorneioId == id)
                    .ToListAsync();
                ViewBag.InscricoesAmericanas = inscricoesAmericanas;

                // As divisões em grupos que o organizador pode escolher no sorteio. Calculadas
                // aqui e não na view: a view não decide regra, e o Razor não deixa declarar
                // variável no meio de um bloco de código sem virar erro de compilação.
                //
                // Só faz sentido com UMA categoria — que é o caso normal do Americano. Com
                // várias, cada uma teria a sua divisão e a pergunta não caberia numa opção só;
                // aí o sorteio escolhe a que mais mistura em cada.
                var categoriasComGente = inscricoesAmericanas
                    .Where(i => !i.EmListaDeEspera)
                    .GroupBy(i => i.CategoriaId)
                    .ToList();

                if (categoriasComGente.Count == 1)
                {
                    int quantos = categoriasComGente[0].Count();
                    ViewBag.InscritosDoAmericano = quantos;
                    ViewBag.DivisoesDoAmericano = DivisaoDoAmericano.Possiveis(quantos);
                    ViewBag.PorQueNaoFechaOAmericano = DivisaoDoAmericano.Aceita(quantos)
                        ? null
                        : DivisaoDoAmericano.PorQueNaoFecha(quantos);
                }
            }

            // QUANTAS INSCRIÇÕES JÁ FORAM FEITAS — serve só pra avisar quem vai mexer no preço
            // na aba "Gerenciar Torneio". Cada inscrição guarda o que ELA custou, então mudar
            // o valor não reescreve nenhuma; o aviso existe pra isso não ser descoberto no
            // bolso (ver Services/AvisoDeMudancaDePreco).
            //
            // ⚠️ As DUAS tabelas: torneio de chave grava em `Dupla` e Americano em
            // `InscricaoAmericana`. Contar só uma daria "ninguém inscrito" num Americano
            // lotado, e o aviso sumiria justamente onde havia mais gente a prejudicar.
            ViewBag.InscricoesJaFeitas =
                await _context.Duplas.CountAsync(d => d.Categoria.TorneioId == id)
                + await _context.InscricoesAmericanas.CountAsync(i => i.Categoria.TorneioId == id);

            // Só quem está em TorneioOrganizadores deste torneio pode ver/usar a aba "Gerenciar Torneio"
            var jogadorLogadoId = ObterJogadorIdLogado();

            // Aba Inscritos: abre direto na categoria em que o usuário logado já está inscrito
            // neste torneio (se estiver); senão cai pra primeira categoria do torneio.
            int? categoriaDoUsuario = null;
            if (jogadorLogadoId.HasValue)
            {
                if (torneio.Formato == "Americano")
                {
                    categoriaDoUsuario = await _context.InscricoesAmericanas
                        .Where(i => i.Categoria.TorneioId == id && i.JogadorId == jogadorLogadoId.Value)
                        .Select(i => (int?)i.CategoriaId)
                        .FirstOrDefaultAsync();
                }
                else
                {
                    categoriaDoUsuario = await _context.Duplas
                        .Where(d => d.Categoria.TorneioId == id && (d.Jogador1Id == jogadorLogadoId.Value || d.Jogador2Id == jogadorLogadoId.Value))
                        .Select(d => (int?)d.CategoriaId)
                        .FirstOrDefaultAsync();
                }
            }
            // ⚠️ O FALLBACK É "TODOS", NÃO "A PRIMEIRA CATEGORIA" (Felipe, 04/09/2026).
            //
            // A primeira da lista não responde pergunta nenhuma — ela é só a primeira. No ER
            // PADEL TOUR isso abria a aba na 3ª Masculina, com 2 duplas de 49; quem chega na
            // página conclui que o torneio está vazio.
            //
            // Quem ESTÁ inscrito continua abrindo na própria categoria: essa pessoa abriu a
            // página pra ver a categoria dela, e "Todos" seria um passo a mais pra ela.
            ViewBag.CategoriaSelecionadaId = categoriaDoUsuario ?? InscritosDeTodasAsCategorias.Todos;

            // "Eu estou NESTE torneio?" — a mesma consulta que escolheu a categoria acima, de
            // propósito: com duas, a tela poderia abrir na categoria de alguém que ela não
            // considera inscrito.
            //
            // ⚠️ Conta quem está na LISTA DE ESPERA e quem está com pagamento pendente. Em
            // outros lugares do sistema "quem espera não está inscrito" (não ocupa vaga, não
            // entra no sorteio), mas aqui a pergunta é outra — quem está na fila é justamente
            // quem mais precisa do grupo, porque é lá que a vaga que abre é anunciada.
            bool estouNoTorneio = categoriaDoUsuario != null;

            // Pro botão "sou eu" da inscrição e pro aviso de estar inscrevendo outra pessoa.
            // O único CPF que vai pra tela é o de quem está logado — o dele mesmo.
            if (jogadorLogadoId.HasValue)
            {
                var eu = await _context.Jogadores
                    .Where(j => j.Id == jogadorLogadoId.Value)
                    .Select(j => new { j.Id, j.Cpf, j.Nome, j.LadoQuadra })
                    .FirstOrDefaultAsync();
                ViewBag.MeuJogadorId = eu?.Id;
                ViewBag.MeuCpf = eu?.Cpf;
                ViewBag.MeuNome = eu?.Nome;
                // Pré-seleciona o "de que lado você joga?" da inscrição sem parceiro com o que
                // já está no cadastro — no caso comum a pessoa não precisa mexer em nada.
                ViewBag.MeuLadoQuadra = eu?.LadoQuadra;

                // QUANTOS ME CHAMARAM, por inscrição minha (Felipe, 17/08/2026).
                //
                // ⚠️ Sem isto, a tela de aceitar/recusar só era alcançável PELO AVISO — quem
                // apagasse a notificação perdia o caminho, e a própria inscrição não dizia
                // que havia gente esperando resposta. Aviso é lembrete, não deve ser a única
                // porta: o que existe no sistema precisa estar visível de dentro dele.
                ViewBag.ChamadosPorInscricao = await _context.ChamadosDoMural
                    .Where(c => c.Dupla.Jogador1Id == jogadorLogadoId.Value
                                && c.Dupla.Categoria.TorneioId == id
                                && c.Dupla.Jogador2Id == null)
                    .GroupBy(c => c.DuplaId)
                    .Select(g => new { DuplaId = g.Key, Quantos = g.Count() })
                    .ToDictionaryAsync(x => x.DuplaId, x => x.Quantos);

                // AS INSCRIÇÕES QUE EU CHAMEI, pra a tela oferecer "tirar pedido" (21/08/2026).
                //
                // ⚠️ SEM o filtro `Jogador2Id == null` que a consulta de cima usa — e isso é
                // deliberado: é justamente o que permite tirar o pedido de uma inscrição que
                // fechou por outro caminho. Com o filtro, aquela linha viraria zumbi, invisível
                // pros dois lados.
                // "VOCÊ FOI INSCRITO POR FULANO — ESTÁ CERTO?" (16/09/2026), por inscrição minha.
                //
                // ⚠️ Mesmo motivo da contagem acima, e a mesma frase vale: aviso é lembrete, não
                // pode ser a única porta. Push alcança 5 aparelhos em 154 — quem apagou a
                // notificação sem ler precisa achar a saída aqui, de dentro do sistema.
                //
                // Só o que ainda é PERGUNTA: minhas e sem resposta. O nome sai curto porque é
                // faixa de card, e "Marcelo Carvalho Prestes" quebraria a linha no celular.
                //
                // ⚠️ DUAS CONSULTAS SIMPLES, e não uma com subconsulta pelo nome: `InscritoPorId`
                // é coluna solta, sem FK (ver Models/InscritoPorOutro), então o nome viria de um
                // JOIN escrito à mão — e consulta esperta na página mais pesada do site é como
                // se descobre, em produção, o que o InMemory dos testes não traduz.
                var perguntasAbertas = await InscricaoDeOutraPessoa
                    .PerguntasAbertasNoTorneio(_context, jogadorLogadoId.Value, id)
                    .Select(p => new { p.DuplaId, p.InscritoPorId })
                    .ToListAsync();

                var autores = perguntasAbertas.Select(p => p.InscritoPorId).Distinct().ToList();
                var nomesDosAutores = autores.Count == 0
                    ? new Dictionary<int, string>()
                    : await _context.Jogadores
                        .Where(j => autores.Contains(j.Id))
                        .ToDictionaryAsync(j => j.Id, j => j.Nome);

                ViewBag.PerguntasDeInscricao = perguntasAbertas.ToDictionary(
                    p => p.DuplaId,
                    p => NomeBonito.Curto(nomesDosAutores.TryGetValue(p.InscritoPorId, out var nome) ? nome : ""));

                ViewBag.ChamadosQueEuFiz = (await _context.ChamadosDoMural
                    .Where(c => c.CandidatoId == jogadorLogadoId.Value && c.Dupla.Categoria.TorneioId == id)
                    .Select(c => c.DuplaId)
                    .ToListAsync()).ToHashSet();

                // EM QUE CATEGORIAS DESTE TORNEIO EU JÁ ESTOU — a régua de "não dá pra se
                // candidatar duas vezes na mesma categoria" (Services/MuralDeParceiros).
                //
                // ⚠️ ZERO QUERY NOVA: a consulta lá em cima já traz Categorias → Duplas →
                // Jogador1/Jogador2 pra desenhar a grade. Perguntar isso ao banco rodaria mais
                // uma consulta em toda abertura da página mais pesada do site, e seria tradução
                // nova pro Postgres que o teste InMemory não prova.
                ViewBag.MinhasInscricoesNoTorneio = torneio.Categorias
                    .SelectMany(c => InscricaoRepetida.DasDuplasCarregadas(c.Duplas, new[] { jogadorLogadoId.Value }))
                    .ToList();

                // QUEM JÁ ENTROU EM QUADRA — a janela de fechar dupla (Services/JanelaDoParceiro)
                // deixou de ser "Inscrições Abertas" em 09/09/2026 e vai até a bola rolar pra
                // AQUELA dupla. O Razor não consulta banco, então o fato chega pronto: uma
                // consulta pro torneio inteiro, e não uma por card do mural.
                //
                // ⚠️ Achata em MEMÓRIA depois de trazer duas colunas. `SelectMany` sobre um array
                // novo (`new[] { p.Dupla1Id, p.Dupla2Id }`) é o tipo de projeção que o InMemory
                // dos testes aceita e o Postgres pode recusar — o defeito de 19/08/2026 de novo.
                var duplasQueJaJogaram = await _context.Partidas
                    .Where(p => p.TorneioId == id
                             && (p.Status == "Finalizada" || p.HorarioInicioReal != null))
                    .Select(p => new { p.Dupla1Id, p.Dupla2Id })
                    .ToListAsync();

                ViewBag.DuplasQueJaJogaram = duplasQueJaJogaram
                    .SelectMany(p => new[] { p.Dupla1Id, p.Dupla2Id })
                    .ToHashSet();
            }

            // Valor final anunciado: quem se inscreve precisa ver na tela o mesmo que será
            // cobrado no checkout, e não descobrir a taxa só depois de clicar.
            var recebedorTorneio = await _pagamentos.ObterRecebedorTorneioAsync(id);
            // Preço por pessoa: quem vê a tela quer saber quanto sai do bolso dele.
            var exibicao = torneio.CobraPeloSite
                ? _pagamentos.CalcularExibicao(torneio.PrecoInscricao, "Torneio", recebedorTorneio,
                    torneio.ModoComissao, CobrancaDoTorneio.PercentualExibicao(torneio, _taxas))
                : null;
            ViewBag.PrecoTotal = exibicao?.Total;
            // A 2ª categoria com a MESMA conta do topo — senão o cabeçalho mostraria um preço com a
            // taxa do site e o da segunda sem (Services/PrecoDaInscricao.FraseDaSegunda).
            ViewBag.PrecoSegundaTotal = torneio.CobraPeloSite && torneio.PrecoSegundaInscricao is decimal segundoPreco && segundoPreco > 0
                ? _pagamentos.CalcularExibicao(segundoPreco, "Torneio", recebedorTorneio,
                    torneio.ModoComissao, CobrancaDoTorneio.PercentualExibicao(torneio, _taxas))?.Total
                : null;
            ViewBag.TaxaServico = exibicao?.Taxa;

            // PRA QUEM MANDAR O COMPROVANTE. A tela do "por fora" pedia o comprovante e não
            // dava caminho nenhum — quem já tinha o WhatsApp do organizador resolvia por fora,
            // e quem não tinha ficava com a inscrição pendurada. Ver Services/PixDoOrganizador.
            if (PixDoOrganizador.Aparece(torneio))
            {
                // O card recolhe pra quem já acertou com o organizador (Emerson, 10/09/2026:
                // "se o cara já pagou, daria pra tirar info do pagamento, ocupa muito
                // espaço"). UMA consulta a mais, e só no "por fora" com alguém logado — o `if`
                // acima já é a condição estrutural de o bloco existir na tela.
                var minhasInscricoes = jogadorLogadoId.HasValue
                    ? await PixDoOrganizador.MinhasInscricoesAsync(_context, torneio, jogadorLogadoId.Value)
                    : default;

                ViewBag.JaPagueiNesteTorneio = minhasInscricoes.JaPagueiTudo;

                // Depois das chaves publicadas o card só existe pra quem ainda deve — inclusive
                // pra quem acabou de ser promovido da lista de espera no dia do jogo.
                ViewBag.DevoAlgumaNesteTorneio = minhasInscricoes.DevoAlguma;

                // ⚠️ O CONTATO SÓ É BUSCADO SE O CARD VAI MESMO SER DESENHADO, e o portão é o
                // MESMO que a view usa. Com o controller no `Aparece` e a view no
                // `ApareceParaMim`, o dia do jogo — quando mais gente abre esta página, que é a
                // mais pesada do site — pagava uma consulta por abertura pra alimentar um card
                // que ninguém vê. Visitante deslogado depois de publicado não faz consulta
                // nenhuma: `default` acima já diz que ele não deve nada.
                if (PixDoOrganizador.ApareceParaMim(torneio, minhasInscricoes.DevoAlguma))
                    ViewBag.QuemRecebeOPix = await PixDoOrganizador.QuemRecebeOComprovanteAsync(_context, id);
            }

            // Este torneio consegue cobrar pelo site AGORA? (forma online + conta de
            // recebimento de pé). É o que decide se a inscrição pergunta "pagar agora ou
            // depois" — ver Services/QuandoPagarInscricao.
            ViewBag.TorneioPodeCobrar = _pagamentos.PodeCobrar(torneio, recebedorTorneio);

            // ── "Pagar agora": a MINHA inscrição que ainda não foi paga ──────────────────
            // Só existe em torneio que cobra pelo site e que NÃO exige pagamento na inscrição
            // (nos que exigem, a inscrição já nasce paga). Antes disso, quem entrava nesse
            // arranjo não tinha como pagar pelo app em lugar nenhum.
            // Torneio cancelado não cobra ninguém: devolvido o dinheiro, a faixa voltaria a pedir.
            if (jogadorLogadoId.HasValue && torneio.CanceladoEm == null && _pagamentos.PodeCobrar(torneio, recebedorTorneio))
            {
                // ⚠️ O `!d.Pago` SAIU DO FILTRO em 06/10/2026: desde que a inscrição pode ser
                // paga em partes, "pago" não é mais sinônimo de "não deve nada". A inscrição
                // do Lucas é o caso — ele pagou sozinho, puxou o parceiro, e ela ficou marcada
                // como paga devendo metade. Quem decide quem aparece é o DINHEIRO, logo abaixo.
                var minhasDuplas = await _context.Duplas
                    .Include(d => d.Categoria)
                    .Include(d => d.Jogador1)
                    .Include(d => d.Jogador2)
                    .Where(d => d.Categoria.TorneioId == id && d.NomeTime == null
                             && (d.Jogador1Id == jogadorLogadoId.Value || d.Jogador2Id == jogadorLogadoId.Value))
                    .ToListAsync();

                var idsDasMinhas = minhasDuplas.Select(d => d.Id).ToList();
                var jaPagoPorDupla = (await CobrancaDaDupla.ConfirmadosDe(_context, idsDasMinhas).ToListAsync())
                    .GroupBy(p => p.ReferenciaId!.Value)
                    .ToDictionary(g => g.Key, QuitacaoDaInscricao.JaPago);
                // Onde a inscrição só vale paga, dinheiro devolvido é inscrição encerrada (a dupla só
                // segue na chave até quem organiza decidir): não se cobra de novo.
                var estornadas = torneio.PagamentoObrigatorioNaInscricao
                    ? await CobrancaDaDupla.EstornadasDe(_context, idsDasMinhas).ToListAsync()
                    : new List<int>();

                // ⚠️ O VALOR É O GRAVADO NA INSCRIÇÃO, NUNCA RECALCULADO — é o mesmo número que
                // o checkout vai cobrar (PagamentoInscricaoService.ValorJaCombinadoAsync). Até
                // 29/09/2026 esta faixa recalculava por `Torneio.ValorCobrado` (preço × 2 fixo)
                // e mostrava R$ 250 pra quem ia pagar R$ 125 sozinho, ou pra quem tinha desconto
                // de 2ª categoria. É a armadilha que Services/PrecoDaInscricao já avisava em
                // letras maiúsculas; esta tela tinha ficado de fora da varredura de 08/08.
                var naoPagas = new List<InscricaoNaoPagaVM>();
                foreach (var d in minhasDuplas.OrderBy(d => d.Categoria.Nome))
                {
                    var devido = PrecoDaInscricao.DaDupla(torneio, d);
                    var jaPago = jaPagoPorDupla.GetValueOrDefault(d.Id);
                    var falta = QuitacaoDaInscricao.Falta(devido, jaPago);

                    if (falta <= 0m || (jaPago <= 0m && estornadas.Contains(d.Id))) continue;

                    // Marcada na mão pelo organizador, sem dinheiro no gateway: a palavra dele
                    // vale, e cobrar de novo quem já acertou por fora seria o pior dos erros.
                    if (d.Pago && jaPago <= 0m) continue;

                    // ⚠️ "Eu repito no torneio?" é perguntado IGNORANDO esta inscrição — senão
                    // ela me colocaria "já no torneio" por causa de mim mesmo, e a minha parte
                    // sairia com o desconto de 2ª categoria na PRIMEIRA. É a mesma ordem que a
                    // inscrição usa pra gravar o valor (ver DuplasController).
                    var euRepito = await QuemJaEstaNoTorneio.EstaAsync(
                        _context, id, jogadorLogadoId.Value, new[] { d.Id });

                    naoPagas.Add(new InscricaoNaoPagaVM(
                        d.Id, null, d.Categoria.Nome, d.NomeCurto, devido,
                        ContaDaInscricao.Frase(
                            torneio,
                            pessoas: d.Jogador2Id != null ? 2 : 1,
                            impedimentos: (d.ImpedimentoSextaNoite ? 1 : 0)
                                        + (d.ImpedimentoSabadoManha ? 1 : 0)
                                        + (d.ImpedimentoSabadoTarde ? 1 : 0),
                            valorGravado: devido),
                        JaPago: jaPago,
                        Falta: falta,
                        PodeEscolherMinhaParte: QuitacaoDaInscricao.DaPraEscolher(
                            torneio, inscricaoDeDupla: d.Jogador2Id != null, euRepito, falta),
                        MinhaParte: QuitacaoDaInscricao.ValorDaEscolha(
                            torneio, QuitacaoDaInscricao.MinhaParte, euRepito, falta)));
                }

                // O Americano inscreve pessoa a pessoa, em outra tabela — e quem joga os dois
                // formatos no mesmo torneio deve os dois.
                var minhasAmericanas = await _context.InscricoesAmericanas
                    .Include(i => i.Categoria)
                    .Include(i => i.Jogador)
                    .Where(i => i.Categoria.TorneioId == id && !i.Pago
                             && i.JogadorId == jogadorLogadoId.Value)
                    .ToListAsync();

                // O Americano é de UMA pessoa: não há parte a dividir, e o que falta é tudo.
                naoPagas.AddRange(minhasAmericanas
                    .OrderBy(i => i.Categoria.Nome)
                    .Select(i => new InscricaoNaoPagaVM(
                        null, i.Id, i.Categoria.Nome,
                        NomeBonito.Curto(i.Jogador.Nome),
                        PrecoDaInscricao.DaInscricaoAmericana(torneio, i),
                        ContaDaInscricao.Frase(
                            torneio, pessoas: 1, impedimentos: 0,
                            valorGravado: PrecoDaInscricao.DaInscricaoAmericana(torneio, i)),
                        Falta: PrecoDaInscricao.DaInscricaoAmericana(torneio, i))));

                ViewBag.MinhasInscricoesNaoPagas = naoPagas;
            }

            // O MURAL: o que quem jogou escreveu e está publicado. Só faz sentido em torneio
            // que acabou — antes disso não existe avaliação nenhuma, e uma consulta a mais em
            // toda página de torneio aberto seria custo sem resposta.
            if (torneio.Status == Services.MvpDoTorneio.StatusFinalizado)
            {
                ViewBag.ComentariosPublicos = await EnqueteDoTorneio.PublicadosAsync(_context, id);
            }

            // ⚠️ Duas perguntas diferentes: EDITAR (organizador de verdade) e ABRIR A TELA (que
            // o assistente do sistema também pode). A aba de gestão aparece pelos dois, mas em
            // modo leitura ela vem com os formulários desligados — ver PoderesNoSistema.
            bool ehOrganizadorDeVerdade = jogadorLogadoId.HasValue
                && await EhOrganizadorAsync(id, jogadorLogadoId.Value);

            // Quem pode ver e aprovar as chaves pendentes (ver Services/AprovacaoDeChaves) —
            // a MESMA régua de organizador/admin, sem o assistente somado: ele acompanha o
            // resto do sistema, mas esta aprovação é decisão de quem organiza de verdade.
            ViewBag.PodeAprovarChaves = ehOrganizadorDeVerdade;

            ViewBag.PodeGerenciar = ehOrganizadorDeVerdade
                || (jogadorLogadoId.HasValue && await PodeOlharAGestaoAsync(id, jogadorLogadoId.Value));

            ViewBag.GestaoSoLeitura = ViewBag.PodeGerenciar == true && !ehOrganizadorDeVerdade;

            // O ORGANIZADOR INSCREVE COM AS INSCRIÇÕES ENCERRADAS (02/12/2026, 🗣️ Felipe: *"depois que
            // encerrar as inscrições os organizadores podem [...] adicionar duplas"*). Até o sorteio: depois
            // dele, entrar alguém refaz o chaveamento da categoria (parte 2). DuplasController.Create confere de novo.
            ViewBag.OrganizadorPodeInscrever = ehOrganizadorDeVerdade
                && torneio.Status != "Inscrições Abertas"
                && !Padelizou.Services.CancelamentoDoTorneio.EstaCancelado(torneio.Status)
                // Depois do sorteio também (02/12/2026): a inscrição pede a confirmação de refazer a
                // chave da categoria, e o servidor recusa se um jogo dela já começou.
                && torneio.Status != "Finalizado";

            // Quem enxerga o botão do grupo no WhatsApp: quem está inscrito e quem cuida do
            // torneio. Fica AQUI, e não na view, porque é uma decisão de quem-pode — a view só
            // pergunta ao Services/GrupoDoTorneioNoWhatsApp se há link pra esta pessoa.
            ViewBag.PodeVerOGrupoDoWhats = estouNoTorneio || ViewBag.PodeGerenciar == true;

            // Organiza junto, mas o caixa é de quem criou (ver AcessoAoDinheiroDoTorneio).
            ViewBag.PodeVerDinheiro = jogadorLogadoId.HasValue
                && await PodeVerDinheiroAsync(id, jogadorLogadoId.Value);

            // O seletor de cabeça de chave só existe antes do sorteio (mesma régua do servidor:
            // TorneiosController.SalvarCabecaDeChave).
            ViewBag.JaSorteou = await _context.Partidas.AnyAsync(p => p.TorneioId == id);

            // ⚠️ O PAGO DE CADA JOGADOR NA LISTA DE INSCRITOS É DE QUEM ORGANIZA, não só de quem vê o
            // caixa (17/11/2026). 🗣️ Rafael Paim (Wallau): *"Na tela do vini não aparece a flag pra
            // marcar só um da dupla como pago"* — o co-organizador marcava a dupla inteira mas não um
            // jogador, e o servidor (AlternarPagamentoJogador) já aceitava qualquer organizador.
            // Decisão do Felipe: TUDO da lista — selo, ✓, parte e o Cobrar no WhatsApp. O caixa
            // (Financeiro, relatório CSV, taxa) continua em `PodeVerDinheiro`
            // (CoOrganizadorMarcaPorJogadorTests).
            ViewBag.PodeMarcarPorJogador = ehOrganizadorDeVerdade || ViewBag.PodeVerDinheiro == true;

            // Pago e parte de CADA jogador (Services/PagamentoPorJogador).
            if (ViewBag.PodeMarcarPorJogador == true && torneio.PrecoInscricao > 0)
            {
                var duplasDoTorneio = torneio.Categorias.SelectMany(c => c.Duplas).Where(d => !d.EhTime).ToList();
                var idsDasDuplas = duplasDoTorneio.Select(d => d.Id).ToList();
                ViewBag.PagamentoDosJogadores = PagamentoPorJogador.Retrato(torneio, duplasDoTorneio,
                    await _context.PagamentosManuaisDeJogador.Where(m => idsDasDuplas.Contains(m.DuplaId)).ToListAsync(),
                    await CobrancaDaDupla.ConfirmadosDe(_context, idsDasDuplas).ToListAsync());
                ViewBag.DuplasEstornadas = (await CobrancaDaDupla.EstornadasDe(_context, idsDasDuplas).ToListAsync()).ToHashSet();
            }

            // Pedido de equipe pra registrar os resultados: o mais recente manda na tela.
            ViewBag.RegistroHabilitado = _registro.Habilitado;
            ViewBag.RegistroPrecoPorJogo = _registro.PrecoPorJogo;
            ViewBag.RegistroValorMinimo = _registro.ValorMinimo;
            ViewBag.PedidoRegistro = await _context.SolicitacoesRegistroResultados
                .Where(s => s.TorneioId == id)
                .OrderByDescending(s => s.SolicitadaEm)
                .FirstOrDefaultAsync();
            // O marcador não ganha o painel do organizador — ganha um atalho pro posto dele
            // (Mesa, jogos, check-in). A flag existe pra tela desenhar esse atalho; cada
            // ação continua conferindo no servidor.
            ViewBag.EhMarcador = jogadorLogadoId.HasValue && await _context.TorneioMarcadores
                .AnyAsync(m => m.TorneioId == id && m.JogadorId == jogadorLogadoId.Value);

            if (ViewBag.PodeGerenciar == true)
            {
                // A aba "Planejamento de quadras" (09/09/2026, pedido do Felipe pelo Er:
                // "quantos horários eles teriam que locar de quadra, extra"). Aqui só o RESUMO
                // — girar os números é na tela cheia (TorneiosController.Planejamento), porque
                // esta página é a mais pesada do site e um planejador existe pra ser girado.
                ViewBag.PlanejamentoResumo = await ResumoDoPlanejamentoAsync(torneio);

                // A MESMA pergunta que o planejador faz à grade depois do sorteio — senão a aba diz
                // "Cabe" (soma de vagas) com a tela cheia dizendo "Não cabe" (🗣️ Felipe, 02/12/2026:
                // "cada lugar fala uma coisa"). Mesmas condições de TorneiosController.Planejamento.
                var (_, sorteadosNaAba) = await JogosDoTorneioAsync(torneio);
                ViewBag.PlanejamentoSemHorario = sorteadosNaAba && !torneio.SemHorarioPrevisto
                    ? await JogosSemHorarioNaGradeAsync(id)
                    : 0;

                // Quantas camisetas de cada tamanho (o que vai pro fornecedor). Só com o brinde ligado.
                if (torneio.OfereceCamiseta)
                    ViewBag.ResumoDeCamisetas = await CamisetaDeBrinde.ResumoAsync(_context, id);

                ViewBag.Organizadores = await _context.TorneioOrganizadores
                    .Include(o => o.Jogador)
                    .Where(o => o.TorneioId == id)
                    .ToListAsync();

                ViewBag.Marcadores = await _context.TorneioMarcadores
                    .Include(m => m.Jogador)
                    .Where(m => m.TorneioId == id)
                    .ToListAsync();

                // Como o torneio foi avaliado (enquete pós-torneio). A média só existe com
                // resposta o bastante — a regra mora em EnqueteDoTorneio.MediaVisivel.
                var resumoDaEnquete = await EnqueteDoTorneio.ResumoAsync(_context, id);
                ViewBag.ResumoDaEnquete = resumoDaEnquete;

                // QUEM RESPONDEU, pra abrir ao clicar na média. Só consulta se houver resposta
                // — a enorme maioria dos torneios não tem nenhuma, e uma segunda varredura da
                // mesma tabela pra devolver lista vazia é custo sem resposta.
                if (resumoDaEnquete.Respostas > 0)
                {
                    ViewBag.QuemAvaliou = await EnqueteDoTorneio.QuemAvaliouAsync(_context, id);
                }

                // O que escreveram, publicado ou não — inclusive o que é anônimo, que só
                // existe pra estes olhos. ⚠️ Quem PUBLICA não é quem abre a tela: o assistente
                // do sistema chega até aqui em modo leitura, e o serviço recusa o POST dele.
                ViewBag.ComentariosParaModerar = await EnqueteDoTorneio.ParaModerarAsync(_context, id);

                ViewBag.CatalogoClubes = await _context.Clubes.ParaEscolher().ToListAsync();
                // Os times, pro "só quem é do time joga" na edição (ver Torneio.TimeExclusivoId).
                // Só cai aqui dentro, no ramo de quem CUIDA do torneio: pra quem só abre a
                // página é uma consulta a mais que ninguém lê.
                ViewBag.CatalogoTimes = await _context.Times.OrderBy(t => t.Nome).ToListAsync();
                // Ordenadas por Id, que é a mesma ordem em que o formulário desenha os campos
                // de nome e a mesma que o POST do Editar usa pra reconciliar. As três ordens
                // TÊM que ser a mesma, senão renomear a quadra 2 renomeia a 3.
                var quadrasDoTorneio = await _context.Quadras
                    .Where(q => q.TorneioId == id).OrderBy(q => q.Id).ToListAsync();
                ViewBag.Quadras = quadrasDoTorneio;

                // A quadra preferida de cada categoria, já traduzida pro par
                // "categoria:POSIÇÃO" que o formulário fala (ver PreferenciaDeQuadra.Ler).
                // Posição, e não Id da quadra, porque aqui o organizador pode marcar uma
                // quadra que ainda vai nascer — quem sobe de 3 pra 5 quadras escolhe a
                // preferência da quinta no mesmo salvamento que a cria.
                var posicaoDaQuadra = quadrasDoTorneio
                    .Select((q, posicao) => (q.Id, posicao))
                    .ToDictionary(q => q.Id, q => q.posicao);

                ViewBag.QuadrasPreferidas = (await _context.QuadrasDaCategoria
                        .Where(q => q.Quadra.TorneioId == id)
                        .Select(q => new { q.CategoriaId, q.QuadraId })
                        .ToListAsync())
                    .Where(p => posicaoDaQuadra.ContainsKey(p.QuadraId))
                    .Select(p => $"{p.CategoriaId}:{posicaoDaQuadra[p.QuadraId]}")
                    .ToList();

                // Trocar a forma de recebimento depois de criado: dá enquanto ninguém se
                // inscreveu. A MESMA pergunta que o POST do Editar faz — se as duas
                // divergirem, a tela oferece o que o servidor recusa.
                bool temInscrito = await TemAlguemInscritoAsync(id);
                ViewBag.PodeTrocarFormaPagamento = FormaDePagamentoDoTorneio.PodeTrocar(temInscrito);

                // Abrir/fechar inscrição é um interruptor, e não mais um caminho só de ida.
                // "Já sorteou" é PARTIDA existindo — é ela que a jogadora vê e que diz contra
                // quem joga; o nome da fase não serve de prova.
                bool jaSorteou = await _context.Partidas.AnyAsync(p => p.TorneioId == id);
                ViewBag.PodeReabrirInscricoes =
                    PortaDaInscricao.PorQueNaoPodeAbrir(torneio, jaSorteou) == null;
                ViewBag.InscricoesNuncaAbriram =
                    PortaDaInscricao.NuncaAbriu(torneio, temInscrito, jaSorteou);

                // O Americano não tem a tela de aprovação do Padrão — GerarRodadas* vai direto
                // pra "Fase de Grupos", sem passar por "Chaves em Aprovação". Este botão é o
                // "apague as chaves antes" que a própria PortaDaInscricao.PorQueNaoPodeAbrir
                // promete pro organizador quando `jaSorteou` bloqueia o Reabrir. Mesma régua do
                // servidor (DesfazerRodadasAmericano): só aparece enquanto ninguém jogou nada.
                ViewBag.PodeDesfazerRodadasAmericano = jaSorteou
                    && torneio.Status == "Fase de Grupos"
                    && FormatoDoTorneio.EhAmericano(torneio.Formato)
                    && !await _context.Partidas.AnyAsync(p => p.TorneioId == id && p.Status != "Agendada");

                // Sem conta conectada as opções "pelo site" ficam à vista mas travadas, como
                // na criação: escondê-las faria o organizador concluir que não existem.
                ViewBag.RecebimentoConectado = _pagamentos.PodeReceberOnline(recebedorTorneio);
                // Pra poder ACRESCENTAR categoria depois de publicado: o organizador que
                // esqueceu a Mista, ou que abriu mais uma quadra, resolvia isso criando outro
                // torneio.
                ViewBag.CatalogoCategorias = await _context.CategoriasPadrao.Ativas().OrderBy(c => c.Id).ToListAsync();

                // Quem o Ranking RS barrou. Vem SEMPRE que o organizador olha a tela, mesmo com
                // a validação já desligada depois: as linhas antigas continuam valendo (é o que
                // segura quem foi "Mantido"), e sumir com elas esconderia decisão tomada.
                // Pendente primeiro — é o que pede ação dele.
                ViewBag.BloqueiosDoRanking = await _context.BloqueiosDoRanking
                    .Include(b => b.Categoria)
                    .Include(b => b.DecididoPor)
                    .Where(b => b.TorneioId == id)
                    .OrderBy(b => b.Situacao == SituacaoDoBloqueio.Pendente ? 0 : 1)
                    .ThenByDescending(b => b.CriadoEm)
                    .ToListAsync();

                // Torneio cancelado: QUEM PAGOU e quanto. O sistema não estorna sozinho
                // (decisão do Felipe) — então ele precisa entregar a lista pronta, senão
                // devolver o dinheiro vira garimpo na mão de quem acabou de cancelar um
                // torneio, que já é o pior dia do organizador.
                if (CancelamentoDoTorneio.EstaCancelado(torneio.Status))
                {
                    ViewBag.PagosParaDevolver = await _context.Duplas
                        .Where(d => d.Categoria.TorneioId == id && d.Pago && d.NomeTime == null)
                        .Select(d => new DevolucaoPendenteVM
                        {
                            Quem = d.Jogador2Id == null
                                ? d.Jogador1.Nome
                                : d.Jogador1.Nome + " e " + d.Jogador2!.Nome,
                            Categoria = d.Categoria.Nome,
                            Contato = d.Jogador1.Celular,
                            // Dupla paga pelos DOIS: o preço do torneio é por pessoa.
                            Valor = PrecoDaInscricao.DaDupla(torneio, d),
                            PagoEm = d.PagoEm,
                        })
                        .ToListAsync();

                    var americanosPagos = await _context.InscricoesAmericanas
                        .Where(i => i.Categoria.TorneioId == id && i.Pago)
                        .Select(i => new DevolucaoPendenteVM
                        {
                            Quem = i.Jogador.Nome,
                            Categoria = i.Categoria.Nome,
                            Contato = i.Jogador.Celular,
                            Valor = PrecoDaInscricao.DaInscricaoAmericana(torneio, i),
                            PagoEm = i.PagoEm,
                        })
                        .ToListAsync();

                    ((List<DevolucaoPendenteVM>)ViewBag.PagosParaDevolver).AddRange(americanosPagos);
                }
            }

            // Aba "Jogos" embutida (Ao Vivo/Agendadas/Finalizadas) — só depois que as inscrições fecham.
            if (torneio.Status != "Inscrições Abertas")
            {
                await CarregarViewBagJogosAsync(id, timeFiltroId, categoriaFiltroIds, soMeusJogos,
                    new FiltroDeJogos(clubeFiltroId, quadraFiltro, faseFiltro));
                // Pontos por time neste torneio (só faz sentido depois que começa a valer resultado).
                ViewBag.PontosTimes = await _estatisticas.ObterPontosTimesNoTorneioAsync(id);

                // Chaveamento do mata-mata: as partidas de fase eliminatória por categoria, pra
                // a view desenhar o bracket com os confrontos REAIS (antes era um desenho fixo).
                // "Primeira Rodada" é a abertura da CHAVE DIRETA (quadro de 32 com bye) — sem
                // ela na lista, a rodada existe no banco e não aparece no desenho da chave.
                var fasesMataMata = new[] { ChaveamentoMataMata.PrimeiraRodada,
                                            "Oitavas de Final", "Quartas de Final", "Semifinal", "Final" };
                // O desenho da chave obedece ao MESMO portão da lista (ViewBag.ChaveAindaNaoPublicada,
                // decidido em CarregarViewBagJogosAsync): chave esperando aprovação não se desenha
                // pra quem não organiza.
                var partidasMataMata = ViewBag.ChaveAindaNaoPublicada == true
                    ? new List<Partida>()
                    : await _context.Partidas
                    .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
                    .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
                    .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
                    .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
                    .Where(p => p.TorneioId == id && fasesMataMata.Contains(p.Fase))
                    .ToListAsync();

                // ⚠️ ABERTURA PELA METADE NÃO VIRA QUADRO. Desde o avanço parcial dos grupos
                // (11/09/2026) a primeira eliminatória nasce jogo a jogo, à medida que cada grupo
                // fecha. O desenho do quadro lê a fase pelos jogos que existem, então dois de oito
                // vira um quadro de dois — uma "Final" entre os dois primeiros a classificar. Até
                // a fase de grupos fechar, a aba mostra a PRÉVIA por colocação (que é o desenho
                // inteiro, e diz a verdade); os jogos já criados aparecem na lista de jogos, com
                // nome e sobrenome, como qualquer jogo real.
                var gruposEmAbertoNaChave = await _context.Partidas
                    .Where(p => p.TorneioId == id && p.Status != "Finalizada"
                             && (p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
                    .Select(p => p.CategoriaId)
                    .Distinct()
                    .ToListAsync();
                // ...mas a HORA desses jogos já criados vai pra prévia: a projeção só promete o que
                // falta, e sem isto a vaga do jogo real era a única do quadro "a definir"
                // (🗣️ Rafael, Wallau 21/11/2026). Ver Services/AberturaJaCriada.
                ViewBag.AberturaJaCriadaPorCategoria = partidasMataMata
                    .Where(p => gruposEmAbertoNaChave.Contains(p.CategoriaId))
                    .GroupBy(p => p.CategoriaId)
                    .ToDictionary(g => g.Key, g => g.ToList());
                partidasMataMata = partidasMataMata
                    .Where(p => !gruposEmAbertoNaChave.Contains(p.CategoriaId))
                    .ToList();
                ViewBag.MataMataPorCategoria = partidasMataMata
                    .GroupBy(p => p.CategoriaId)
                    .ToDictionary(g => g.Key, g => g.ToList());

                // Quem passou DIRETO (bye) em cada categoria: sem isto essas duplas somem do
                // desenho da chave — jogam a fase seguinte sem aparecer em vaga nenhuma. A
                // ORDEM da lista é a do pareamento (melhor → pior), e o desenho conta com ela.
                var byesPorCategoria = new Dictionary<int, List<Dupla>>();
                foreach (var categoriaId in ((Dictionary<int, List<Partida>>)ViewBag.MataMataPorCategoria).Keys)
                {
                    var byeIds = await AvancoDaChave.ByesDaCategoriaAsync(_context, categoriaId,
                        _estatisticas.ObterPontosPorJogadorAsync);
                    if (byeIds.Count == 0) continue;

                    var duplasDeBye = await _context.Duplas
                        .Include(d => d.Jogador1).Include(d => d.Jogador2)
                        .Where(d => byeIds.Contains(d.Id))
                        .ToListAsync();
                    byesPorCategoria[categoriaId] = byeIds
                        .Select(id => duplasDeBye.First(d => d.Id == id))
                        .ToList();
                }
                ViewBag.ByesPorCategoria = byesPorCategoria;

                // Os jogos de GRUPO, pra tabela de cada grupo mostrar os resultados ao lado
                // da classificação. Sem isso a tabela dizia "V 0 · D 0 · SG 0" sem nenhuma
                // pista de quais jogos faltavam — e o placar já estava no sistema, só não
                // aparecia onde a pessoa estava olhando.
                //
                // ⚠️ Numa VARIÁVEL, e não só no ViewBag: o painel logo abaixo come da mesma
                // lista, e ler de volta do `dynamic` seria um cast sem rede — mudou o tipo aqui,
                // o erro só aparece em tempo de execução, na página mais visitada do site.
                var todosOsJogosDeGrupo = await _context.Partidas
                    .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
                    .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
                    .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
                    .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
                    .Where(p => p.TorneioId == id
                             && (p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
                    .OrderBy(p => p.HorarioPrevisto).ThenBy(p => p.Id)
                    .ToListAsync();
                ViewBag.JogosDeGrupo = todosOsJogosDeGrupo;

                // "O QUE CADA UM PRECISA PARA PASSAR", por grupo — 🗣️ Felipe, 11/09/2026, num
                // print do Grupo B do 2ª Etapa ER Padel Tour: *"quando chegar nessa parte, que o
                // grupo de 3, ja tiveram 2 jogos e falta um, exiba botão ... explicando qual
                // placar cada um precisa fazer para passar ... fica a duvida de quantos games
                // precisa fazer para passar de fase"*.
                //
                // O painel já existia na tela de Classificação desde 13/08/2026 (mesmo pedido,
                // mesma conta): o que faltava era ele estar ONDE o print foi tirado. Motor único
                // em Services/OQuePrecisaParaClassificar, que simula o placar que falta e
                // pergunta à régua oficial quem classifica — nenhuma régua nova aqui.
                //
                // ⚠️ A CHAVE DO DICIONÁRIO É O Id DO GRUPO, e não o nome: "Grupo A" existe em
                // TODA categoria do torneio, e um dicionário por nome faria o card da 4ª
                // Masculina mostrar o que a 2ª precisa fazer.
                //
                // ⚠️ QUANTOS PASSAM sai da régua única (`ClassificacaoDeGrupos.VagasPorGrupo`) —
                // o MESMO número que o AvancoDaChave usa pra montar o mata-mata de verdade.
                // Simular com outro promete vaga que a chave não vai dar, que é o defeito exato
                // que o serviço foi escrito pra impedir.
                var oQuePrecisaPorGrupo = new Dictionary<int, OQuePrecisaParaClassificar.Quadro>();
                // O formato é do TORNEIO por fase (Services/FormatoDaPartida) — a categoria não
                // tem o próprio, então a pergunta é feita uma vez só.
                var formatoDosGrupos = FormatoDaPartida.De(torneio, FasesTorneio.FaseDeGrupos);

                foreach (var categoria in torneio.Categorias)
                {
                    int passamDaCategoria = ClassificacaoDeGrupos.VagasPorGrupo(categoria);

                    foreach (var grupo in categoria.GruposTorneio)
                    {
                        var idsDoGrupo = grupo.Duplas.Select(d => d.Id).ToHashSet();
                        var doGrupo = todosOsJogosDeGrupo
                            .Where(p => idsDoGrupo.Contains(p.Dupla1Id) && idsDoGrupo.Contains(p.Dupla2Id))
                            .ToList();

                        // ⚠️ Os pontos do ranking só são buscados no grupo que empata até
                        // eles (duas consultas). Esta é a página mais visitada do site, com 24
                        // grupos no 2ª Etapa ER — buscar sempre custaria caro por nada.
                        var doGrupoDuplas = grupo.Duplas.ToList();
                        var pontosDoGrupo = await ClassificacaoDeGrupos.PontosSePrecisarAsync(
                            doGrupoDuplas, doGrupo, _estatisticas.ObterPontosPorJogadorAsync);

                        // A ORDEM DA TABELA SAI DA RÉGUA QUE MONTA A CHAVE (26/12/2026): parando no saldo,
                        // o 2º desta página podia não ser o 2º que passou.
                        var terminados = doGrupo.Where(p => p.Status == "Finalizada").ToList();
                        if (terminados.Count > 0)
                        {
                            var pontosDaOrdem = terminados.Count == doGrupo.Count
                                ? pontosDoGrupo
                                : await ClassificacaoDeGrupos.PontosSePrecisarAsync(
                                    doGrupoDuplas, terminados, _estatisticas.ObterPontosPorJogadorAsync);
                            grupo.Duplas = ClassificacaoDeGrupos.Ordenar(doGrupoDuplas, terminados, pontosDaOrdem)
                                .Select(l => l.Dupla).ToList();
                        }

                        if (OQuePrecisaParaClassificar.Montar(
                                doGrupoDuplas, doGrupo, passamDaCategoria, formatoDosGrupos,
                                pontosDoGrupo) is { } quadro)
                            oQuePrecisaPorGrupo[grupo.Id] = quadro;
                    }
                }

                ViewBag.OQuePrecisaPorGrupo = oQuePrecisaPorGrupo;

                // ── O PAINEL "REFAZER COMO PREVISTO" SÓ APARECE COM O QUE FAZER ────────────
                //
                // 🗣️ Felipe, 13/09/2026, com as 7 categorias do ER já conferidas e o painel em
                // todas elas: *"acho que podemos ocultar isso agora que resolveu, não?"*.
                //
                // A view pedia organizador + chave publicada + categoria com grupos, e nunca
                // perguntava se a chave real já batia com o previsto. Ocultar de vez tiraria a
                // saída de emergência; o que responde ao pedido é o painel sumir quando o
                // clique não muda nada — e voltar sozinho se algo divergir de novo.
                //
                // ⚠️ MESMA RÉGUA DA AÇÃO (Services/RefazerComoPrevisto). Duas cópias voltariam
                // a discordar: painel oferecendo o que o POST recusa, ou escondendo o conserto.
                //
                // ⚠️ SÓ PRA QUEM ORGANIZA, e é o que segura o custo: a conta roda por categoria
                // e esta é a página mais visitada do site. Pra quem visita, o painel nem existe.
                if (ehOrganizadorDeVerdade)
                {
                    var mataMataPorCategoria = (Dictionary<int, List<Partida>>)ViewBag.MataMataPorCategoria;
                    var refazerPorCategoria = new Dictionary<int, bool>();

                    foreach (var categoria in torneio.Categorias.Where(c => c.GruposTorneio.Count > 0))
                    {
                        var desenho = CruzamentoDoMataMata.Previsto(categoria);

                        var deGrupo = todosOsJogosDeGrupo.Where(p => p.CategoriaId == categoria.Id).ToList();
                        // ⚠️ NA ORDEM DO QUADRO: a régua compara `doMataMata[i]` com
                        // `desenho.Confrontos[i]`, posição a posição. Por Id, uma abertura
                        // criada fora de ordem faria o painel acusar divergência que não existe.
                        var doMataMata = mataMataPorCategoria.TryGetValue(categoria.Id, out var mm)
                            ? ReservasDeHorario.PorNumeroNaFase(mm)
                            : new List<Partida>();

                        // A classificação só é necessária quando há chave montada pra comparar —
                        // e aí os jogos de grupo já acabaram, então nunca há empate pendente de
                        // desempate na quadra. Sem chave, a régua decide antes de olhar pra ela.
                        var classificados = new List<ChaveamentoMataMata.Classificado>();
                        if (doMataMata.Count > 0 && deGrupo.All(p => p.Status == "Finalizada"))
                        {
                            var duplasDosGrupos = categoria.GruposTorneio.SelectMany(g => g.Duplas).ToList();
                            var pontos = await ClassificacaoDeGrupos.PontosSePrecisarAsync(
                                duplasDosGrupos, deGrupo, _estatisticas.ObterPontosPorJogadorAsync);
                            classificados = ClassificacaoDeGrupos.Calcular(
                                duplasDosGrupos, deGrupo, pontos,
                                ClassificacaoDeGrupos.VagasPorGrupo(categoria)).ToList();
                        }

                        refazerPorCategoria[categoria.Id] = RefazerComoPrevisto.Avaliar(
                            desenho, CruzamentoDoMataMata.Gravado(categoria) != null, deGrupo, doMataMata, classificados)
                            .ValeMostrarOPainel;
                    }

                    ViewBag.RefazerPrevistoPorCategoria = refazerPorCategoria;
                }
            }

            // SEGUIR O TORNEIO: o botão só existe pra quem JÁ ESTÁ INSCRITO (pedido do Felipe,
            // 10/08/2026). Quem se inscreveu é quem fica olhando a chave encher pra saber
            // contra quem vai jogar; pra quem só passou na página, o mesmo aviso vira ruído —
            // e cada seguidor a mais multiplica uma rajada que já é grande.
            //
            // ⚠️ Fica AQUI, no corpo do Details, e não dentro do CarregarViewBagJogosAsync:
            // aquele só roda quando as inscrições já fecharam, e o botão sumiria justamente
            // durante as inscrições — que é quando ele serve. (Foi onde nasceu, e o teste
            // O_botao_de_seguir_aparece_pra_quem_esta_inscrito_por_qualquer_porta pegou.)
            //
            // Vale as DUAS portas de inscrição: dupla (Dupla.Jogador1/Jogador2) e
            // individual/americano (InscricaoAmericana). Olhar só uma esconderia o botão de
            // metade das pessoas, e justamente sem erro nenhum na tela.
            if (ObterJogadorIdLogado() is int quemOlha)
            {
                var inscritoEmDupla = await _context.Duplas
                    .AnyAsync(d => d.Categoria!.TorneioId == id
                                && (d.Jogador1Id == quemOlha || d.Jogador2Id == quemOlha));

                var inscritoNoAmericano = await _context.InscricoesAmericanas
                    .AnyAsync(i => i.Categoria!.TorneioId == id && i.JogadorId == quemOlha);

                ViewBag.EstouInscritoNesteTorneio = inscritoEmDupla || inscritoNoAmericano;

                // A camiseta de brinde do próprio atleta (Services/CamisetaDeBrinde).
                if (torneio.OfereceCamiseta && (inscritoEmDupla || inscritoNoAmericano))
                {
                    ViewBag.MinhaCamiseta = (await _context.CamisetasDosAtletas.FindAsync(id, quemOlha))?.Tamanho;
                    // Sem escolha ainda: o select já vem no tamanho do perfil (se servir aqui).
                    if (await _context.Jogadores.FindAsync(quemOlha) is Jogador euNoTorneio)
                        ViewBag.MeuTamanhoDoPerfil = CamisetaDeBrinde.DoPerfilSeServir(torneio, euNoTorneio);
                }
                ViewBag.SigoEsteTorneio = await _context.SeguidoresTorneio
                    .AnyAsync(s => s.TorneioId == id && s.JogadorId == quemOlha);
            }

            // O tamanho de cada atleta, pro selo ao lado do nome na lista de inscritos. QUEM VÊ é
            // decidido na tela por CamisetaDeBrinde.PodeVerNaLista (organizador e a própria dupla).
            if (torneio.OfereceCamiseta)
                ViewBag.CamisetasPorJogador = (IReadOnlyDictionary<int, string>)await _context.CamisetasDosAtletas
                    .Where(c => c.TorneioId == id)
                    .ToDictionaryAsync(c => c.JogadorId, c => c.Tamanho);

            // Os sorteios de brinde (Services/SorteioDeBrindes), públicos como o resto da página: o
            // resultado à vista é o que impede o "foi armado". Os refeitos vêm junto, riscados.
            ViewBag.Sorteios = await SorteiosDoTorneioAsync(id);

            // Treta (TRETA.md): a Finalíssima por criar (só organizador) e o Troféu DTN.
            ViewBag.PainelDoTreta = await new FinalissimaDtn(_context)
                .PainelAsync(id, jogadorLogadoId, ehOrganizadorDeVerdade);

            // O assistente do sistema acompanha mas não age: mandar "sorteie" pra ele seria um botão
            // que não funciona.
            if (ehOrganizadorDeVerdade)
                ViewBag.ProximoPasso = await MontarProximoPassoAsync(torneio);

            return View(torneio);
        }
        public async Task<IActionResult> Jogos(int id, int? timeFiltroId, int[]? categoriaFiltroIds, bool soMeusJogos = false,
            int? clubeFiltroId = null, string? quadraFiltro = null, string? faseFiltro = null, string? parcial = null)
        {
            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();
            // Mesma porta do Details: a grade de jogos de um torneio escondido conta o torneio
            // inteiro (nomes, horários, quadras) pra quem não deveria nem saber que ele existe.
            if (!await VisibilidadeDoTorneio.PodeAbrirAsync(_context, torneio, ObterJogadorIdLogado()))
                return NotFound();

            // As chaves foram sorteadas mas ainda não aprovadas (ver Services/AprovacaoDeChaves)
            // — só quem organiza/administra enxerga os jogos por aqui. Pra todo mundo mais é
            // como se elas não tivessem saído ainda.
            if (torneio.Status == AprovacaoDeChaves.Pendente
                && !await EhOrganizadorAsync(id, ObterJogadorIdLogado() ?? 0))
            {
                if (parcial != null) return NoContent();
                TempData["Erro"] = "As chaves deste torneio ainda não foram aprovadas.";
                return RedirectToAction("Details", new { id });
            }

            await CarregarViewBagJogosAsync(id, timeFiltroId, categoriaFiltroIds, soMeusJogos,
                new FiltroDeJogos(clubeFiltroId, quadraFiltro, faseFiltro));
            ViewBag.Torneio = torneio;

            // A atualização de 20 em 20 segundos (js/jogos-ao-vivo-atualiza.js) pede só a lista, dizendo
            // em qual tela está: a página inteira passa de 1 MB.
            if (parcial is "Details" or "Jogos") return PartialView("_JogosDoTorneio", (parcial, id));

            return View();
        }

        // Semifinal e Final não existiam pra quem olhava a tela: o motor só cria a rodada
        // quando a anterior fecha, então o jogador via a primeira rodada e mais nada — sem
        // saber a que horas voltar nem contra quem pode jogar. A regra mora em
        // Services/ProximasFasesDaChave; aqui só se junta o que ela precisa.
        //
        // `reservas` são os horários que o organizador reservou pra jogos previstos
        // (Models/ReservaDeHorario). Nulo = lê do banco; a troca de horário passa as dela pra
        // conferir a troca ANTES de gravar.
        // A projeção das próximas fases mora no ROBÔ desde 13/09/2026 (ver
        // RoboDoChaveamento.ProjetarProximasFasesAsync): é ele que cria as rodadas, e sem
        // enxergar a prévia ele reencaixava o jogo em outro horário no instante em que o criava.
        // Mesma delegação de QuadrasEmUsoAsync e SedesAsync.
        private async Task<List<ProximasFasesDaChave.JogoQueVem>> ProjetarProximasFasesAsync(
            int torneioId, List<Partida> partidas, IReadOnlyList<ReservaDeHorario>? reservas = null)
        {
            var projecao = await Robo.ProjetarProximasFasesAsync(torneioId, partidas, reservas);

            // Os pontos do desempate voltam pela projeção e são postos no ViewBag AQUI — a prévia
            // da chave é desenhada no Razor e o `ClassificadosJaConhecidos.De` de lá precisa dos
            // MESMOS que o robô usou. Dentro do robô isso seria o motor conhecendo a tela.
            ViewBag.PontosDoDesempatePorCategoria = projecao.PontosDoDesempate;
            return projecao.Jogos;
        }

        // O jogador está NESTA dupla? Usado pra saber se ele venceu ou perdeu um jogo já
        // encerrado — perder é o que corta a corrente da projeção.
        private static bool EstaNaDupla(Partida p, int duplaId, int jogadorId)
        {
            var dupla = p.Dupla1Id == duplaId ? p.Dupla1 : p.Dupla2Id == duplaId ? p.Dupla2 : null;
            return dupla != null && (dupla.Jogador1Id == jogadorId || dupla.Jogador2Id == jogadorId);
        }

        // O jogador está em quadra neste jogo? Vale pras duas duplas e pros dois lugares da
        // dupla. Categoria de TIMES fica de fora naturalmente: lá o Jogador1Id é o organizador
        // do time, não quem joga.
        private static bool EstouNesteJogo(Partida p, int jogadorId) =>
            p.Dupla1.Jogador1Id == jogadorId || p.Dupla1.Jogador2Id == jogadorId ||
            p.Dupla2.Jogador1Id == jogadorId || p.Dupla2.Jogador2Id == jogadorId;

        // Os jogos que AINDA NÃO EXISTEM e que podem ser dele. A regra (seguir a corrente das
        // procedências, parando em quem perdeu) mora em Services/MeusJogos; aqui só se traduz
        // o dado do banco pro que ela pede.
        private static List<ProximasFasesDaChave.JogoQueVem> RecortarProjecaoDoJogador(
            List<ProximasFasesDaChave.JogoQueVem> projetados, List<Partida> todas, int jogadorId)
        {
            // A ORDEM DENTRO DA FASE precisa ser a mesma que a projeção usou pra numerar
            // ("Vencedor Quartas de Final 1"), que é a mesma do avanço de verdade — e desde
            // 13/09/2026 esse número sai do que está GRAVADO quando existe, não da ordem de Id.
            var numeroNaFase = ReservasDeHorario.NumeroNaFase(todas);
            var reais = todas
                .Where(p => ChaveamentoMataMata.EhFaseDeMataMata(p.Fase))
                // ⚠️ `TryGetValue`, e não `[p.Id]`: indexar direto transformaria uma lista
                // recortada (ou uma fase que o `EhFaseDeMataMata` e o `NumeroNaFase` lessem
                // diferente um dia) em KeyNotFoundException na página do torneio. O 0 é inerte
                // — nenhum número de fase é 0, então ele não casa com procedência nenhuma.
                .Select(p => new MeusJogos.JogoReal(
                    p.Categoria?.Nome ?? "", p.Fase,
                    numeroNaFase.TryGetValue(p.Id, out var numero) ? numero : 0,
                    EstouNesteJogo(p, jogadorId),
                    p.Status == "Finalizada" && p.VencedorId != null && !EstaNaDupla(p, p.VencedorId.Value, jogadorId)))
                .ToList();

            // Quem folgou a primeira rodada aparece na projeção pelo NOME, não por
            // procedência — é o único lado sem jogo de origem que pode ser dele.
            var minhasDuplas = todas
                .SelectMany(p => new[] { p.Dupla1, p.Dupla2 })
                .Concat(todas.SelectMany(p => new[] { p.Dupla1, p.Dupla2 }))
                .DistinctBy(d => d.Id)
                .Where(d => d.Jogador1Id == jogadorId || d.Jogador2Id == jogadorId)
                .Select(d => d.NomeDeExibicao)
                .ToHashSet();

            // Categoria dele que ainda está na fase de grupos: a projeção fala em "1º do Grupo
            // A" e ninguém sabe quem vai ser o 1º — mas se sabe DE QUAL GRUPO ele sai, e é
            // isso que recorta a chave. Quem está no Grupo A pode terminar em 1º ou em 2º e
            // cair nas duas vagas do Grupo A; a oitava do "1º do Grupo E" nunca vai ser dele.
            var minhasCategorias = todas
                .Where(p => EstouNesteJogo(p, jogadorId))
                .Select(p => p.CategoriaId)
                .ToHashSet();

            var minhasVagasNosGrupos = todas
                .Where(p => minhasCategorias.Contains(p.CategoriaId))
                .GroupBy(p => p.CategoriaId)
                .Where(g => !g.Any(p => ChaveamentoMataMata.EhFaseDeMataMata(p.Fase)))
                .Select(g => new MeusJogos.VagaNosGrupos(
                    g.First().Categoria?.Nome ?? "", MeuGrupoNaCategoria(g, jogadorId)))
                .Where(v => v.Categoria != "")
                .ToList();

            return MeusJogos.Filtrar(projetados, reais, minhasDuplas, minhasVagasNosGrupos);
        }

        // Em que grupo o jogador caiu nesta categoria. Nulo quando a dupla não tem grupo
        // sorteado — aí não dá pra recortar a chave, e MeusJogos volta a mostrá-la inteira.
        private static string? MeuGrupoNaCategoria(IEnumerable<Partida> daCategoria, int jogadorId) =>
            daCategoria
                .SelectMany(p => new[] { p.Dupla1, p.Dupla2 })
                .FirstOrDefault(d => d.Jogador1Id == jogadorId || d.Jogador2Id == jogadorId)
                ?.GrupoTorneio?.Nome;

        // Compartilhado entre Jogos() (página dedicada, usada como destino do "Editar Jogo")
        // e Details() (aba "Jogos" embutida na página do torneio) — mesma lógica de filtro/abas
        // pros dois lugares não divergirem.
        // QUEM JÁ CHEGOU, jogadorId → hora. É o que decide a ORDEM dentro do horário desde
        // 12/09/2026 (Services/OrdemNoHorario): jogo com todos presentes vem antes de jogo que
        // ainda espera alguém, porque o segundo não pode começar.
        //
        // ⚠️ SÓ ONDE A CHAMADA ESTÁ LIGADA. A guarda de `EhOrganizador` que existia aqui CAIU: a
        // ordem da lista é a mesma pra todo mundo — o organizador, o jogador e o texto que vai pro
        // grupo do WhatsApp —, e duas contas de "quem vem antes" é o que esta régua existe pra
        // impedir. As bolinhas continuam presas ao organizador, no _JogoEmLinha.
        private async Task<Dictionary<(int PartidaId, int JogadorId), DateTime>> ChegadasDoTorneioAsync(int torneioId)
        {
            bool usaCheckIn = await _context.Torneios
                .Where(t => t.Id == torneioId)
                .Select(t => t.UsaCheckIn)
                .FirstOrDefaultAsync();

            if (!usaCheckIn) return new Dictionary<(int, int), DateTime>();

            // ⚠️ O CAMINHO É PELA CATEGORIA, e não por `Partida.TorneioId`: aquela coluna é
            // anulável e nem toda partida a preenche — a categoria é quem sempre sabe de que
            // torneio o jogo é. Consulta de dois níveis: conferida com ToQueryString contra o
            // Npgsql (o EF InMemory não valida SQL), ver TraducaoDaPresencaPorJogoTests.
            return await _context.Presencas
                .Where(p => p.Partida.Categoria.TorneioId == torneioId)
                .ToDictionaryAsync(p => (p.PartidaId, p.JogadorId), p => p.ChegouEm);
        }

        // JOGADOR QUE PODE CAIR EM DUAS ELIMINATÓRIAS AO MESMO TEMPO (22/11/2026). Pra cada pessoa em
        // mais de uma categoria: os jogos de mata-mata reais em que ela está (ainda não encerrados) +
        // as prévias do caminho dela — a MESMA régua do "só meus jogos" (RecortarProjecaoDoJogador),
        // pra não avisar de jogo que nunca vai ser dela. A conta mora em
        // Services/EliminatoriasNoMesmoHorario.
        //
        // `todas` precisa vir com Categoria, duplas, jogadores e GrupoTorneio carregados — é a lista
        // da grade inteira de CarregarViewBagJogosAsync (`jogosDoTorneio`).
        private async Task<List<string>> EliminatoriasNoMesmoHorarioAsync(
            int torneioId, List<Partida> todas, List<ProximasFasesDaChave.JogoQueVem> projetados)
        {
            var torneio = await _context.Torneios.AsNoTracking().FirstOrDefaultAsync(t => t.Id == torneioId);
            if (torneio == null) return new List<string>();

            var duplas = await _context.Duplas.AsNoTracking()
                .Include(d => d.Jogador1).Include(d => d.Jogador2)
                .Where(d => d.Categoria.TorneioId == torneioId)
                .ToListAsync();

            // Quem está em mais de uma categoria, com o nome pra mensagem.
            var pessoas = duplas
                .SelectMany(d => new[] { (Id: d.Jogador1Id, Nome: d.Jogador1?.Nome, d.CategoriaId),
                                         (Id: d.Jogador2Id ?? 0, Nome: d.Jogador2?.Nome, d.CategoriaId) })
                .Where(x => x.Id > 0)
                .GroupBy(x => x.Id)
                .Where(g => g.Select(x => x.CategoriaId).Distinct().Count() > 1)
                .Select(g => (Id: g.Key, Nome: g.Select(x => x.Nome).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? $"jogador {g.Key}"))
                .ToList();
            if (pessoas.Count == 0) return new List<string>();

            var numeroNaFase = ReservasDeHorario.NumeroNaFase(todas);
            string RotuloDoReal(Partida p) =>
                p.Fase == "Final" || !numeroNaFase.TryGetValue(p.Id, out var n) ? p.Fase : $"{p.Fase} {n}";

            var porPessoa = pessoas.Select(pessoa =>
            {
                var jogos = new List<EliminatoriasNoMesmoHorario.Jogo>();
                foreach (var p in todas)
                    if (p.HorarioPrevisto is DateTime quando && ChaveamentoMataMata.EhFaseDeMataMata(p.Fase)
                        && p.Status != "Finalizada" && EstouNesteJogo(p, pessoa.Id))
                        jogos.Add(new EliminatoriasNoMesmoHorario.Jogo(p.Categoria?.Nome ?? "", RotuloDoReal(p),
                            quando, DuracaoDaPartida.Tempo(torneio, p.Fase), Real: true));
                foreach (var j in RecortarProjecaoDoJogador(projetados, todas, pessoa.Id))
                    if (j.Horario is DateTime quando)
                        jogos.Add(new EliminatoriasNoMesmoHorario.Jogo(j.Categoria, j.FaseNumerada,
                            quando, DuracaoDaPartida.Tempo(torneio, j.Fase), Real: false));
                return (pessoa.Nome, (IReadOnlyList<EliminatoriasNoMesmoHorario.Jogo>)jogos);
            });

            return EliminatoriasNoMesmoHorario.Possiveis(porPessoa);
        }

        private async Task<List<string>> PessoasEmDoisJogosAsync(int torneioId)
        {
            var torneio = await _context.Torneios
                .Include(t => t.Categorias).ThenInclude(c => c.Duplas).ThenInclude(d => d.Jogador1)
                .Include(t => t.Categorias).ThenInclude(c => c.Duplas).ThenInclude(d => d.Jogador2)
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == torneioId);
            if (torneio == null) return new List<string>();

            var pendentes = await _context.Partidas.AsNoTracking()
                .Where(p => p.TorneioId == torneioId && p.Status != "Finalizada" && p.HorarioPrevisto != null)
                .ToListAsync();
            if (pendentes.Count < 2) return new List<string>();

            return AuditoriaDaGrade.Conferir(torneio, pendentes,
                    torneio.Categorias.SelectMany(c => c.Duplas).ToList(), await SedesAsync(torneioId))
                .Where(a => a.Regra == AuditoriaDaGrade.PessoaEmDoisJogos)
                .Select(a => a.Descricao)
                .ToList();
        }

        private async Task CarregarViewBagJogosAsync(int torneioId, int? timeFiltroId, int[]? categoriaFiltroIds, bool soMeusJogos = false,
            FiltroDeJogos? sequencia = null)
        {
            // As sedes ficam AQUI, e não só na ação, porque é este método que abastece as duas
            // telas que mostram jogo (`Details` e `Jogos`) — e a etiqueta de quadra sai das
            // mesmas parciais nas duas. Ver Services/LugarDoJogo.
            var sedes = await Robo.SedesAsync(torneioId);
            ViewData[LugarDoJogo.ChaveNaTela] = sedes;

            // ⚠️ DUAS LISTAS, E O NOME DIZ QUAL É QUAL (10/09/2026). `doTorneio` é a grade INTEIRA;
            // `query` é ela com os filtros de time e de categoria, que viram SQL logo abaixo. Até
            // hoje existia só a segunda, com o nome `todasAsPartidas` — que prometia o torneio
            // inteiro e entregava o recorte da tela. 🗣️ Felipe, com "3ª Feminina" marcada: *"eu
            // selecionei '3 feminina' e esta aparecendo jogos de outras categorias no filtro"*.
            var doTorneio = _context.Partidas
                .Include(p => p.Categoria)
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1).ThenInclude(j => j.Time)
                // `Jogador2!`: quem se inscreveu sozinho ainda não tem parceiro. O EF lê a
                // expressão pra montar o JOIN, não executa o acesso.
                .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2!).ThenInclude(j => j.Time)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1).ThenInclude(j => j.Time)
                .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2!).ThenInclude(j => j.Time)
                // O escudo da dupla-TIME (categoria de times) vem do vínculo dela mesma.
                .Include(p => p.Dupla1).ThenInclude(d => d.Time)
                .Include(p => p.Dupla2).ThenInclude(d => d.Time)
                // O grupo da dupla é o que recorta "meus jogos" na fase de grupos (ver
                // MeuGrupoNaCategoria). Fica explícito de propósito: hoje a projeção carrega
                // os GruposTorneio da categoria logo depois e o fixup do EF preencheria esta
                // navegação de graça — dependência invisível, que some no dia em que aquela
                // consulta virar AsNoTracking ou mudar de lugar, e volta a mostrar a chave
                // inteira sem quebrar teste nenhum.
                .Include(p => p.Dupla1).ThenInclude(d => d.GrupoTorneio)
                .Include(p => p.Dupla2).ThenInclude(d => d.GrupoTorneio)
                .Where(p => p.TorneioId == torneioId);

            var query = doTorneio;

            if (timeFiltroId.HasValue)
            {
                // Vira SQL, não roda em memória: dupla sem parceiro compara contra NULO e
                // simplesmente não casa, que é o resultado certo pro filtro por time.
                query = query.Where(p =>
                    (p.Dupla1.Jogador1.TimeId == timeFiltroId || p.Dupla1.Jogador2!.TimeId == timeFiltroId) ||
                    (p.Dupla2.Jogador1.TimeId == timeFiltroId || p.Dupla2.Jogador2!.TimeId == timeFiltroId)
                );
            }

            if (categoriaFiltroIds != null && categoriaFiltroIds.Length > 0)
            {
                query = query.Where(p => categoriaFiltroIds.Contains(p.CategoriaId));
            }

            var partidas = await query.ToListAsync();

            // A GRADE INTEIRA, pra quem PRECISA dela: a projeção das próximas fases (as quadras
            // ocupadas de todas as categorias decidem a hora de cada prévia), a numeração dentro
            // da fase e a lista de horários do "Definir horário". Uma segunda leitura só quando o
            // SQL recortou — sem filtro as duas listas são a mesma, e o EF devolve as mesmas
            // instâncias nos dois casos (identity map).
            bool recortadaNoSql = timeFiltroId.HasValue || (categoriaFiltroIds != null && categoriaFiltroIds.Length > 0);
            var jogosDoTorneio = recortadaNoSql ? await doTorneio.ToListAsync() : partidas;

            // ⚠️ AS CHAVES AINDA NÃO FORAM APROVADAS: PRA QUEM NÃO ORGANIZA, NÃO EXISTE JOGO
            // (09/09/2026). 🗣️ Felipe, num print de PRODUÇÃO em navegação anônima: *"outro erro
            // grave apareceu as partidas agendadas sem ter aprovado as chaves, cuide isso e nao
            // deixe q nada vaze sem ser publicado"* — e depois: *"nao exiba nada até publicar a
            // chave (desse menu de jogos)"*.
            //
            // 🕳️ O PORTÃO EXISTIA NA PORTA ERRADA. A ação `Jogos` conferia a aprovação desde 22/08;
            // a MESMA lista, embutida na aba "Jogos" do `Details`, só conferia `Status !=
            // "Inscrições Abertas"` — e "Chaves em Aprovação" passa nisso. Porta da frente
            // trancada, porta dos fundos aberta pra qualquer visitante, inclusive deslogado.
            //
            // ⚠️ POR ISSO O PORTÃO MORA AQUI, no método que abastece as DUAS telas, e não numa
            // ação: régua de visibilidade escrita numa ação protege aquela ação, não o dado. E
            // esvazia a lista em vez de sair cedo, pra TODA chave do ViewBag continuar existindo
            // com o valor vazio — a view não precisa saber que houve portão.
            var torneioDaGrade = await _context.Torneios.FindAsync(torneioId);
            bool chaveAindaNaoPublicada = torneioDaGrade != null
                && torneioDaGrade.Status == AprovacaoDeChaves.Pendente
                && !await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0);
            if (chaveAindaNaoPublicada)
            {
                partidas = new List<Partida>();
                jogosDoTorneio = new List<Partida>();
            }
            ViewBag.ChaveAindaNaoPublicada = chaveAindaNaoPublicada;

            // "MEUS JOGOS": a lista inteira de um torneio de 86 jogos não serve pra quem só
            // quer saber a que horas ele joga. Precisa vir ANTES da projeção — os jogos que
            // ainda não existem saem dos que existem, e a corrente parte dos jogos DELE.
            var meuJogadorId = ObterJogadorIdLogado();
            var todasAsPartidas = partidas;
            ViewBag.TenhoJogoAqui = meuJogadorId != null && partidas.Any(p => EstouNesteJogo(p, meuJogadorId.Value));
            ViewBag.SoMeusJogos = soMeusJogos && ViewBag.TenhoJogoAqui;

            if (ViewBag.SoMeusJogos)
                partidas = partidas.Where(p => EstouNesteJogo(p, meuJogadorId!.Value)).ToList();

            // A SEQUÊNCIA POR CLUBE, QUADRA OU FASE (Services/FiltroDeJogos, 10/09/2026). Vem
            // DEPOIS do "meus jogos" e ANTES das três listas, pelo mesmo motivo dele: recorta o
            // que a tela MOSTRA, não o que a projeção das próximas fases e a classificação
            // precisam — essas continuam partindo de `todasAsPartidas`.
            var filtro = sequencia ?? FiltroDeJogos.Nenhum;
            if (filtro.Ativo)
                partidas = partidas.Where(p => filtro.Aceita(sedes, p)).ToList();

            ViewBag.AoVivo = partidas.Where(p => p.Status == "AoVivo").OrderBy(p => p.HorarioInicioReal).ToList();

            // PLACAR AO VIVO NA TELA DE BLOQUEIO: quais desses jogos EU já sigo — precisa vir
            // do servidor, não só de estado no JavaScript, porque o card AO VIVO se REDESENHA
            // sozinho a cada 20s (js/jogos-ao-vivo-atualiza.js): sem isto o botão voltaria a
            // dizer "Seguir" no tique seguinte pra quem já estava seguindo.
            var idsAoVivo = ((List<Partida>)ViewBag.AoVivo).Select(p => p.Id).ToList();
            ViewBag.PartidasQueSigo = meuJogadorId != null && idsAoVivo.Count > 0
                ? (await _context.Set<SeguidorDePartida>()
                    .Where(s => s.JogadorId == meuJogadorId && idsAoVivo.Contains(s.PartidaId))
                    .Select(s => s.PartidaId)
                    .ToListAsync()).ToHashSet()
                : new HashSet<int>();
            // DA MAIS RECENTE FINALIZADA PRA MAIS ANTIGA (Felipe, 11/09/2026). A régua do
            // "quando este jogo aconteceu" é uma só e mora em Services/DuracaoDoJogo — aqui ela
            // parava em `HorarioFimReal ?? HorarioPrevisto`, sem o passo do meio: o jogo que
            // entrou em quadra e teve o placar lançado sem carimbo de fim voltava pro horário do
            // SORTEIO e afundava abaixo de jogos que acabaram antes de ele começar.
            ViewBag.Finalizadas = partidas.Where(p => p.Status == "Finalizada")
                .OrderByDescending(DuracaoDoJogo.Quando).ThenByDescending(p => p.Id).ToList();
            // ⚠️ A FILA SAI DE Services/OrdemNoHorario, E NÃO DE UM `OrderBy(HorarioPrevisto)` SOLTO
            // (10/09/2026). Aquele ordenava só pela hora, sobre uma lista que veio do Postgres SEM
            // `ORDER BY`: dois jogos no mesmo minuto saíam na ordem que o banco quisesse — e ela
            // muda sozinha depois de um UPDATE. 🗣️ *"se tem semifinal 1 e semifinal 2 no mesmo
            // horario, siga a ordem automatica de a 1 vir antes da 2, mas permita q o usuario edite"*.
            // É a MESMA régua que as setas ↑↓ usam pra achar o vizinho: duas contas de "quem vem
            // antes" fariam a seta mover o jogo pra um lugar diferente do que a tela mostrou.
            var chegadas = await ChegadasDoTorneioAsync(torneioId);

            ViewBag.Agendadas = OrdemNoHorario
                .Ordenar(partidas.Where(p => p.Status == "Agendada"), Array.Empty<ProximasFasesDaChave.JogoQueVem>(), chegadas)
                .Select(l => l.Jogo!)
                .ToList();

            // ⚠️ A projeção parte do torneio INTEIRO, não da lista filtrada: a chave de uma
            // categoria só se desenha com todos os jogos dela na mão, e filtrar antes deixaria
            // a projeção montando um quadro que não existe. O recorte vem depois.
            // ⚠️ A PRÉVIA TAMBÉM FICA MUDA: `ProjetarProximasFasesAsync` monta a chave a partir dos
            // GRUPOS lidos direto do banco, e desenharia "1º do Grupo A × 2º do Grupo C" mesmo com
            // a lista de jogos vazia — o desenho do sorteio vazando por outra porta.
            var projetados = chaveAindaNaoPublicada
                ? new List<ProximasFasesDaChave.JogoQueVem>()
                : await ProjetarProximasFasesAsync(torneioId, jogosDoTorneio);

            List<ProximasFasesDaChave.JogoQueVem> previstos = ViewBag.SoMeusJogos
                ? RecortarProjecaoDoJogador(projetados, jogosDoTorneio, meuJogadorId!.Value)
                : projetados;

            // A prévia obedece ao MESMO recorte do jogo real: filtrar por "Semifinal" e ver a
            // Final prevista logo abaixo seria a lista discordando do próprio filtro.
            //
            // ⚠️ A CATEGORIA ENTRA AQUI, e não no `FiltroDeJogos`, porque pro jogo real ela vira
            // SQL lá em cima — e era essa metade faltando que punha a Oitava da 4ª Masculina na
            // tela de quem marcou só a 3ª Feminina. A projeção monta as cadeias a partir das
            // CATEGORIAS do banco, que nenhum `Where` de partida alcança.
            //
            // Prévia sem categoria (projeção antiga, sem Id) sai quando há filtro: não dá pra
            // dizer que ela é da categoria escolhida, e afirmar que é seria o mesmo defeito.
            var categoriasEscolhidas = categoriaFiltroIds ?? Array.Empty<int>();
            ViewBag.JogosQueVem = previstos
                .Where(j => categoriasEscolhidas.Length == 0
                            || (j.CategoriaId is int daPrevia && categoriasEscolhidas.Contains(daPrevia)))
                .Where(j => !filtro.Ativo || filtro.Aceita(sedes, j))
                .ToList();

            // ⚠️ A PROJEÇÃO INTEIRA, PRA QUEM CASA POR ÍNDICE (10/09/2026). A aba CHAVES do
            // `Details` desenha o quadro previsto lendo esta lista e parseando a vaga pela
            // POSIÇÃO dentro da fase (`daFase[i]`) — os dois saem do mesmo motor, na mesma
            // ordem. Uma lista recortada faz a Semifinal 2 aparecer na vaga da Semifinal 1: o
            // quadro mostrando confronto que não existe.
            //
            // Isto JÁ ACONTECIA com o "meus jogos", que recorta a mesma lista desde 09/09 — o
            // filtro por clube/quadra/fase só tornou frequente o que era raro. Por isso a aba
            // Chaves passou a ler daqui, e não de `JogosQueVem`: aquela é a lista da ABA JOGOS,
            // e é dela que os filtros são donos.
            ViewBag.ProjecaoCompleta = projetados;

            // ⚠️ O QUE A TELA OFERECE E O QUE AS OUTRAS ABAS LEEM SAI DA GRADE INTEIRA DO
            // TORNEIO, e não da lista da tela. `todasAsPartidas` parece a grade inteira e não é:
            // o filtro de time e o de categoria viram SQL lá em cima, antes de qualquer lista
            // existir. Montar as opções em cima dela faz o select perder justamente a opção que
            // está ligada (marcar uma categoria de grupos apagava "Quartas de Final" do select,
            // com o faseFiltro=Quartas ainda valendo) e o número da fase renumerar.
            //
            // Passa pelo MESMO portão da chave não aprovada: sem ele, o select de quadras
            // mostraria a grade não publicada a visitante deslogado (Regra 0).
            var gradeDoTorneio = chaveAindaNaoPublicada
                ? new List<(int Id, int CategoriaId, string Fase, string? NomeQuadra, string Status, int? NumeroNaFase)>()
                : (await _context.Partidas.AsNoTracking()
                        .Where(p => p.TorneioId == torneioId)
                        .Select(p => new { p.Id, p.CategoriaId, p.Fase, p.NomeQuadra, p.Status, p.NumeroNaFase })
                        .ToListAsync())
                    .Select(p => (p.Id, p.CategoriaId, p.Fase, p.NomeQuadra, p.Status, p.NumeroNaFase))
                    .ToList();

            ViewBag.FiltroDeJogos = filtro;
            ViewBag.ClubesDoTorneio = sedes.MaisDeUmClube ? sedes.Clubes : Array.Empty<(int Id, string Nome)>();
            ViewBag.FasesDoTorneio = FiltroDeJogos.FasesParaEscolher(
                gradeDoTorneio.Select(p => p.Fase).Concat(projetados.Select(j => j.Fase)));

            // ⚠️ AS QUADRAS DO FILTRO SÃO AS QUE ALGUM JOGO USA — e não `QuadrasDoTorneio`, que
            // completa pelo CADASTRO quando os jogos não têm quadra (ver NomesDeQuadra). No
            // torneio POR ORDEM o motor apaga a quadra de todo jogo de propósito
            // (OrdemDeLiberacao.ApagarAsQuadras), então aquela lista vinha cheia e QUALQUER
            // escolha esvaziava a tela — o filtro quebrado justamente no torneio do Er, que é o
            // que originou o pedido. Sem quadra em jogo nenhum, o select não aparece.
            ViewBag.QuadrasParaFiltrar = gradeDoTorneio
                .Select(p => (p.NomeQuadra ?? "").Trim())
                .Where(q => q.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(q => q, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            // ⚠️ QUANTOS JOGOS O "RECALCULAR HORÁRIOS" REALMENTE REFAZ. O aviso vermelho dele
            // contava a lista da TELA: com o filtro no Radar ele prometia refazer "11 jogos" e
            // refazia os 88 do torneio. Diálogo de ação destrutiva que mente sobre o tamanho do
            // estrago é o defeito que os PRs #123 e #125 foram escritos pra evitar.
            ViewBag.AgendadasNoTorneio = gradeDoTorneio.Count(p => p.Status == "Agendada");

            // Só times que de fato jogam ESTE torneio — a lista vinha com todos os times
            // do sistema, e a tela esconde o filtro quando ela é vazia.
            var timesDoTorneio = await _context.Times
                .Where(t => _context.Partidas.Any(p => p.TorneioId == torneioId &&
                    (p.Dupla1.Jogador1.TimeId == t.Id || p.Dupla1.Jogador2!.TimeId == t.Id ||
                     p.Dupla2.Jogador1.TimeId == t.Id || p.Dupla2.Jogador2!.TimeId == t.Id)))
                .OrderBy(t => t.Nome)
                .ToListAsync();
            ViewBag.Times = new SelectList(timesDoTorneio, "Id", "Nome", timeFiltroId);
            ViewBag.TimeAtual = timeFiltroId;
            var categoriasDoTorneio = await _context.Categorias.Where(c => c.TorneioId == torneioId).OrderBy(c => c.Nome).ToListAsync();
            ViewBag.CategoriasDoTorneio = categoriasDoTorneio;
            ViewBag.CategoriaFiltroAtual = categoriaFiltroIds ?? Array.Empty<int>();

            // As quadras que o torneio usa — é a lista do "mudar de quadra". Vem dos JOGOS e
            // só na falta deles do cadastro, pelo mesmo motivo de sempre: renomear o cadastro
            // depois do sorteio não reescreve os jogos (ver QuadrasEmUsoAsync).
            ViewBag.QuadrasDoTorneio = await QuadrasEmUsoAsync(torneioId);

            // No Americano a classificação É o placar do torneio — quem somou mais games.
            // Ela morava numa página separada, sem botão de voltar; agora é uma aba aqui,
            // ao lado de Ao Vivo, que é onde o pessoal já está olhando.
            var torneioDaTela = await _context.Torneios.FindAsync(torneioId);

            // O TETO DE GAMES DE CADA JOGO AO VIVO, calculado aqui e entregue pronto pra tela
            // (21/08/2026, pedido do Felipe: "está permitindo marcar mais do que 9 num torneio
            // que é até 9"). O `max` do input era 99 cravado.
            //
            // ⚠️ O CÁLCULO NÃO PODE IR PRA VIEW nem pro JavaScript: a régua tem soma × "até",
            // o desempate do "vencer por dois" e teto POR LADO (Services/FormatoDaPartida) —
            // é a régua que existe justamente porque o `limiteGames: 9` já viveu cravado no JS.
            // Aqui só se PERGUNTA a ela. O servidor continua sendo a palavra final no POST.
            var tetos = new Dictionary<int, (int Lado1, int Lado2)>();

            // E, no mesmo passeio, QUEM JÁ VENCEU cada jogo — 1, 2 ou 0 pra "ainda tem jogo"
            // (11/09/2026, Felipe num print de um 8 x 6 em quadra: "pq q esse aqui ta o numero
            // verde se o jogo n terminou?"). O verde do card era `games1 > games2` escrito no
            // Razor, então qualquer vantagem pintava de lime — o mesmo lime que no card
            // finalizado significa "venceu".
            //
            // ⚠️ Pelo mesmo motivo do teto, a conta NÃO pode ir pra view nem pro JavaScript:
            // "decidido" tem soma × "até" e o desempate do "vencer por dois". Aqui só se
            // PERGUNTA (Services/QuemVenceu.LadoJaDecidido).
            var vencedores = new Dictionary<int, int>();

            // E o FORMATO de cada jogo ao vivo, inteiro. É o que permite ao card perguntar
            // "este jogo está em tie-break?" (Services/TieBreakDoJogo, 12/09/2026) sem que a
            // view conheça número nenhum: ela recebe o formato da FASE e pergunta à régua.
            // Mesmo motivo do teto e do vencedor — quem responde sobre formato é o servidor.
            var formatos = new Dictionary<int, FormatoDaPartida.Formato>();
            if (torneioDaTela != null)
            {
                foreach (var p in (List<Partida>)ViewBag.AoVivo)
                {
                    var f = FormatoDaPartida.De(torneioDaTela, p);
                    int g1 = p.GamesDupla1 ?? 0, g2 = p.GamesDupla2 ?? 0;
                    tetos[p.Id] = (FormatoDaPartida.TetoDoLado(f, g1, g2), FormatoDaPartida.TetoDoLado(f, g2, g1));
                    vencedores[p.Id] = QuemVenceu.LadoJaDecidido(f, p.SetsDupla1, p.SetsDupla2, g1, g2) ?? 0;
                    formatos[p.Id] = f;
                }
            }
            ViewBag.TetoDeGames = tetos;
            ViewBag.VencedorNoPlacar = vencedores;
            ViewBag.FormatoDoJogo = formatos;

            // Quem organiza vê os botões de mexer no jogo ("colocar no ar", editar placar).
            // Fica FORA do if do Americano de propósito: nasceu lá dentro, quando só o
            // desempate precisava dele, e o resultado era que num torneio de duplas — a
            // maioria — a flag nem existia, e o organizador não via botão nenhum.
            // O MARCADOR vê os mesmos botões: tudo que esta flag liga na tela de jogos
            // (colocar no ar, placar, W.O., trocar quadra/horário, refazer grade, salvar em
            // lote) é exatamente o trabalho dele — e cada POST confere de novo no servidor.
            ViewBag.EhOrganizador = await PodeOperarODiaDeJogoAsync(torneioId, ObterJogadorIdLogado() ?? 0);

            // ⚠️ MESMA PESSOA EM DOIS JOGOS, NA CARA DE QUEM ORGANIZA (22/11/2026, Wallau). O horário
            // prometido de uma eliminatória não se mexe mais quando ela nasce com alguém que já está
            // em outro jogo no mesmo minuto (ver RoboDoChaveamento.AgendarNaGradeAsync) — decisão do
            // Felipe: *"manter e avisar"*. O aviso é este: a mesma régua do "Conferir a grade", só
            // com os jogos que ainda não acabaram (conflito de jogo encerrado é história).
            ViewBag.PessoasEmDoisJogos = ViewBag.EhOrganizador == true
                ? await PessoasEmDoisJogosAsync(torneioId)
                : new List<string>();
            // E a POSSIBILIDADE, antes de virar conflito: quem pode cair em duas eliminatórias de
            // categorias diferentes no mesmo horário (22/11/2026). Mostrado na aprovação da chave,
            // na aba Jogos e no Conferir a grade (_EliminatoriasNoMesmoHorario).
            ViewBag.EliminatoriasNoMesmoHorario = ViewBag.EhOrganizador == true
                ? await EliminatoriasNoMesmoHorarioAsync(torneioId, jogosDoTorneio, projetados)
                : new List<string>();

            // Chave pública = grade travada: a lista de jogos esconde o "Ajustar horários" (o
            // servidor recusa de qualquer jeito — ver RefazerGrade/AjustarHorarios).
            ViewBag.ChavePublicadaDoTorneio = torneioDaGrade != null && AprovacaoDeChaves.ChavePublicada(torneioDaGrade);

            // O CHECK-IN LIGADO? É o que decide se a linha do jogo ganha a bolinha de presença do
            // lado de cada dupla (12/09/2026, _JogoEmLinha). Torneio que desligou a chamada não
            // ganha bolinha nenhuma — oferecer o botão e recusar o clique depois é fazer o
            // organizador descobrir a regra pelo erro, o mesmo raciocínio do "recalcular horários"
            // logo abaixo.
            ViewBag.UsaCheckIn = torneioDaTela?.UsaCheckIn == true;

            // A MESMA leitura que ordenou a lista lá em cima — não uma segunda consulta. Ver
            // ChegadasDoTorneioAsync pro motivo de a guarda de organizador ter saído daqui.
            ViewBag.ChegadasNoTorneio = chegadas;

            // Torneio por ordem de liberação não tem horário pra recalcular — o servidor já
            // recusava, mas só DEPOIS do clique, e a recusa voltava como faixa vermelha em cima
            // da tela. Oferecer o botão e negá-lo em seguida é fazer o organizador descobrir a
            // regra pelo erro.
            ViewBag.SemHorarioPrevisto = torneioDaTela?.SemHorarioPrevisto == true;

            // OS HORÁRIOS QUE O "DEFINIR HORÁRIO" OFERECE (10/09/2026, Services/HorariosDaGrade).
            // 🗣️ *"ao alterar o horario, deixe para que fique mais facil seguindo a ordem padrão do
            // jogo (nesse torneio é de 50 em 50 min)"* — em vez de um relógio em branco, a lista
            // dos horários que este torneio usa, com quantas quadras sobram em cada um.
            //
            // ⚠️ DO TORNEIO INTEIRO (`jogosDoTorneio`), e não da lista filtrada da tela: o modal é
            // um só e serve qualquer linha, e a ocupação de um horário conta os jogos de TODAS as
            // categorias — contar só as que passaram no filtro diria "3 quadras livres" onde não
            // há nenhuma. Os horários das prévias entram por `tambem`: elas têm hora, são
            // remarcáveis, e não são jogo no banco.
            ViewBag.SlotsDaGrade = torneioDaTela == null
                ? new List<HorariosDaGrade.Slot>()
                : HorariosDaGrade.Montar(torneioDaTela, jogosDoTorneio, sedes,
                    projetados.Select(j => j.Horario));

            if (torneioDaTela?.Formato == FormatoDoTorneio.Americano)
            {
                // ⚠️ Sai da montagem compartilhada, e NÃO da lista `partidas` desta tela: ela
                // já veio filtrada (por time, por categoria, por "só meus jogos"), e a
                // classificação calculada em cima de um recorte é a classificação de outro
                // torneio. Além disso a conta é POR GRUPO — ver ClassificacaoDoAmericano.
                ViewBag.ClassificacaoAmericano = await MontarClassificacaoAmericanaAsync(torneioId);

                // O botão "montar o desempate" é só do organizador; o jogador vê o aviso.
                ViewBag.DesempateAmericano = torneioDaTela.DesempateAmericano;
            }
            else if (torneioDaTela?.Formato == "AmericanoDuplas")
            {
                // No Americano de DUPLAS a conta é por dupla — a dupla é fixa, então quem
                // soma games é ela (Services/TabelaDoAmericanoDeDuplas).
                //
                // ⚠️ `todasAsPartidas`, e não a lista da tela: quem APARECE na tabela é a grade
                // inteira (a dupla existe desde o sorteio, zerada), e a lista `partidas` já veio
                // filtrada por time/categoria/"só meus jogos" — a classificação de um recorte é
                // a classificação de outro torneio.
                var doAmericano = todasAsPartidas.Where(p => p.Fase.StartsWith("Americano")).ToList();
                var finalizadas = doAmericano.Where(p => p.Status == "Finalizada");

                ViewBag.ClassificacaoAmericanoDuplas = categoriasDoTorneio.ToDictionary(
                    c => c.Nome,
                    c => TabelaDoAmericanoDeDuplas.Montar(
                        finalizadas.Where(p => p.CategoriaId == c.Id),
                        doAmericano.Where(p => p.CategoriaId == c.Id)
                            .SelectMany(p => new[] { p.Dupla1, p.Dupla2 })
                            .Where(d => d != null)));

                ViewBag.DesempateAmericano = torneioDaTela.DesempateAmericano;
            }

            // PALPITÔMETRO: resumo de votos de cada partida exibida, num único lote.
            int? meuId = User.Identity?.IsAuthenticated == true
                ? int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)
                : null;
            ViewBag.MeuId = meuId;
            ViewBag.Palpites = await _palpites.ObterResumosAsync(partidas.Select(p => p.Id), meuId);

            // REAÇÕES COM EMOJI (12/09/2026): as reações de cada jogo da tela, no MESMO
            // desenho de lote do palpitômetro logo acima. 🗣️ *"a cada jogo, permita a pessoa
            // 'reagir'"* — e "a cada jogo" nesta lista são 97 cartões: perguntar jogo a jogo
            // é como uma tela vira 97 idas ao banco.
            ViewBag.Reacoes = await _reacoes.ObterResumosAsync(partidas.Select(p => p.Id), meuId);

            // QUEM MARCA PLACAR: a escolha do organizador (Services/QuemMarcaOPlacar) chega
            // às listas pra desenhar o lápis de quem a régua liberar — e cada POST confere
            // tudo de novo no servidor (PartidasController). "Sou inscrito?" só é perguntado
            // ao banco no modo Inscritos, que é o único em que a resposta muda algo; nos
            // outros a régua da view decide por MeuId e pelas duplas já carregadas.
            // ONDE O PALPITÔMETRO VALE (14/09/2026, Services/AlcanceDoPalpitometro): a escolha
            // do organizador chega às listas pra que a categoria de fora não desenhe o bloco.
            // Uma vez só, aqui, porque é este método que abastece as DUAS telas que mostram jogo
            // (Details e Jogos) — e quem recusa o voto é o PalpiteService, no servidor.
            ViewBag.PalpitometroEm = AlcanceDoPalpitometro.Normalizar(torneioDaTela?.PalpitometroEm);

            // E O QUE QUEM OLHA ESCOLHEU VER (14/09/2026, Services/PreferenciaDoPalpitometro).
            // Só SUBTRAI do alcance acima; visitante deslogado recebe o padrão, que é ver tudo.
            var euEOPalpitometro = await PreferenciaDoPalpitometro.DeAsync(_context, ObterJogadorIdLogado());
            ViewBag.VerPalpitometro = euEOPalpitometro.VerPalpitometro;
            // E O QUE O ORGANIZADOR ESCONDEU (21/11/2026, Torneio.OcultarQuemPalpitou): com a opção
            // ligada, o "ver quem votou" some pra quem não organiza. Quem recusa de verdade é o
            // PartidasController.VerVotos — aqui só não se desenha um botão que daria 403.
            ViewBag.SouAdminDaPlataforma = ObterJogadorIdLogado() is int quemOlha
                && await _context.Jogadores.AnyAsync(j => j.Id == quemOlha && (j.IsAdminRaiz || j.IsAdminGeral));
            ViewBag.VerQuemPalpitou = euEOPalpitometro.VerQuemPalpitou
                && (torneioDaTela?.OcultarQuemPalpitou != true || await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0));

            ViewBag.QuemMarcaPlacar = torneioDaTela?.QuemMarcaPlacar;
            ViewBag.EhInscritoDoTorneio = meuId != null
                && torneioDaTela?.QuemMarcaPlacar == QuemMarcaOPlacar.Inscritos
                && (await _context.Duplas.AnyAsync(d =>
                        d.Categoria.TorneioId == torneioId && !d.EmListaDeEspera
                        && (d.Jogador1Id == meuId || d.Jogador2Id == meuId))
                    || await _context.InscricoesAmericanas.AnyAsync(i =>
                        i.Categoria.TorneioId == torneioId && !i.EmListaDeEspera
                        && i.JogadorId == meuId)
                    || await _context.Jogadores.AnyAsync(j => j.Id == meuId && j.IsAssistente));


            // O NÚMERO de cada jogo dentro da fase dele ("Quartas de Final 2"). Os jogos que
            // ainda vão acontecer se descrevem citando esse número ("Vencedor Quartas de
            // Final 2"), e sem ele na etiqueta do jogo REAL a referência apontaria pro nada.
            //
            // A ordem é a de Id — a mesma que o avanço de verdade usa pra parear vencedores, e a
            // mesma chave da reserva de horário (Services/ReservasDeHorario).
            //
            // ⚠️ A GRADE INTEIRA, e não a lista da tela nem `todasAsPartidas`: a Semifinal 2
            // continua sendo a 2 quando a Semifinal 1 sumiu por QUALQUER filtro. `todasAsPartidas`
            // não serve porque o filtro de TIME já a recortou em SQL, e ele tira jogos de dentro
            // da mesma categoria e fase — que é exatamente o que renumera.
            // ⚠️ COM O NÚMERO GRAVADO (14/11/2026): pela sobrecarga sem ele a lista numerava por
            // Id, e a abertura que nasce fora de ordem trocava "Quartas 1" e "Quartas 2" na tela.
            ViewBag.NumeroNaFase = ReservasDeHorario.NumeroNaFase(
                gradeDoTorneio.Select(p => (p.Id, p.CategoriaId, p.Fase, p.NumeroNaFase)));
        }
    }
}
