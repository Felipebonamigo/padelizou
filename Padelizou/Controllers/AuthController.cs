using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using System.Net;
using System.Security.Claims;

namespace padelizou.Controllers
{
    public class AuthController : Controller
    {
        private readonly DbPadelContext _context;
        private readonly IWebHostEnvironment _env;
        private readonly IPasswordHasher<Jogador> _passwordHasher;
        private readonly IEstatisticasService _estatisticas;
        private readonly IEmailService _email;
        private readonly ILogger<AuthController> _logger;
        private readonly SuporteSettings _suporte;
        private readonly TravaDeEntrada _trava;
        private readonly IConsultaDeCep _cep;
        private readonly PorteiroDaEntrada _porteiroDaEntrada;

        public AuthController(DbPadelContext context, IWebHostEnvironment env, IPasswordHasher<Jogador> passwordHasher, IEstatisticasService estatisticas, IEmailService email, ILogger<AuthController> logger, IOptions<SuporteSettings> suporte, TravaDeEntrada trava, IConsultaDeCep cep, PorteiroDaEntrada porteiroDaEntrada)
        {
            _cep = cep;
            _porteiroDaEntrada = porteiroDaEntrada;
            _context = context;
            _env = env;
            _passwordHasher = passwordHasher;
            _estatisticas = estatisticas;
            _email = email;
            _logger = logger;
            _suporte = suporte.Value;
            _trava = trava;
        }

        // Salva a foto e devolve o caminho, ou null se não deu.
        //
        // Nunca lança: a foto é opcional, e derrubar o cadastro por causa dela custa caro —
        // a pessoa preenche um formulário longo, escolhe a foto e recebe "Ops! Algo deu
        // errado", perdendo tudo. Foi exatamente o que aconteceu quando a pasta de uploads
        // do dev estava sem permissão de escrita.
        private Task<ResultadoDaImagem> SalvarFotoPerfilAsync(IFormFile? foto) =>
            ImagemEnviada.SalvarAsync(foto, _env.WebRootPath, "fotos-perfil", FormatoDeImagem.FotoPerfil, _logger);

        // Sugestão, bug ou crítica: aberto pra qualquer visitante, inclusive deslogado —
        // no beta, boa parte dos problemas acontece justamente antes de conseguir entrar.
        [AllowAnonymous]
        [HttpGet]
        public IActionResult ReportarProblema()
        {
            return View();
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(TravaDeEntrada.PoliticaPorIp)]
        public async Task<IActionResult> ReportarProblema(string mensagem, string? tipo, string? contato)
        {
            if (string.IsNullOrWhiteSpace(mensagem))
            {
                ViewBag.Erro = "Escreva sua mensagem antes de enviar.";
                return View();
            }

            var rotulo = tipo switch
            {
                "Sugestão" or "Bug" or "Crítica" => tipo,
                _ => "Mensagem",
            };

            // Quem está logado a gente já sabe quem é; quem não está pode deixar um contato.
            var jogador = User.Identity?.IsAuthenticated == true
                ? await _context.Jogadores.FindAsync(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!))
                : null;

            var quem = jogador != null
                ? $"{jogador.ComoChamar} ({jogador.Email})"
                : string.IsNullOrWhiteSpace(contato) ? "visitante não identificado" : contato.Trim();

            // E-mail é a cópia de segurança: se a pessoa desistir no WhatsApp, o relato não
            // se perde. Falha de envio não pode travar o encaminhamento.
            try
            {
                var corpo = $@"
                    <p><strong>{rotulo}</strong> de {System.Net.WebUtility.HtmlEncode(quem)}</p>
                    <p>{System.Net.WebUtility.HtmlEncode(mensagem).Replace("\n", "<br/>")}</p>";
                await _email.EnviarAsync(_suporte.Email, "Padelizou", $"[{rotulo}] Padelizou — {quem}", corpo);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Não consegui mandar o e-mail de feedback — seguindo pro WhatsApp.");
            }

            // Encaminha pro WhatsApp com tudo já digitado: é só apertar enviar.
            var texto = $"*{rotulo} — Padelizou*\n\nDe: {quem}\n\n{mensagem}";
            return Redirect(WhatsAppLinkHelper.GerarLink(_suporte.WhatsApp, texto));
        }

        [HttpGet]
        // returnUrl: quem foi mandado pra cá por uma tela que exige login (a inscrição no
        // torneio, por exemplo) volta pra ela depois de entrar. Sem isso a pessoa caía no
        // perfil e tinha que achar o torneio de novo — no meio de uma inscrição, é o
        // suficiente pra desistir.
        //
        // Na falta dele, vale de onde a pessoa VEIO (Referer). O botão "Entrar" da barra —
        // por onde quase todo mundo entra, e o único caminho fácil no celular — nunca mandou
        // returnUrl: a pessoa olhava um torneio, tocava em Entrar e caía no perfil. Resolver
        // aqui cobre os links que existem hoje e os que alguém escrever amanhã sem lembrar.
        public IActionResult Login(string? returnUrl)
        {
            ViewBag.ReturnUrl = VoltarDepoisDoLogin.DeOndeVeio(
                returnUrl, Request.Headers.Referer.ToString(), Request.Host.Value);
            return View();
        }

        // Pra onde o ASP.NET Core manda quem tomou Forbid() — está apontado em Program.cs
        // (AccessDeniedPath) desde sempre, mas a ação nunca existiu: TODO acesso recusado no
        // site inteiro caía num 404. "Página não encontrada" faz a pessoa achar que o link
        // quebrou e insistir, quando o que houve foi falta de permissão.
        [AllowAnonymous]
        [HttpGet]
        public IActionResult AcessoNegado() => View();

        // ── Esqueci minha senha ───────────────────────────────────────────────────────────
        [AllowAnonymous]
        [HttpGet]
        public IActionResult EsqueciSenha() => View();

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(TravaDeEntrada.PoliticaPorIp)]
        public async Task<IActionResult> EsqueciSenha(string email)
        {
            // Aceita CPF também, além de e-mail e login (ver BuscaJogador.ParaRecuperarSenhaAsync).
            var jogador = await BuscaJogador.ParaRecuperarSenhaAsync(_context, email);

            // POR QUE ela não entra. As quatro respostas moram em Services/DiagnosticoDeAcesso,
            // e não em três `if` aqui dentro: a tela do admin (/Admin/Acesso) faz a MESMA leitura
            // pra dizer ao Felipe o que responder no WhatsApp, e com a regra escrita nos dois
            // lugares o site e o painel passariam a discordar sobre a mesma conta.
            //
            // A conta EXCLUÍDA é quem mais depende disso: ela cai na resposta uniforme junto com
            // "não existe", porque a exclusão é a única outra coisa no sistema que zera o
            // SenhaHash — na ordem errada ela leria como pré-cadastro, e quem pediu pra sair
            // reapareceria numa tela dizendo o que fazer pra voltar.
            var situacao = DiagnosticoDeAcesso.De(jogador);

            // PRÉ-CADASTRO: a conta existe, com o histórico de torneios dentro, mas nunca teve
            // senha — não há o que recuperar. Dizer "link a caminho" aqui era o pior desfecho
            // possível, porque manda a pessoa esperar (e depois procurar no spam) um e-mail que
            // nunca foi gerado, quando o que falta é CRIAR a conta com aquele mesmo CPF — e o
            // Cadastro reivindica a linha existente, com o histórico junto.
            //
            // ⚠️ Este ramo ROMPE de propósito a resposta uniforme do resto da ação (decisão do
            // Felipe em 17/08/2026). O que ele conta — "esse CPF está na base e ainda não tem
            // senha" — o formulário de cadastro já contava, porque lá o CPF com senha é recusado
            // e o CPF sem senha passa. Não é um vazamento novo: é o mesmo fato, dito na tela
            // onde a pessoa está parada.
            if (situacao == SituacaoDeAcesso.PreCadastro)
            {
                ViewBag.PrecisaCriarConta = true;
                return View();
            }

            // Tem senha, mas não tem e-mail pra onde mandar o link. Acontece com quem assumiu um
            // pré-cadastro sem preencher e-mail, e é um beco sem saída de verdade — a única saída
            // é falar com a gente. Sem este ramo, a pessoa via a caixa verde e ia caçar no spam
            // um e-mail que não tinha destinatário.
            if (situacao == SituacaoDeAcesso.SemEmail)
            {
                ViewBag.SemEmail = true;
                return View();
            }

            // O `jogador != null` é redundante com a situação — PodeRecuperar só sai de conta que
            // existe — mas é o que o compilador precisa pra soltar o `jogador.Email` abaixo.
            if (situacao == SituacaoDeAcesso.PodeRecuperar && jogador != null)
            {
                RecuperacaoSenha.Emitir(jogador, DateTime.Now);
                await _context.SaveChangesAsync();

                var link = Url.Action("RedefinirSenha", "Auth",
                    new { token = jogador.TokenRecuperacao }, Request.Scheme);

                try
                {
                    await _email.EnviarAsync(jogador.Email!, jogador.Nome, "Recuperar senha - Padelizou",
                        $@"<p>Olá {WebUtility.HtmlEncode(jogador.ComoChamar)},</p>
                           <p>Clique no link abaixo pra criar uma senha nova. Ele vale por 1 hora:</p>
                           <p><a href=""{link}"">Criar nova senha</a></p>
                           <p>Se não foi você que pediu, ignore este e-mail — sua senha continua a mesma.</p>");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Falha ao enviar e-mail de recuperação de senha.");
                }
            }

            // Mesma resposta com ou sem conta: dizer "esse e-mail não existe" entregaria de
            // graça quem está cadastrado no site. Continua valendo pra TODA conta recuperável —
            // os dois ramos acima são estados em que não existe recuperação nenhuma pra fazer,
            // e calar sobre eles não protegia ninguém: só deixava a pessoa esperando.
            ViewBag.Enviado = true;
            return View();
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> RedefinirSenha(string? token)
        {
            var jogador = await AcharPorTokenAsync(token);
            if (jogador == null)
            {
                ViewBag.Erro = "Esse link expirou ou já foi usado. Peça um novo.";
                return View("EsqueciSenha");
            }

            ViewBag.Token = token;
            return View();
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        [EnableRateLimiting(TravaDeEntrada.PoliticaPorIp)]
        public async Task<IActionResult> RedefinirSenha(string? token, string? senha)
        {
            var jogador = await AcharPorTokenAsync(token);
            if (jogador == null)
            {
                ViewBag.Erro = "Esse link expirou ou já foi usado. Peça um novo.";
                return View("EsqueciSenha");
            }

            var problema = RecuperacaoSenha.ProblemaComASenha(senha);
            if (problema != null)
            {
                ViewBag.Erro = problema;
                ViewBag.Token = token;
                return View();
            }

            jogador.SenhaHash = _passwordHasher.HashPassword(jogador, senha!);
            RecuperacaoSenha.Consumir(jogador);
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = "Senha alterada! Entre com a senha nova.";
            return RedirectToAction("Login");
        }

        private async Task<Jogador?> AcharPorTokenAsync(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            var jogador = await _context.Jogadores.FirstOrDefaultAsync(j => j.TokenRecuperacao == token);
            return jogador != null && RecuperacaoSenha.TokenValido(jogador, token, DateTime.Now) ? jogador : null;
        }

        [HttpPost]
        public async Task<IActionResult> Login(string email, string senha, string? returnUrl = null)
        {
            // O destino tem que sobreviver às recusas: sem isto, errar a senha uma vez apagava
            // a volta e a pessoa terminava no perfil em vez do torneio que ela queria.
            ViewBag.ReturnUrl = returnUrl;

            // Trava de força-bruta POR CONTA, não por IP: no dia de torneio o clube
            // inteiro sai pelo mesmo Wi-Fi, e uma janela por IP trancaria gente legítima
            // na hora errada (ver TravaDeEntrada). Checada ANTES de conferir a senha —
            // conta trancada recusa até a senha certa, senão a trava não trava nada.
            if (_trava.Bloqueada(email, DateTime.Now))
            {
                ViewBag.Erro = "Muitas tentativas seguidas. Espere alguns minutos e tente de novo.";
                return View();
            }

            // Aceita e-mail OU login, sem diferenciar maiúsculas (ver BuscaJogador).
            // Antes só o e-mail servia, e exato — quem se cadastrou com login nunca
            // conseguia entrar por ele.
            var jogador = await BuscaJogador.PorIdentificadorAsync(_context, email);

            if (jogador == null || string.IsNullOrEmpty(jogador.SenhaHash) ||
                _passwordHasher.VerifyHashedPassword(jogador, jogador.SenhaHash, senha) == PasswordVerificationResult.Failed)
            {
                _trava.RegistrarFalha(email, DateTime.Now);
                ViewBag.Erro = "Login ou senha incorretos.";
                return View();
            }

            // A senha estava certa — e mesmo assim esta conta pode não ser DESTE ambiente.
            //
            // Fica DEPOIS da conferência da senha de propósito: antes dela, a tela responderia
            // "esta conta não entra aqui" pra quem só digitou um e-mail, e viraria uma máquina
            // de descobrir quem tem acesso ao ambiente sem precisar de senha nenhuma.
            //
            // Não zera a trava de força-bruta junto: quem não entra aqui não tem por que
            // ganhar tentativas de volta.
            if (!_porteiroDaEntrada.PodeEntrar(jogador))
            {
                _logger.LogWarning("Entrada restrita: {Identificador} tem a senha certa, mas não está em Entrada:SoEstas.", email);
                ViewBag.Erro = "Este é um ambiente restrito, e esta conta não tem acesso a ele.";
                return View();
            }

            _trava.Zerar(email);
            var claims = IdentidadeJogador.ClaimsDe(jogador);

            var identidade = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identidade);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
                SessaoDoJogador.Propriedades());

            // Volta pra tela em que a pessoa estava; sem destino, o INÍCIO — e não o perfil.
            // Quem acabou de entrar quer continuar o que estava fazendo, não ver as próprias
            // estatísticas; no celular, cair no perfil significa rolar tudo de novo pra achar
            // o torneio que estava aberto.
            //
            // IsLocalUrl fica: é o que impede o login de virar trampolim pra outro site — o
            // returnUrl vem da barra de endereços, e "entre aqui e você cai lá" é golpe
            // clássico. VoltarDepoisDoLogin.Destino já filtra, e os dois juntos não doem.
            var destino = VoltarDepoisDoLogin.Destino(returnUrl);
            if (Url.IsLocalUrl(destino)) return LocalRedirect(destino);

            return RedirectToAction("Index", "Home");
        }

        // 3. TELA DE PERFIL (Só entra se estiver logado!)
        [Authorize]
        public async Task<IActionResult> Perfil()
        {
            // Pega o ID do cara que está logado no cookie. O `!` vale porque a ação é [Authorize]
            // e quem emite o cookie é o ClaimsDe() aqui do lado, que sempre grava o identificador.
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            // Busca os dados dele e os grupos que ele participa
            var jogador = await _context.Jogadores
                .FirstOrDefaultAsync(j => j.Id == jogadorId);

            if (jogador == null) return NotFound();

            ViewBag.MeusGrupos = await _context.JogadoresGrupo
                .Include(jg => jg.GrupoPrivado)
                .Where(jg => jg.JogadorId == jogadorId)
                .OrderByDescending(jg => jg.PontuacaoInterna)
                .ToListAsync();

            // Resumo de torneios (vitórias/derrotas/vezes campeão) pro dashboard não depender de
            // ir até Jogadores/Perfil só pra ver esses números.
            ViewBag.Resumo = await _estatisticas.ObterResumoJogadorAsync(jogadorId);
            ViewBag.Destaques = await _estatisticas.ObterDestaquesAsync(jogadorId);
            ViewBag.Evolucao = await _estatisticas.ObterEvolucaoJogadorAsync(jogadorId);
            ViewBag.Onboarding = await _estatisticas.ObterOnboardingAsync(jogadorId);

            // O botão "Minha evolução" só existe pra quem tem ficha LIBERADA por um professor.
            // Mostrar sempre mandaria quem nunca fez aula numa tela vazia — e quem tem aula
            // mas cuja ficha o professor não liberou descobriria que ela existe.
            ViewBag.TenhoAvaliacao = await _context.AvaliacoesDeAluno
                .AnyAsync(a => a.AlunoId == jogadorId && a.VisivelParaAluno);
            ViewBag.HistoricoTorneios = await _context.Duplas
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .Where(d => d.Jogador1Id == jogadorId || d.Jogador2Id == jogadorId)
                .OrderByDescending(d => d.Categoria.Torneio.DataInicio)
                .Take(5)
                .ToListAsync();

            ViewBag.Recebidos = await RecebidosNoPerfilAsync(jogadorId);

            // Os dois números da rede, pro card "Quem te segue". Contados no banco: carregar
            // as duas listas inteiras pra tirar o .Count seria puxar o mundo pra mostrar dois
            // números — a lista completa tem tela própria (Jogadores/Rede).
            ViewBag.QuantosSeguidores = await _context.SeguidoresJogador.CountAsync(s => s.SeguidoId == jogadorId);
            ViewBag.QuantosSeguindo = await _context.SeguidoresJogador.CountAsync(s => s.SeguidorId == jogadorId);

            // Clubes que ele é dono ou administrador — pra linkar direto na tela de gerenciar.
            var clubesAdministrados = await _context.ClubeAdministradores
                .Include(a => a.Clube)
                .Where(a => a.JogadorId == jogadorId)
                .Select(a => a.Clube)
                .ToListAsync();
            var clubesDono = await _context.Clubes.Where(c => c.DonoId == jogadorId).ToListAsync();
            ViewBag.MeusClubes = clubesDono.Concat(clubesAdministrados).DistinctBy(c => c.Id).ToList();

            return View(jogador);
        }

        // Quantos elogios e comentários o card do painel mostra antes do "ver todos". É um
        // resumo, não o mural: a lista completa mora no perfil público, que é onde ela já
        // existia e onde dá pra apagar comentário.
        private const int RecebidosNoCard = 5;

        // ELOGIOS E COMENTÁRIOS RECEBIDOS, COM O NOME DE QUEM FEZ.
        //
        // ⚠️ Aqui NÃO se agrega por tipo, e é essa a diferença pro perfil público: lá o
        // interesse é "como essa pessoa joga" (3× Boa Bandeja), aqui é "quem falou de mim".
        // Agregado, o nome de quem elogiou desaparecia — e era justamente o que faltava.
        private async Task<RecebidosNoPerfilVM> RecebidosNoPerfilAsync(int jogadorId)
        {
            // ⚠️ O filtro pelo catálogo entra na CONSULTA, não só na exibição: sem ele, um
            // código que saísse do catálogo continuaria no total e a tela diria "e mais 1
            // elogio" que ela nunca vai desenhar. O que não aparece não conta.
            var codigosValidos = CatalogoElogios.Todos.Select(t => t.Codigo).ToList();

            var elogios = await _context.Elogios
                .Where(e => e.ParaJogadorId == jogadorId && codigosValidos.Contains(e.Tipo))
                .OrderByDescending(e => e.CriadoEm).ThenByDescending(e => e.Id)
                .Take(RecebidosNoCard)
                .Select(e => new
                {
                    e.DeJogadorId,
                    e.DeJogador.Nome,
                    e.DeJogador.Apelido,
                    e.DeJogador.FotoPerfil,
                    e.Tipo,
                    e.CriadoEm,
                })
                .ToListAsync();

            var comentarios = await _context.ComentariosPerfil
                .Where(c => c.PerfilId == jogadorId)
                .OrderByDescending(c => c.CriadoEm).ThenByDescending(c => c.Id)
                .Take(RecebidosNoCard)
                .Select(c => new
                {
                    c.AutorId,
                    c.Autor.Nome,
                    c.Autor.Apelido,
                    c.Autor.FotoPerfil,
                    c.Texto,
                    c.CriadoEm,
                })
                .ToListAsync();

            return new RecebidosNoPerfilVM
            {
                // Código fora do catálogo é PULADO em vez de virar uma linha com o código cru
                // na tela ("SmashBom"). Mesma decisão do perfil público.
                Elogios = elogios
                    .Select(e => (Linha: e, Tipo: CatalogoElogios.Obter(e.Tipo)))
                    .Where(x => x.Tipo != null)
                    .Select(x => new ElogioRecebidoVM(
                        x.Linha.DeJogadorId,
                        NomeBonito.ComApelido(x.Linha.Nome, x.Linha.Apelido),
                        x.Linha.FotoPerfil,
                        x.Tipo!.Titulo,
                        x.Tipo.Icone,
                        x.Linha.CriadoEm))
                    .ToList(),
                Comentarios = comentarios
                    .Select(c => new ComentarioRecebidoVM(
                        c.AutorId,
                        NomeBonito.ComApelido(c.Nome, c.Apelido),
                        c.FotoPerfil,
                        c.Texto,
                        c.CriadoEm))
                    .ToList(),
                TotalElogios = await _context.Elogios
                    .CountAsync(e => e.ParaJogadorId == jogadorId && codigosValidos.Contains(e.Tipo)),
                TotalComentarios = await _context.ComentariosPerfil.CountAsync(c => c.PerfilId == jogadorId),
            };
        }

        // 3.1 TELA DE EDITAR PERFIL (dados pessoais — diferente de "Preferências", que é sobre jogo)
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> EditarPerfil()
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var jogador = await _context.Jogadores.FindAsync(jogadorId);
            if (jogador == null) return NotFound();

            await PopularDadosTimeAsync(jogadorId);
            return View(jogador);
        }

        // Dados para a seção "Meu time" do editar perfil: times disponíveis (quem não
        // administra nenhum escolhe da lista), clubes (as sedes, opcionais e mais de uma) e o
        // time que este jogador administra (se houver).
        private async Task PopularDadosTimeAsync(int jogadorId)
        {
            ViewBag.Times = await _context.Times.OrderBy(t => t.Nome).ToListAsync();
            ViewBag.Clubes = await _context.Clubes.ParaEscolher().ToListAsync();

            var meuTime = await MeuTimeAsync(jogadorId);
            ViewBag.MeuTimeDono = meuTime;

            // Quais clubes já são sede — é o que deixa as caixinhas marcadas ao reabrir a
            // tela. Sem isto, salvar o perfil sem tocar na seção apagaria as sedes.
            ViewBag.SedesDoMeuTime = meuTime == null
                ? new List<int>()
                : await _context.TimeSedes.Where(s => s.TimeId == meuTime.Id)
                    .Select(s => s.ClubeId).ToListAsync();
        }

        // O time que este jogador administra. Um time pode ter vários administradores, mas
        // esta tela cuida de "o meu" — quem administra mais de um usa a página do time.
        private async Task<Time?> MeuTimeAsync(int jogadorId) =>
            await _context.TimeAdministradores
                .Where(a => a.JogadorId == jogadorId)
                .OrderBy(a => a.ConcedidoEm)
                .Select(a => a.Time)
                .FirstOrDefaultAsync();

        // As grafias de cidade que já existem no cadastro, pra quem digitar agora escrever
        // igual a quem digitou antes. Sem `Distinct`: a repetição É o dado — entre duas
        // grafias empatadas, ganha a que mais gente escreveu.
        private Task<List<string>> CidadesJaCadastradasAsync() =>
            _context.Jogadores
                .Where(j => j.Cidade != null && j.Cidade != "")
                .Select(j => j.Cidade!)
                .ToListAsync();

        // Salva o logo do time em wwwroot/uploads/logos-time e devolve o caminho relativo,
        // ou null se a imagem não pôde ser processada.
        private Task<ResultadoDaImagem> SalvarLogoTimeAsync(IFormFile arquivo) =>
            ImagemEnviada.SalvarAsync(arquivo, _env.WebRootPath, "logos-time", FormatoDeImagem.LogoTime, _logger);

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> EditarPerfil(
            string nome, string email, string? celular, string? cidade, string? estado, bool isProfessor, IFormFile? foto,
            string? apelido = null,
            bool ehDonoTime = false, int? timeId = null, string? nomeTime = null, IFormFile? logoTime = null,
            // As sedes do time — VÁRIAS desde 14/08/2026 (era um `clubeSedeId` só). Nulo = o
            // formulário não mandou nenhuma marcada, e o time fica sem sede declarada, que é
            // um estado legítimo. Ver Services/SedesDoTime.
            int[]? clubeSedeIds = null,
            // Nulo = a aba veio de antes deste campo existir. Aí o que está gravado FICA: quem
            // já informou o sexo não pode perdê-lo por causa de um formulário em cache.
            string? sexo = null,
            // CEP opcional. `enderecoPublico` é checkbox, e checkbox desmarcado não é enviado —
            // então "não veio" e "desmarcou" chegam iguais aqui, e os dois viram false.
            //
            // ⚠️ Diferente do `sexo` logo acima, aqui o campo em branco NÃO preserva o que
            // estava, e é de propósito: numa trava de privacidade, a ambiguidade tem que cair
            // pro lado de mostrar menos. Uma aba velha reenviada volta o endereço pro privado —
            // incômodo pequeno, e o contrário seria publicar a rua de alguém por acidente.
            string? cep = null, bool enderecoPublico = false)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var jogador = await _context.Jogadores.FindAsync(jogadorId);
            if (jogador == null) return NotFound();

            if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(email))
            {
                ViewBag.Erro = "Preencha nome e e-mail.";
                await PopularDadosTimeAsync(jogadorId);
                return View(jogador);
            }

            // Coluna varchar(100): o Postgres recusa o que passa, e o perfil voltaria em 500.
            if (LimitesDeTexto.Problema(nome, LimitesDeTexto.NomeDeJogador, "O nome") is { } nomeLongo)
            {
                ViewBag.Erro = nomeLongo;
                await PopularDadosTimeAsync(jogadorId);
                return View(jogador);
            }

            email = email.Trim();

            // Sem esta checagem dava pra pôr o e-mail de outra pessoa na própria conta, e
            // trancá-la fora da dela: a entrada casa e-mail OU login com FirstOrDefault, então
            // com duas linhas respondendo pelo mesmo e-mail o banco escolhe sozinho qual —
            // a vítima não entra (a senha confere contra a outra conta) e o link de recuperar
            // senha vai pro e-mail de quem ocupou.
            // ⚠️ E-MAIL ERRADO SÓ APARECE QUANDO A PESSOA PRECISA DELE — e aí é tarde: o link
            // de "Esqueci minha senha" some num domínio que não existe e ela fica trancada
            // fora da conta. Ver Services/EmailDoCadastro; a mesma régua vale no cadastro.
            if (EmailDoCadastro.Problema(email) is { } emailRuim)
            {
                ViewBag.Erro = emailRuim;
                await PopularDadosTimeAsync(jogadorId);
                return View(jogador);
            }

            if (await IdentidadeJogador.EmUsoAsync(_context, email, jogadorId))
            {
                ViewBag.Erro = "Esse e-mail já está em uso por outra conta.";
                await PopularDadosTimeAsync(jogadorId);
                return View(jogador);
            }

            // Se marcou "sou dono", precisa do nome do time (ao menos na primeira vez).
            var meuTime = await MeuTimeAsync(jogadorId);
            if (ehDonoTime && meuTime == null && string.IsNullOrWhiteSpace(nomeTime))
            {
                ViewBag.Erro = "Informe o nome do time (você marcou que é dono de um time).";
                await PopularDadosTimeAsync(jogadorId);
                return View(jogador);
            }

            var fotoSalva = await SalvarFotoPerfilAsync(foto);
            if (fotoSalva.Salvou) jogador.FotoPerfil = fotoSalva.Caminho;
            else if (fotoSalva.DeuErro) TempData["ErroImagem"] = fotoSalva.Erro;

            // ── Nome e apelido têm carência (ver Services/TrocaDeNome) ────────────────────
            //
            // A recusa NÃO derruba o resto do formulário: quem só queria arrumar o telefone
            // salva normalmente, e o campo travado volta ao valor antigo com o aviso do lado.
            // Devolver a tela inteira com erro faria a pessoa perder o que digitou.
            var agora = DateTime.Now;
            var apelidoLimpo = string.IsNullOrWhiteSpace(apelido) ? null : apelido.Trim();
            var avisos = new List<string>();
            bool recusouAlgo = false;

            if (TrocaDeNome.Mudou(jogador.Nome, nome))
            {
                var pode = TrocaDeNome.PodeTrocarNome(jogador.NomeAlteradoEm, agora);
                if (pode.Pode)
                {
                    jogador.Nome = nome;
                    jogador.NomeAlteradoEm = agora;
                    avisos.Add(TrocaDeNome.AvisoDepoisDeTrocarNome());
                }
                else
                {
                    avisos.Add(TrocaDeNome.Recusa("O nome", pode, agora));
                    recusouAlgo = true;
                }
            }

            if (TrocaDeNome.Mudou(jogador.Apelido, apelidoLimpo))
            {
                var pode = TrocaDeNome.PodeTrocarApelido(jogador.ApelidoAlteradoEm, agora);
                if (pode.Pode)
                {
                    // Apelido em branco volta a ser nulo — "sem apelido" e "apelido vazio"
                    // viram a mesma coisa, senão ComoChamar teria que testar string vazia em
                    // todo lugar.
                    jogador.Apelido = apelidoLimpo;
                    jogador.ApelidoAlteradoEm = agora;
                    avisos.Add(TrocaDeNome.AvisoDepoisDeTrocar("Apelido",
                        agora.AddMonths(TrocaDeNome.MesesParaTrocarApelido)));
                }
                else
                {
                    avisos.Add(TrocaDeNome.Recusa("O apelido", pode, agora));
                    recusouAlgo = true;
                }
            }

            // A tranquilizada entra UMA vez, no fim — não colada em cada recusa.
            if (recusouAlgo) avisos.Add(TrocaDeNome.ORestoFoiSalvo);
            jogador.Email = email;
            jogador.Celular = Documentos.SomenteDigitosOuNulo(celular);
            // A cidade do perfil é texto livre e alimenta o filtro do ranking. Sem arrumar na
            // entrada, "Gravataí ", "Gravataí" e "gravataí " viram três opções na lista.
            //
            // ⚠️ Além de tirar espaço sobrando, grava a cidade do jeito que o cadastro JÁ a
            // escreve: quem digita "gravatai" fica com "Gravataí" se ela já existe assim. Sem
            // isto, cada pessoa nova acrescenta mais uma grafia e a lista só cresce.
            jogador.Cidade = string.IsNullOrWhiteSpace(cidade)
                ? null
                : CidadesSemRepetir.EscritaComoAsOutras(cidade, await CidadesJaCadastradasAsync());
            jogador.Estado = NomeDeCidade.ArrumarEstado(estado);

            // ⚠️ O CEP é reconsultado NO SERVIDOR, mesmo o formulário já tendo preenchido os
            // campos pelo JavaScript. O preenchimento da tela é conveniência; a autoridade é
            // esta consulta. Sem ela, bastaria mandar um CEP e uma cidade que não combinam —
            // e voltaríamos a ter cidade digitada à mão, que é o que este campo veio resolver.
            var consultaCep = await _cep.BuscarAsync(cep);
            if (EnderecoPeloCep.Aplicar(jogador, cep, consultaCep, enderecoPublico) is { } avisoCep)
            {
                avisos.Add(avisoCep);
            }

            // ⚠️ Só grava quando veio um valor RECONHECIDO. Campo em branco (aba antiga, ou
            // quem não quis responder) mantém o que já estava — apagar o sexo de quem já
            // informou o barraria da Mista e da Casais sem ele ter mexido em nada.
            if (SexoDoJogador.Normalizar(sexo) is { } sexoEscolhido)
            {
                jogador.Sexo = sexoEscolhido;
            }

            // Guardado ANTES de sobrescrever: quem acabou de marcar "sou professor" vai direto
            // definir a cidade, em vez de voltar pro perfil achando que terminou. Marcar a
            // caixinha não coloca ninguém na tela de marcar aula — falta cidade e local.
            var acabouDeVirarProfessor = isProfessor && !jogador.IsProfessor;
            jogador.IsProfessor = isProfessor;

            // --- Meu time ---
            if (ehDonoTime)
            {
                // ⚠️ NOME REPETIDO. Este é o TERCEIRO caminho que cria um Time, e era o único
                // que não olhava se o nome já existia — foi por ele que a base de produção
                // ganhou "ER Padel" e "Er padel" como times DIFERENTES, com os pontos de time
                // do torneio partidos entre as duas linhas (achado em 10/09/2026). A régua
                // aqui é a mesma que o AdminController.CriarTime e o DefinirTimeAsync já
                // aplicam: o nome manda, sem diferenciar maiúscula.
                var nomePedido = (nomeTime ?? "").Trim();
                var meuTimeId = meuTime?.Id ?? 0;   // 0 = ainda não tenho time; nenhum Id é 0
                var alvo = nomePedido.ToLower();
                var homonimo = nomePedido.Length == 0
                    ? null
                    : await _context.Times.FirstOrDefaultAsync(t => t.Nome.ToLower() == alvo && t.Id != meuTimeId);

                // Nome que já existe NUNCA vira um segundo cadastro — o banco tem índice único
                // em `lower(btrim("Nome"))` desde 10/09/2026, então um insert desses nem chega
                // a gravar. E recusar sozinho deixaria a pessoa presa: ela digita o nome do
                // próprio clube, o banco diz não, e ela não tem como chegar no cadastro certo.
                // Por isso: quem não tinha time ENTRA no que existe; quem já tinha, FUNDE.
                //
                // ⚠️ MENOS QUANDO O OUTRO É QUE DEIXARIA DE EXISTIR (25/12/2026). A fusão mantém o
                // time com mais gente; se o meu é esse, quem perderia nome, escudo e cargo é o time
                // dos outros — e isso quem decide é quem administra ele, não quem digitou o nome.
                // O meu fica com o nome que tinha, e o escudo e as sedes seguem salvando.
                if (homonimo != null && meuTime != null
                    && await FusaoDeTimes.QualFicaAsync(_context, meuTime.Id, homonimo.Id) == meuTime.Id
                    && !await AdministracaoTime.EhAdministradorAsync(_context, homonimo.Id, jogadorId))
                {
                    avisos.Add($"O time ficou como \"{meuTime.Nome}\": já existe outro chamado \"{homonimo.Nome}\". "
                             + "Pra juntar os dois, fale com quem administra o outro ou com o Padelizou.");
                    homonimo = null;
                    nomePedido = "";
                }

                if (homonimo != null)
                {
                    var destino = meuTime == null
                        ? homonimo
                        : await FusaoDeTimes.FundirAsync(_context, meuTime.Id, homonimo.Id);
                    await _context.SaveChangesAsync();

                    // ⚠️ Logo, sedes e cargo NÃO saem daqui, e o nome do destino não muda.
                    // Depois da junção quem manda é quem já mandava no sobrevivente; deixar
                    // esta tela gravar o escudo, as sedes ou a grafia permitiria a qualquer
                    // pessoa reescrever a identidade de um time alheio só por saber como ele
                    // se chama — o mesmo risco que o DefinirTimeAsync evita ao não conceder
                    // administração a quem digita o nome de um time que já existe.
                    TransferenciasDeTime.Registrar(_context, jogador, destino.Id);

                    avisos.Add(meuTime == null
                        ? $"Já existia um time chamado \"{destino.Nome}\" — você entrou nele."
                        : $"Já existia um time com esse nome: os dois viraram um só, o \"{destino.Nome}\".");

                    if (logoTime != null && logoTime.Length > 0)
                    {
                        // Dito, e não engolido: a pessoa mandou um escudo e ele não foi
                        // aplicado. Silenciar aqui faria parecer que o envio deu certo.
                        avisos.Add("O escudo enviado não foi aplicado nesta junção — salve de novo se você administra o time.");
                    }
                }
                else
                {
                    bool acabouDeCriar = meuTime == null;
                    if (meuTime == null)
                    {
                        meuTime = new Time { Nome = nomePedido };
                        _context.Times.Add(meuTime);
                    }
                    else if (nomePedido.Length > 0)
                    {
                        meuTime.Nome = nomePedido;
                    }
                    if (logoTime != null && logoTime.Length > 0)
                    {
                        // Se o processamento falhar, o logo que já estava lá continua — trocar por
                        // nulo apagaria o escudo do time por causa de um envio ruim.
                        var logoSalvo = await SalvarLogoTimeAsync(logoTime);
                        if (logoSalvo.Salvou) meuTime.Logo = logoSalvo.Caminho;
                        else if (logoSalvo.DeuErro) TempData["ErroImagem"] = logoSalvo.Erro;
                    }
                    await _context.SaveChangesAsync(); // garante o Id do time recém-criado

                    // As sedes só podem ser gravadas DEPOIS do SaveChanges acima: o vínculo
                    // precisa do Id do time, e num time recém-criado ele acabou de nascer.
                    await SedesDoTime.DefinirAsync(_context, meuTime.Id, clubeSedeIds);

                    // Quem cria o time é o primeiro administrador dele. Só vale pra time NOVO:
                    // os 44 importados do ranking já existem, e entrar num deles pelo nome não
                    // dá cargo nenhum — quem manda lá é designado por um admin do Padelizou.
                    if (acabouDeCriar)
                    {
                        _context.TimeAdministradores.Add(new TimeAdministrador
                        {
                            TimeId = meuTime.Id,
                            JogadorId = jogadorId,
                            ConcedidoPorId = jogadorId,   // criou, logo se concedeu
                            ConcedidoEm = DateTime.Now,
                        });
                    }

                    // Quem administra também veste a camisa — e a troca passa pelo registro de
                    // transferências, como toda troca de time no sistema.
                    TransferenciasDeTime.Registrar(_context, jogador, meuTime.Id);
                }
            }
            else
            {
                // Não é dono: entra num time existente (ou em nenhum). `timeId` nulo aqui é
                // uma SAÍDA de verdade — tirou a camisa — e o histórico registra isso.
                TransferenciasDeTime.Registrar(_context, jogador, timeId);
            }

            await _context.SaveChangesAsync();

            // Renova o cookie com nome/e-mail atualizados (o chip do usuário na navbar lê da claim,
            // não do banco — sem isso ficaria com o nome antigo até o próximo login).
            var claims = IdentidadeJogador.ClaimsDe(jogador);
            var identidade = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identidade),
                SessaoDoJogador.Propriedades());

            // O aviso da carência vem JUNTO com o "perfil atualizado", não no lugar dele: o
            // resto do formulário foi salvo, e sumir com a confirmação faria parecer que nada
            // foi. É o "avise-o ao alterar" do pedido.
            TempData["Sucesso"] = avisos.Count == 0
                ? "Perfil atualizado!"
                : "Perfil atualizado! " + string.Join(" ", avisos);

            // Recém-chegado ao ofício vai direto pro que falta. O painel do professor cobraria
            // isso de qualquer forma, mas pedir agora — enquanto a pessoa ainda está mexendo no
            // cadastro — é bem menos irritante do que interceptá-la depois.
            if (acabouDeVirarProfessor)
            {
                TempData["AvisoCadastroProfessor"] =
                    CadastroDeProfessor.MensagemPara(PendenciaDoProfessor.Cidade);
                return RedirectToAction("MinhasCidades", "Aulas");
            }

            return RedirectToAction("Perfil");
        }

        // ── Girar a foto de perfil ────────────────────────────────────────────────────────
        //
        // A foto do celular guarda no EXIF quanto girar pra ficar de pé, e o Padelizou joga o EXIF
        // fora de propósito (é lá que mora a coordenada de GPS). Hoje o ImagemEnviada gira os
        // pixels na hora de salvar, mas quem subiu a foto ANTES disso ficou deitado no site sem
        // ter feito nada de errado — e continuaria deitado pra sempre, porque o arquivo salvo já
        // não tem mais como saber que estava torto.
        //
        // Além do conserto retroativo, isto cobre o que o EXIF nunca soube: foto tirada com o
        // celular virado pro lado errado, print de tela, imagem baixada de outro lugar.
        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GirarFoto(int quartosDeVolta = 1)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var jogador = await _context.Jogadores.FindAsync(jogadorId);
            if (jogador == null) return NotFound();

            if (string.IsNullOrWhiteSpace(jogador.FotoPerfil))
            {
                TempData["ErroImagem"] = "Você ainda não tem foto de perfil pra girar.";
                return RedirectToAction("EditarPerfil");
            }

            var girada = await ImagemEnviada.GirarNoDiscoAsync(
                jogador.FotoPerfil, _env.WebRootPath, FormatoDeImagem.FotoPerfil, quartosDeVolta, _logger);

            if (!girada.Salvou)
            {
                // A foto que está lá continua exatamente como estava: a nova só entra no banco
                // depois de gravada em disco.
                TempData["ErroImagem"] = girada.Erro;
                return RedirectToAction("EditarPerfil");
            }

            var anterior = jogador.FotoPerfil;
            jogador.FotoPerfil = girada.Caminho;
            await _context.SaveChangesAsync();

            // O arquivo velho só sai depois que o banco já aponta pro novo. Ao contrário, um
            // SaveChanges que falhasse deixaria a pessoa sem foto nenhuma.
            ApagarArquivoDeUpload(anterior);

            TempData["Sucesso"] = "Foto girada!";
            return RedirectToAction("EditarPerfil");
        }

        // ── Excluir a própria conta (LGPD) ────────────────────────────────────────────────

        // Quantos torneios ainda não finalizados dependem SÓ desta pessoa como organizador.
        private async Task<int> TorneiosOrfaosSeEuSairAsync(int jogadorId)
        {
            var meus = await _context.TorneioOrganizadores
                .Where(o => o.JogadorId == jogadorId)
                .Select(o => o.TorneioId)
                .ToListAsync();

            if (meus.Count == 0) return 0;

            var abertos = await _context.Torneios
                .Where(t => meus.Contains(t.Id) && t.Status != "Finalizado")
                .Select(t => t.Id)
                .ToListAsync();

            if (abertos.Count == 0) return 0;

            var comOutroOrganizador = await _context.TorneioOrganizadores
                .Where(o => abertos.Contains(o.TorneioId) && o.JogadorId != jogadorId)
                .Select(o => o.TorneioId)
                .Distinct()
                .ToListAsync();

            return abertos.Count(id => !comOutroOrganizador.Contains(id));
        }

        private async Task<string?> ProblemaParaExcluirAsync(Jogador jogador)
        {
            var souAdmin = jogador.IsAdminGeral || jogador.IsAdminRaiz;
            var outrosAdmins = souAdmin
                ? await _context.Jogadores.CountAsync(j =>
                    j.Id != jogador.Id && j.ExcluidoEm == null && (j.IsAdminGeral || j.IsAdminRaiz))
                : 1;

            return ExclusaoDeConta.ProblemaParaExcluir(
                ehUnicoAdminDoSistema: souAdmin && outrosAdmins == 0,
                torneiosEmQueEhUnicoOrganizador: await TorneiosOrfaosSeEuSairAsync(jogador.Id));
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> ExcluirConta()
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var jogador = await _context.Jogadores.FindAsync(jogadorId);
            if (jogador == null) return NotFound();

            ViewBag.Problema = await ProblemaParaExcluirAsync(jogador);
            return View(jogador);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirConta(string senha, bool confirmo)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var jogador = await _context.Jogadores.FindAsync(jogadorId);
            if (jogador == null) return NotFound();

            async Task<IActionResult> Recusar(string erro)
            {
                ViewBag.Erro = erro;
                ViewBag.Problema = await ProblemaParaExcluirAsync(jogador);
                return View(jogador);
            }

            if (!confirmo)
                return await Recusar("Marque a confirmação para excluir a conta.");

            // Senha antes de qualquer coisa: sem isto, um celular destravado esquecido na
            // mesa apagaria a conta de alguém em dois toques.
            if (string.IsNullOrEmpty(jogador.SenhaHash) ||
                _passwordHasher.VerifyHashedPassword(jogador, jogador.SenhaHash, senha ?? "")
                    == PasswordVerificationResult.Failed)
            {
                return await Recusar("Senha incorreta.");
            }

            var problema = await ProblemaParaExcluirAsync(jogador);
            if (problema != null) return await Recusar(problema);

            // 1. Some o que é conteúdo pessoal e não é histórico de ninguém.
            //    Texto livre é o que mais carrega dado pessoal por acidente (um comentário
            //    pode citar telefone, endereço, o nome de um filho), e é dela.
            _context.ComentariosPerfil.RemoveRange(
                _context.ComentariosPerfil.Where(c => c.AutorId == jogadorId));
            _context.FeedbacksSite.RemoveRange(
                _context.FeedbacksSite.Where(f => f.JogadorId == jogadorId));

            // Preferências, avisos abertos, quem ela seguia e os aparelhos que recebiam push:
            // nada disso é histórico de terceiro, e mantê-los seria continuar perfilando
            // alguém que pediu pra sair.
            _context.JogadorCategorias.RemoveRange(_context.JogadorCategorias.Where(x => x.JogadorId == jogadorId));
            _context.JogadorClubes.RemoveRange(_context.JogadorClubes.Where(x => x.JogadorId == jogadorId));
            _context.JogadorCidades.RemoveRange(_context.JogadorCidades.Where(x => x.JogadorId == jogadorId));
            _context.JogadorDiasHorarios.RemoveRange(_context.JogadorDiasHorarios.Where(x => x.JogadorId == jogadorId));
            _context.PushSubscriptionsJogador.RemoveRange(_context.PushSubscriptionsJogador.Where(x => x.JogadorId == jogadorId));
            _context.SeguidoresJogador.RemoveRange(_context.SeguidoresJogador.Where(x => x.SeguidorId == jogadorId));
            _context.AvisosJogo.RemoveRange(_context.AvisosJogo.Where(x => x.CriadorId == jogadorId));
            _context.AvisosParceiro.RemoveRange(_context.AvisosParceiro.Where(x => x.CriadorId == jogadorId));

            // Sai da administração de times: o time continua, sem ela.
            _context.TimeAdministradores.RemoveRange(_context.TimeAdministradores.Where(x => x.JogadorId == jogadorId));

            // 2. Apaga o arquivo da foto do disco. Só tirar o caminho do banco deixaria o
            //    rosto da pessoa servido numa URL pública pra sempre.
            ApagarArquivoDeUpload(jogador.FotoPerfil);

            // 3. Raspa a identidade, mantendo a linha viva pro histórico dos outros.
            ExclusaoDeConta.Anonimizar(jogador, DateTime.Now);

            await _context.SaveChangesAsync();

            _logger.LogInformation("Conta {JogadorId} excluída a pedido do titular (LGPD).", jogadorId);

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["Sucesso"] = "Sua conta foi excluída. Obrigado por ter jogado com a gente.";
            return RedirectToAction("Index", "Home");
        }

        private void ApagarArquivoDeUpload(string? caminhoRelativo)
        {
            if (string.IsNullOrWhiteSpace(caminhoRelativo)) return;

            try
            {
                var caminho = Path.Combine(_env.WebRootPath, caminhoRelativo.TrimStart('/', '\\')
                    .Replace('/', Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
            }
            catch (Exception ex)
            {
                // Não pode impedir a exclusão: o dado no banco é o que identifica a pessoa,
                // e um arquivo órfão é problema de faxina, não de privacidade em aberto.
                _logger.LogWarning(ex, "Falha ao apagar arquivo de upload {Caminho}.", caminhoRelativo);
            }
        }

        // 4. LOGOUT
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }
        // 5. TELA DE CADASTRO (Abre o formulário)
        //
        // `returnUrl` atravessa o cadastro pelo mesmo motivo que atravessa o login, e o buraco
        // aqui era pior: quem chega por um CONVITE (o link da panelinha no WhatsApp) quase
        // nunca tem conta — é justamente pra essa pessoa que o convite existe. Ela caía no
        // login, tocava em "Cadastre-se", e o destino se perdia ali: criava a conta e ia parar
        // na Home, sem nunca entrar na panelinha pra qual foi chamada.
        [HttpGet]
        public async Task<IActionResult> Cadastro(string? returnUrl)
        {
            ViewBag.ReturnUrl = returnUrl;
            await PopularCatalogosAsync();
            return View();
        }

        // Consulta de CEP pro formulário preencher cidade/UF/rua/bairro sem a pessoa digitar.
        //
        // ⚠️ Anônima de propósito: ela é usada na tela de CADASTRO, onde ainda não existe conta
        // nenhuma. Por isso tem trava por IP — mas a própria (60 na janela), e não a das portas
        // de entrada: quem corrige o CEP três vezes não é robô, e ser barrado no meio do
        // primeiro cadastro é o pior momento possível pra isso acontecer.
        //
        // ⚠️ Ela NÃO é a autoridade do que vai pro banco: quem grava reconsulta no servidor
        // (ver EnderecoPeloCep). Aqui é só o que a tela mostra enquanto se digita.
        [HttpGet]
        [EnableRateLimiting(TravaDeEntrada.PoliticaConsulta)]
        public async Task<IActionResult> BuscarCep(string? cep)
        {
            var consulta = await _cep.BuscarAsync(cep);

            return Json(new
            {
                achou = consulta.Situacao == ResultadoDoCep.Achou,
                // "Não consultado" é diferente de "não existe": a tela não pode dizer que o CEP
                // está errado quando na verdade não deu pra perguntar.
                consultou = consulta.Situacao != ResultadoDoCep.NaoConsultado,
                cidade = consulta.Endereco?.Cidade,
                uf = consulta.Endereco?.Uf,
                logradouro = consulta.Endereco?.Logradouro,
                bairro = consulta.Endereco?.Bairro,
            });
        }

        private async Task PopularCatalogosAsync()
        {
            ViewBag.CatalogoCategorias = await _context.CategoriasPadrao.Ativas().OrderBy(c => c.Id).ToListAsync();
            ViewBag.CatalogoClubes = await _context.Clubes.ParaEscolher().ToListAsync();
            // Agrupado: catálogo com "Gravataí" e "Gravatai" mostrava duas caixinhas com o
            // mesmo nome, e marcar uma ou outra decidia se o aviso de quadra vaga chegava.
            ViewBag.CatalogoCidades = CidadesSemRepetir.Agrupar(await _context.Cidades.ToListAsync());
            ViewBag.CatalogoTimes = await _context.Times.OrderBy(t => t.Nome).ToListAsync();
        }

        // 6. RECEBE OS DADOS DE CADASTRO UNIFICADO, A FOTO E AS PREFERÊNCIAS
        [HttpPost]
        [EnableRateLimiting(TravaDeEntrada.PoliticaCadastro)]
        public async Task<IActionResult> Cadastro(
            string nome, string cpf, string login, string email, string senha, string? celular, bool isProfessor, IFormFile foto,
            string? ladoQuadra, string? lateralidade, string? instagram, bool notificarEmail, bool notificarWhatsApp,
            int[]? categoriasSelecionadas, int[]? clubesSelecionados, string[]? diasHorariosSelecionados,
            string? apelido = null, int[]? cidadesSelecionadas = null, string? novoClubeNome = null,
            string? novaCidadeNome = null, string? novaCidadeEstado = null,
            // ⚠️ Cidade DO CLUBE — não confundir com as `novaCidade*` acima, que são as
            // cidades onde a PESSOA aceita jogar. Os dois pares convivem na mesma tela.
            string? novoClubeCidade = null, string? novoClubeEstado = null,
            int? timeId = null, string? nomeTime = null,
            // Pedido no cadastro desde 08/08/2026 — é o que decide a inscrição na Mista e na
            // Casais. Com default no FIM da lista de propósito: chamada antiga (e teste que
            // não conhece o campo) continua compilando, e quem não mandar cai na recusa
            // logo abaixo, com a mensagem certa.
            string? sexo = null,
            // Pra onde voltar depois de criar a conta — o convite que trouxe a pessoa até aqui.
            string? returnUrl = null,
            // CEP opcional: é ele que traz cidade e UF já escritas de um jeito só. Mesma régua
            // de privacidade do perfil — checkbox ausente vira `false`, e endereço nasce
            // privado.
            string? cep = null, bool enderecoPublico = false)
        {
            // ⚠️ O destino tem que sobreviver às RECUSAS, igual no login: cada `return View()`
            // abaixo devolve o formulário, e sem isto o primeiro erro de digitação apagaria o
            // convite. A pessoa terminaria o cadastro na Home, sem entender o que perdeu.
            ViewBag.ReturnUrl = returnUrl;

            if (string.IsNullOrWhiteSpace(nome) || string.IsNullOrWhiteSpace(cpf) ||
                string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(senha))
            {
                ViewBag.Erro = "Preencha nome, CPF, login, e-mail e senha pra finalizar o cadastro.";
                await PopularCatalogosAsync();
                return View();
            }

            login = login.Trim();
            email = email.Trim();

            // Cadastro recusado NÃO apaga o que a pessoa digitou: o formulário volta
            // preenchido, com o erro por cima. Sem isso a recusa parecia sumiço — a pessoa
            // via a tela limpa, achava que deu certo e ia embora sem conta (aconteceu no
            // teste de 29/07). A senha é a exceção: senha nunca volta pro HTML.
            ViewBag.FormNome = nome;
            ViewBag.FormApelido = apelido;
            ViewBag.FormCpf = cpf;
            ViewBag.FormLogin = login;
            ViewBag.FormEmail = email;
            ViewBag.FormCelular = celular;
            ViewBag.FormIsProfessor = isProfessor;
            ViewBag.FormSexo = SexoDoJogador.Normalizar(sexo);
            ViewBag.FormCep = cep;
            ViewBag.FormEnderecoPublico = enderecoPublico;
            ViewBag.FormNotificarWhatsApp = notificarWhatsApp;

            // A tela marca o rádio como `required`, mas POST montado à mão passa por cima —
            // e uma conta nova sem sexo já nasceria travada fora da Mista e da Casais, sem a
            // pessoa entender por quê.
            if (SexoDoJogador.Normalizar(sexo) == null)
            {
                ViewBag.Erro = "Escolha o sexo com que você se identifica — é o que libera as "
                             + "categorias mista e de casais.";
                await PopularCatalogosAsync();
                return View();
            }

            // Nome e login antes de qualquer consulta: as duas colunas são varchar e o Postgres
            // RECUSA o que passa do tamanho (não corta), então sem isto o cadastro morria com
            // erro 500 e a pessoa perdia tudo — no primeiro contato dela com o site.
            var erroDeTamanho = LimitesDeTexto.Problema(nome, LimitesDeTexto.NomeDeJogador, "O nome")
                                ?? IdentidadeJogador.ValidarLogin(login);
            if (erroDeTamanho != null)
            {
                ViewBag.Erro = erroDeTamanho;
                await PopularCatalogosAsync();
                return View();
            }

            // Normaliza antes de qualquer consulta: o CPF é a chave usada pra reconhecer quem
            // já jogou torneio, e "111.444.777-35" nunca casaria com o "11144477735" gravado
            // na inscrição — criaria um segundo cadastro pra mesma pessoa.
            cpf = Documentos.SomenteDigitos(cpf);
            celular = Documentos.SomenteDigitosOuNulo(celular);

            // Dígito verificador, não só o tamanho: o CPF é a CHAVE que liga a conta nova ao
            // pré-cadastro feito na inscrição. Errado, a pessoa cria uma segunda conta e o
            // histórico dela fica preso na primeira.
            if (!Documentos.CpfEhValido(cpf))
            {
                ViewBag.Erro = "CPF inválido — confira os números.";
                await PopularCatalogosAsync();
                return View();
            }

            // Nome que pareça nome (ver Services/NomeDePessoa) — é assim que a pessoa vai
            // aparecer na chave, no placar e no ranking.
            nome = NomeDePessoa.Arrumar(nome);
            if (NomeDePessoa.Problema(nome, "O nome") is { } nomeEstranho)
            {
                ViewBag.Erro = nomeEstranho;
                await PopularCatalogosAsync();
                return View();
            }

            // 2. Verifica se o CPF já existe (se ele já jogou um torneio antes).
            // Vem ANTES das checagens de unicidade porque é o que define quem é "eu mesmo":
            // quem reivindica a própria conta de pré-cadastro não pode ser barrado pelo
            // e-mail que o organizador já gravou nela.
            var jogador = await _context.Jogadores.FirstOrDefaultAsync(j => j.Cpf == cpf);

            // O CPF já existe. Duas situações MUITO diferentes:
            //
            // (a) jogador criado por um organizador ao inscrever a dupla, que nunca teve
            //     senha — está reivindicando a própria conta, e isso é legítimo;
            // (b) conta com senha, de alguém que já usa o site.
            //
            // No caso (b), deixar o cadastro sobrescrever a senha era uma tomada de conta:
            // CPF não é segredo no Brasil, e quem soubesse o seu entrava como você, trocava
            // o e-mail e pronto. Agora esse caminho manda pra recuperação de senha.
            if (jogador != null && !string.IsNullOrEmpty(jogador.SenhaHash))
            {
                ViewBag.Erro = "Já existe uma conta com esse CPF. Entre com sua senha, ou use "
                             + "\"Esqueci minha senha\" se não lembrar dela.";
                await PopularCatalogosAsync();
                return View();
            }

            // Login e e-mail são checados contra os DOIS campos (ver IdentidadeJogador): a
            // entrada aceita e-mail OU login, então um login igual ao e-mail de outra pessoa
            // deixaria a consulta ambígua — e a vítima sem entrar e sem recuperar a senha.
            if (await IdentidadeJogador.EmUsoAsync(_context, login, jogador?.Id))
            {
                ViewBag.Erro = "Já foi criado um login com esse nome — escolha outro.";
                await PopularCatalogosAsync();
                return View();
            }

            // A PORTA DO CADASTRO. O `type="email"` da tela pega sintaxe quebrada e mais nada:
            // "hotmial.com" passa por ele com folga, porque a sintaxe está perfeita. Ver
            // Services/EmailDoCadastro.
            if (EmailDoCadastro.Problema(email) is { } emailRuim)
            {
                ViewBag.Erro = emailRuim;
                ViewBag.FormEmail = email;
                await PopularCatalogosAsync();
                return View();
            }

            if (await IdentidadeJogador.EmUsoAsync(_context, email, jogador?.Id))
            {
                ViewBag.Erro = "Já tem alguém cadastrado com esse e-mail. Entre com ele, ou use "
                             + "\"Esqueci minha senha\" se não lembrar da senha.";
                await PopularCatalogosAsync();
                return View();
            }

            // A foto é opcional e não pode impedir o cadastro: se falhar, entra vazia.
            // Fica depois das validações pra um cadastro recusado não deixar arquivo órfão.
            var fotoDoCadastro = await SalvarFotoPerfilAsync(foto);
            string caminhoDaFotoParaBanco = fotoDoCadastro.Caminho ?? "";
            if (fotoDoCadastro.DeuErro) TempData["ErroImagem"] = fotoDoCadastro.Erro + " Sua conta foi criada — dá pra colocar a foto depois em Editar Perfil.";

            if (jogador != null)
            {
                jogador.Email = email;
                jogador.SenhaHash = _passwordHasher.HashPassword(jogador, senha);
                jogador.IsProfessor = isProfessor; // <- Salva se ele marcou a caixinha

                if (caminhoDaFotoParaBanco != null)
                {
                    jogador.FotoPerfil = caminhoDaFotoParaBanco;
                }
            }
            else
            {
                // É um cadastro 100% novo!
                jogador = new Jogador
                {
                    Nome = nome,
                    Apelido = string.IsNullOrWhiteSpace(apelido) ? null : apelido.Trim(),
                    Cpf = cpf,
                    Email = email,
                    IsProfessor = isProfessor, // <- Salva se ele marcou a caixinha
                    FotoPerfil = caminhoDaFotoParaBanco,
                };
                jogador.SenhaHash = _passwordHasher.HashPassword(jogador, senha);
                _context.Jogadores.Add(jogador);
            }

            // ACEITE DOS TERMOS E DA POLÍTICA. Fica no caminho COMUM aos dois ramos de
            // propósito: quem reivindica um pré-cadastro está criando a conta dele agora,
            // exatamente como quem chega do zero — e é agora que a tela mostra os dois
            // documentos (ver Views/Auth/Cadastro). Gravar só no ramo do cadastro novo
            // deixaria justamente quem entrou pela porta do parceiro sem registro nenhum.
            //
            // Não sobrescreve quem já tinha aceitado: o primeiro aceite é o que vale como
            // prova, e este caminho não é reexecutado por conta com senha (o CPF com senha
            // é recusado lá em cima).
            if (jogador.TermosAceitosEm == null)
            {
                jogador.TermosAceitosEm = DateTime.Now;
                jogador.VersaoDosTermosAceita = VersaoDosDocumentos.Atual;
            }

            jogador.Login = login;
            jogador.LadoQuadra = ladoQuadra;
            jogador.Lateralidade = lateralidade;
            // Mesma régua do perfil: só grava o que é reconhecido, e o que não vier não apaga
            // o que já existe (quem reivindica um pré-cadastro cai por aqui também).
            if (SexoDoJogador.Normalizar(sexo) is { } sexoEscolhido)
            {
                jogador.Sexo = sexoEscolhido;
            }
            jogador.Instagram = string.IsNullOrWhiteSpace(instagram) ? null : instagram.Trim().TrimStart('@');
            jogador.Celular = Documentos.SomenteDigitosOuNulo(celular);
            jogador.NotificarEmail = notificarEmail;
            jogador.NotificarWhatsApp = notificarWhatsApp;

            // O CEP é o único caminho pela qual a cidade entra AQUI: antes deste campo, o
            // cadastro nunca preenchia `Jogador.Cidade` — ela só aparecia quando a pessoa
            // passava por Editar Perfil ou se inscrevia num torneio, sempre digitada à mão.
            // Vindo do CEP, ela nasce escrita de um jeito só.
            //
            // ⚠️ Reconsulta no servidor, igual ao perfil: o preenchimento pelo JavaScript é
            // conveniência da tela, não autoridade do que vai pro banco.
            var enderecoDoCadastro = await _cep.BuscarAsync(cep);
            var avisoDoCep = EnderecoPeloCep.Aplicar(jogador, cep, enderecoDoCadastro, enderecoPublico);
            if (avisoDoCep != null) TempData["AvisoCep"] = avisoDoCep;

            await _context.SaveChangesAsync();
            await AtualizarPreferenciasAsync(jogador.Id, categoriasSelecionadas, clubesSelecionados,
                diasHorariosSelecionados, cidadesSelecionadas, novoClubeNome, novaCidadeNome, novaCidadeEstado,
                novoClubeCidade, novoClubeEstado);
            await DefinirTimeAsync(jogador, timeId, nomeTime);

            // 3. Loga o usuário automaticamente e manda pro Perfil
            var claims = IdentidadeJogador.ClaimsDe(jogador);
            var identidade = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identidade),
                SessaoDoJogador.Propriedades());

            // A primeira tela depois do cadastro convida a instalar o app (o modal do layout
            // lê este sinal). É O momento: a pessoa acabou de criar a conta, ainda não foi
            // fazer outra coisa, e cada instalação é alguém alcançável por push — o único
            // canal de aviso que é 100% nosso (o WhatsApp provou isso em 04/08/2026).
            TempData[ConviteDeInstalarApp.ChaveTempData] = ConviteDeInstalarApp.ContaCriada;

            // Quem veio de um CONVITE volta pra ele. Sem isto, a pessoa criava a conta e caía
            // no perfil — e o convite da panelinha que a trouxe até aqui virava um link que
            // "não fez nada". Mesma trava do login: só destino local, senão o cadastro viraria
            // trampolim pra outro site.
            var destinoDoConvite = VoltarDepoisDoLogin.Destino(returnUrl);
            if (Url.IsLocalUrl(destinoDoConvite)) return LocalRedirect(destinoDoConvite);

            return RedirectToAction("Perfil");
        }

        // 7. TELA DE PREFERÊNCIAS (editar depois do cadastro, sem precisar recadastrar tudo)
        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Preferencias()
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            var jogador = await _context.Jogadores
                .Include(j => j.JogadorCategorias)
                .Include(j => j.JogadorClubes)
                .Include(j => j.JogadorDiasHorarios)
                .Include(j => j.JogadorCidades)
                .FirstOrDefaultAsync(j => j.Id == jogadorId);

            if (jogador == null) return NotFound();

            ViewBag.CatalogoCategorias = await _context.CategoriasPadrao.Ativas().OrderBy(c => c.Id).ToListAsync();
            ViewBag.CatalogoClubes = await _context.Clubes.ParaEscolher().ToListAsync();
            // Agrupado: catálogo com "Gravataí" e "Gravatai" mostrava duas caixinhas com o
            // mesmo nome, e marcar uma ou outra decidia se o aviso de quadra vaga chegava.
            ViewBag.CatalogoCidades = CidadesSemRepetir.Agrupar(await _context.Cidades.ToListAsync());
            // A lista de cidades é nacional e só cresce. Abrir já filtrada pelo estado de quem
            // está na tela deixa à vista as poucas que interessam — o resto continua a um
            // clique no seletor de UF.
            ViewBag.EstadoPreferido = jogador.Estado;

            return View(jogador);
        }

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> Preferencias(
            string? ladoQuadra, string? lateralidade, string? instagram, bool perfilPrivado, bool notificarEmail, bool notificarWhatsApp, bool aceitaConvitesJogo,
            bool notificarTorneiosAbertos, bool notificarSeguidosTorneio, bool notificarAvisoJogo, bool notificarJogoAula, bool notificarRaqueteLivre,
            bool notificarHorarioVagoRegiao,
            int[]? categoriasSelecionadas, int[]? clubesSelecionados, string[]? diasHorariosSelecionados, int[]? cidadesSelecionadas,
            string? novoClubeNome = null, string? novaCidadeNome = null, string? novaCidadeEstado = null,
            string? novoClubeCidade = null, string? novoClubeEstado = null,
            // O PALPITÔMETRO NA MINHA TELA (14/09/2026, Jogador.VerPalpitometro).
            //
            // ⚠️ `bool?`, e NÃO `bool` como os oito vizinhos desta ação — a diferença é que estas
            // duas nascem LIGADAS. Caixa desmarcada não vai no POST, então um `bool` não
            // distingue "desmarquei" de "esta aba é anterior ao deploy e não tem o campo": com
            // padrão `true` a aba velha RELIGARIA o que a pessoa desligou a cada salvamento de
            // qualquer outra preferência, e com `false` DESLIGARIA o de todo mundo. Nulo = o
            // campo não veio, e o gravado FICA. Quem distingue desmarcado de ausente é o
            // <input type="hidden" value="false"> DEPOIS da caixa, na view.
            bool? verPalpitometro = null, bool? verQuemPalpitou = null,
            // O LEMBRETE DA AULA (16/09/2026) também nasce LIGADO — daí o `bool?`, pelo mesmo
            // motivo das duas de cima.
            bool? notificarLembreteDeAula = null,
            // ⚠️ `bool?` E COM PADRÃO NULO, igual à de cima e pelo mesmo motivo: a preferência
            // nasce LIGADA, caixa desmarcada não vai no POST, e uma aba aberta antes do deploy
            // não manda o campo. Sem o nulo, ela RELIGARIA a véspera de quem desligou a cada
            // salvamento de qualquer outra preferência.
            bool? notificarVesperaDaAula = null,
            // O tamanho de camiseta do perfil (04/11/2026 — Services/CamisetaDeBrinde). Nulo = aba
            // anterior ao deploy, sem o campo: mantém; "nenhum" limpa.
            string? tamanhoCamiseta = null)
        {
            var jogadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var jogador = await _context.Jogadores.FindAsync(jogadorId);
            if (jogador == null) return NotFound();

            jogador.TamanhoCamiseta = CamisetaDeBrinde.TamanhoDoPerfil(tamanhoCamiseta, jogador.TamanhoCamiseta);
            jogador.LadoQuadra = ladoQuadra;
            jogador.Lateralidade = lateralidade;
            jogador.Instagram = string.IsNullOrWhiteSpace(instagram) ? null : instagram.Trim().TrimStart('@');
            jogador.PerfilPrivado = perfilPrivado;
            // Nulo = aba antiga sem o campo: mantém o que está gravado (ver a nota na assinatura).
            if (verPalpitometro is bool querOPalpitometro) jogador.VerPalpitometro = querOPalpitometro;
            if (verQuemPalpitou is bool querOsNomes) jogador.VerQuemPalpitou = querOsNomes;
            jogador.NotificarEmail = notificarEmail;
            jogador.NotificarWhatsApp = notificarWhatsApp;
            jogador.AceitaConvitesJogo = aceitaConvitesJogo;
            jogador.NotificarTorneiosAbertos = notificarTorneiosAbertos;
            jogador.NotificarSeguidosTorneio = notificarSeguidosTorneio;
            jogador.NotificarAvisoJogo = notificarAvisoJogo;
            jogador.NotificarJogoAula = notificarJogoAula;
            jogador.NotificarRaqueteLivre = notificarRaqueteLivre;
            jogador.NotificarHorarioVagoRegiao = notificarHorarioVagoRegiao;
            if (notificarLembreteDeAula is bool querOLembreteDaAula) jogador.NotificarLembreteDeAula = querOLembreteDaAula;
            if (notificarVesperaDaAula is bool querAVespera) jogador.NotificarVesperaDaAula = querAVespera;
            await _context.SaveChangesAsync();

            await AtualizarPreferenciasAsync(jogadorId, categoriasSelecionadas, clubesSelecionados,
                diasHorariosSelecionados, cidadesSelecionadas, novoClubeNome, novaCidadeNome, novaCidadeEstado,
                novoClubeCidade, novoClubeEstado);

            TempData["Sucesso"] = "Preferências atualizadas!";
            return RedirectToAction("Preferencias");
        }

        // Entra num time existente ou cria o seu.
        //
        // **Cada jogador só pode criar um time.** Sem essa trava, a mesma pessoa criaria
        // "Nata Padel", "Nata Padel 2"... e a listagem de times viraria lixo. Entrar em time
        // dos outros não tem limite — só criar.
        private async Task DefinirTimeAsync(Jogador jogador, int? timeId, string? nomeTime)
        {
            nomeTime = nomeTime?.Trim();

            if (!string.IsNullOrWhiteSpace(nomeTime))
            {
                var jaTenhoUm = await _context.TimeAdministradores.AnyAsync(a => a.JogadorId == jogador.Id);
                if (jaTenhoUm) return;

                var alvo = nomeTime.ToLower();
                var existente = await _context.Times.FirstOrDefaultAsync(t => t.Nome.ToLower() == alvo);
                if (existente != null)
                {
                    // Alguém já criou um time com esse nome: entra nele em vez de duplicar.
                    // Sem cargo nenhum — é isto que impede que digitar "SINDAQUA" no cadastro
                    // dê a alguém o comando de um dos times importados do ranking.
                    TransferenciasDeTime.Registrar(_context, jogador, existente.Id);
                }
                else
                {
                    if (nomeTime.Length > CatalogoLocais.TamanhoMaximoNome)
                        nomeTime = nomeTime[..CatalogoLocais.TamanhoMaximoNome];

                    var time = new Time { Nome = nomeTime };
                    _context.Times.Add(time);
                    await _context.SaveChangesAsync();

                    // Criou um time novo: é o primeiro administrador dele.
                    _context.TimeAdministradores.Add(new TimeAdministrador
                    {
                        TimeId = time.Id,
                        JogadorId = jogador.Id,
                        ConcedidoPorId = jogador.Id,
                        ConcedidoEm = DateTime.Now,
                    });
                    TransferenciasDeTime.Registrar(_context, jogador, time.Id);
                }
            }
            else if (timeId.HasValue && await _context.Times.AnyAsync(t => t.Id == timeId.Value))
            {
                TransferenciasDeTime.Registrar(_context, jogador, timeId.Value);
            }

            await _context.SaveChangesAsync();
        }

        // Substitui (limpa e recria) as preferências de categoria/clube/dia-horário/cidade do jogador.
        // Os "novo*" permitem cadastrar clube e cidade que ainda não existem, direto do formulário.
        private async Task AtualizarPreferenciasAsync(
            int jogadorId, int[]? categoriasSelecionadas, int[]? clubesSelecionados, string[]? diasHorariosSelecionados,
            int[]? cidadesSelecionadas = null, string? novoClubeNome = null,
            string? novaCidadeNome = null, string? novaCidadeEstado = null,
            // ⚠️ A cidade DO CLUBE, não as cidades onde a pessoa joga (essas são as
            // `novaCidade*` acima). São dois pares parecidos na mesma tela.
            string? novoClubeCidade = null, string? novoClubeEstado = null)
        {
            var clubeNovo = await CatalogoLocais.AcharOuCriarClubeAsync(
                _context, novoClubeNome, novoClubeCidade, novoClubeEstado);
            if (clubeNovo != null)
            {
                clubesSelecionados = (clubesSelecionados ?? Array.Empty<int>()).Append(clubeNovo.Id).Distinct().ToArray();
            }

            var cidadeNova = await CatalogoLocais.AcharOuCriarCidadeAsync(_context, novaCidadeNome, novaCidadeEstado);
            if (cidadeNova != null)
            {
                cidadesSelecionadas = (cidadesSelecionadas ?? Array.Empty<int>()).Append(cidadeNova.Id).Distinct().ToArray();
            }

            _context.JogadorCategorias.RemoveRange(_context.JogadorCategorias.Where(c => c.JogadorId == jogadorId));
            _context.JogadorClubes.RemoveRange(_context.JogadorClubes.Where(c => c.JogadorId == jogadorId));
            _context.JogadorDiasHorarios.RemoveRange(_context.JogadorDiasHorarios.Where(c => c.JogadorId == jogadorId));
            _context.JogadorCidades.RemoveRange(_context.JogadorCidades.Where(c => c.JogadorId == jogadorId));

            foreach (var categoriaId in categoriasSelecionadas ?? Array.Empty<int>())
            {
                _context.JogadorCategorias.Add(new JogadorCategoria { JogadorId = jogadorId, CategoriaPadraoId = categoriaId });
            }

            foreach (var clubeId in clubesSelecionados ?? Array.Empty<int>())
            {
                _context.JogadorClubes.Add(new JogadorClube { JogadorId = jogadorId, ClubeId = clubeId });
            }

            // ⚠️ A peneira do `Normalizar` é de fronteira de confiança, e não estilo: o POST pode
            // trazer "9|Manhã" ou "1|Madrugada", que nunca casariam com a consulta do aviso
            // (`d.Periodo == periodo`) — mas CONTARIAM, e basta uma linha morta pro jogador
            // deixar de ser "sem restrição" e parar de receber convite.
            var horariosEscolhidos = ResumoDeDiasEHorarios.Normalizar(diasHorariosSelecionados);

            // As 21 combinações marcadas são "aceito qualquer horário" — exatamente o que
            // NENHUMA linha já significa pras três réguas de alcance do aviso (GruposController,
            // AvisosController, RaqueteLivreController: `!Any(...) || Any(casa)`). É o estado em
            // que o botão "Todos os dias, exceto…" deixa a grade antes de a pessoa desmarcar o
            // que não serve; gravar as 21 seria guardar 21 linhas por jogador pra dizer o que
            // zero linha já diz, e ainda fazer o perfil anunciar uma restrição que não existe.
            if (horariosEscolhidos.Count < ResumoDeDiasEHorarios.TotalDeCombinacoes)
            {
                foreach (var (dia, periodo) in horariosEscolhidos)
                {
                    _context.JogadorDiasHorarios.Add(new JogadorDiaHorario { JogadorId = jogadorId, DiaSemana = dia, Periodo = periodo });
                }
            }

            foreach (var cidadeId in cidadesSelecionadas ?? Array.Empty<int>())
            {
                _context.JogadorCidades.Add(new JogadorCidade { JogadorId = jogadorId, CidadeId = cidadeId });
            }

            await _context.SaveChangesAsync();
        }
    }
}
