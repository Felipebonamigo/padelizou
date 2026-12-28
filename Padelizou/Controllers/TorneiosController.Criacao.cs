using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using System.Security.Claims;

namespace Padelizou.Controllers
{
    // Criação e edição do torneio: formulário, capa, organizadores e o pacote de registro de resultados.
    public partial class TorneiosController
    {
        // 1. ABRE A TELA DE CRIAÇÃO (Carrega o Catálogo)
        //
        // O que a tela precisa pra se desenhar, no GET e em TODA recusa. Era uma lista repetida em cada um, e a
        // da recusa não tinha a permissão: o Oficial voltava travado pra quem já era aprovado.
        private async Task<List<CategoriaPadrao>> PrepararTelaDeCriarAsync()
        {
            var quemPede = await _context.Jogadores.FindAsync(ObterJogadorIdLogado() ?? 0);
            ViewBag.PodeCriarOficial = PermissaoDeOrganizador.PodeCriarOficial(quemPede);
            ViewBag.ComoPedirOPerfil = PermissaoDeOrganizador.ComoPedirOPerfil;
            // Pra tela saber se mostra o botão de pedir ou o "seu pedido está na fila".
            ViewBag.EstadoDoPedido = PermissaoDeOrganizador.EstadoDe(quemPede);

            // Busca as categorias do banco para montar os Checkboxes na tela. Só as ATIVAS:
            // categoria desligada continua valendo onde já foi usada, mas não é oferecida.
            var catalogo = await _context.CategoriasPadrao.Ativas().OrderBy(c => c.Id).ToListAsync();
            ViewBag.CatalogoCategorias = catalogo;
            ViewBag.CatalogoClubes = await _context.Clubes.ParaEscolher().ToListAsync();
            // Os times, pro "só quem é do time joga". Vêm TODOS, e não só os que quem cria
            // administra: quem organiza o interno costuma ser o clube ou a pessoa da recepção,
            // não um administrador do cadastro do time — exigir o cargo deixaria justamente o
            // caso comum sem a opção. Trancar num time alheio não dá acesso a nada dele; só
            // fecha a própria inscrição, que já era direito de quem cria o torneio.
            ViewBag.CatalogoTimes = await _context.Times.OrderBy(t => t.Nome).ToListAsync();

            // Pacote adicional de registro de resultados: some da tela quando o serviço está
            // desligado, pra não receber pedido que já se sabe que vai virar "sem equipe".
            ViewBag.RegistroHabilitado = _registro.Habilitado;
            ViewBag.RegistroQuadrasPorPessoa = _registro.QuadrasPorPessoa;
            ViewBag.RegistroPrecoPorJogo = _registro.PrecoPorJogo;
            ViewBag.RegistroValorMinimo = _registro.ValorMinimo;

            return catalogo;
        }

        // `copiarDe`: o atalho "copiar configurações de um torneio meu" (pedido do Felipe,
        // 12/08/2026). Ele apenas PRÉ-PREENCHE o formulário — nada é gravado até publicar, e
        // a pessoa revisa tudo antes. É diferente de "criar a próxima edição", que fica dentro
        // do torneio e cria a edição na hora, vinculada à série (ver DuplicacaoDeTorneio).
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Create(int? copiarDe)
        {
            // A tela abre pra todo mundo, porque o AMERICANO é livre — qualquer pessoa
            // cadastrada cria o rodízio dela. O que depende de liberação é o torneio Oficial,
            // e a tela esconde esse formato de quem ainda não tem o perfil.
            //
            // Esconder na tela, e não recusar na porta: mandar embora quem só queria criar um
            // Americano seria fechar a porta de entrada do app na cara de quem chegou.
            var catalogo = await PrepararTelaDeCriarAsync();

            // Sem um Torneio no View(), asp-for não teria de onde tirar valor e os campos
            // obrigatórios de horário e duração nasceriam VAZIOS — o organizador teria que
            // adivinhar o que preencher. Assim ele começa com 8h-22h e 50 min e só ajusta.
            //
            // Sem conta conectada as opções "pelo site" não têm como funcionar — e até aqui
            // elas apareciam normalmente, com a de Pix já marcada. A tela precisa saber disso
            // ANTES de o organizador escolher, senão a descoberta vem tarde demais.
            var eu = await _context.Jogadores.FindAsync(int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!));
            bool conectado = _pagamentos.PodeReceberOnline(eu);
            ViewBag.RecebimentoConectado = conectado;

            // A inscrição nasce em 150 em vez de 0: zero é um preço VÁLIDO (torneio gratuito),
            // então o campo em branco não avisava nada e um esquecimento virava torneio de
            // graça. O valor é um chute plausível pra dupla, e o campo se seleciona sozinho
            // ao receber o foco — quem digita substitui, não emenda dígito no que já estava.
            //
            // A forma de pagamento nasce no que ele CONSEGUE fazer. Quem é o marcado quem
            // decide é o asp-for pelo valor do modelo — pôr um `checked` fixo na tela deixaria
            // dois rádios marcados e o resultado dependeria da ordem do HTML.
            // Os torneios que ELE organiza, do mais novo pro mais velho — a lista do atalho
            // "copiar configurações". Ordena por Id, não por data: o que interessa aqui é a
            // configuração montada mais RECENTEMENTE, e torneio criado hoje pra dezembro é
            // justamente o que tem as preferências atuais dele.
            var meusTorneioIdsParaCopiar = await _context.TorneioOrganizadores
                .Where(o => o.JogadorId == eu!.Id)
                .Select(o => o.TorneioId)
                .ToListAsync();
            ViewBag.TorneiosParaCopiar = await _context.Torneios
                .Where(t => meusTorneioIdsParaCopiar.Contains(t.Id))
                .OrderByDescending(t => t.Id)
                // ⚠️ Classe de verdade, nunca tipo anônimo: ele é `internal` e a view compila
                // em outro assembly, então o bloco some da tela SEM ERRO NENHUM.
                .Select(t => new TorneioParaCopiarVM { Id = t.Id, Nome = t.Nome, DataInicio = t.DataInicio })
                .Take(10)
                .ToListAsync();

            if (copiarDe is int copiarDeId)
            {
                // ⚠️ Só torneio DELE — e a lista acima é a régua, não uma consulta nova: um
                // `?copiarDe=` montado à mão não pode servir de vazamento da configuração
                // (preço, chave Pix do organizador, limites) de torneio de outra pessoa.
                if (meusTorneioIdsParaCopiar.Contains(copiarDeId)
                    && await _context.Torneios.FindAsync(copiarDeId) is { } modelo)
                {
                    return View(await PrepararCopiaAsync(modelo, catalogo, conectado));
                }

                TempData["Erro"] = "Não achei esse torneio na sua lista para copiar.";
            }

            return View(new Torneio
            {
                PrecoInscricao = 150m,
                FormaPagamento = conectado ? "OnlinePix" : "Externo",
                // TORNEIO NOVO NASCE COM TIE-BREAK DE 7 (Felipe, 12/09/2026) — é o que se joga na
                // quadra no 8x8. ⚠️ Aqui, e NÃO como inicializador da propriedade no modelo: o
                // `dotnet ef migrations add` não lê inicializador, e um `= 7` lá geraria uma
                // migration com `defaultValue: 0` que BACKFILLA as linhas antigas com o valor
                // errado — foi o que aconteceu duas vezes em 22/08 (ver o gate dos defaults de
                // bool). Torneio que já existe fica desligado, como combinado; quem nasce agora
                // nasce com a contagem.
                // Por ordem, sem hora inventada; e a regra de sempre: um set até 9, com 3 sets de 6 na decisão
                // se a pessoa separar por fase. Era texto no HTML, e lá vencia até o torneio copiado.
                SemHorarioPrevisto = true,
                FormatoUnico = true,
                SetsFaseGrupos = 1, GamesFaseGrupos = 9,
                SetsFaseMataMata = 1, GamesFaseMataMata = 9,
                SetsFaseFinal = 3, GamesFaseFinal = 6,
                PontosTieBreakGrupos = TieBreakDoJogo.PontosPadrao,
                PontosTieBreakMataMata = TieBreakDoJogo.PontosPadrao,
                PontosTieBreakFinal = TieBreakDoJogo.PontosPadrao
            });
        }

        // Monta o formulário já preenchido a partir de um torneio anterior: a configuração
        // (via DuplicacaoDeTorneio, o mesmo dono da regra do que viaja) mais as FILHAS que a
        // tela precisa conhecer — categorias marcadas, limite de cada uma, nomes das quadras
        // e o bloco de times.
        private async Task<Torneio> PrepararCopiaAsync(
            Torneio modelo, List<CategoriaPadrao> catalogo, bool recebimentoConectado)
        {
            var categoriasDoModelo = await _context.Categorias
                .Where(c => c.TorneioId == modelo.Id)
                .OrderBy(c => c.Id)
                .ToListAsync();

            // A categoria do torneio guarda o `Codigo` que veio do catálogo — é por ele que se
            // volta ao id do checkbox. Por CÓDIGO e não por nome: o nome do catálogo pode ser
            // corrigido depois ("2ª Categoria" → "2ª Categoria Masculina") e aí a cópia
            // silenciosamente deixaria categorias de fora.
            //
            // A de TIMES não casa com nada aqui de propósito: o código dela é sorteado, não
            // vem do catálogo. Ela é tratada logo abaixo, no bloco próprio.
            var idPorCodigo = catalogo
                .GroupBy(c => c.Codigo)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

            var marcadas = new List<int>();
            var limites = new Dictionary<int, int>();
            // Em que clube cada categoria jogava, pela chave do CATÁLOGO — a única que o
            // formulário de criação conhece, porque as categorias deste torneio ainda não
            // existem. Mesma tradução do limite de vagas, no mesmo laço.
            var sedesDeCategoria = new Dictionary<int, int>();
            foreach (var categoria in categoriasDoModelo.Where(c => !c.DeTimes))
            {
                if (categoria.Codigo == null || !idPorCodigo.TryGetValue(categoria.Codigo, out var idDoCatalogo))
                    continue;

                marcadas.Add(idDoCatalogo);
                if (categoria.LimiteDuplas is int limite) limites[idDoCatalogo] = limite;
                if (categoria.ClubeId is int sede) sedesDeCategoria[idDoCatalogo] = sede;
            }

            ViewBag.CategoriasSelecionadas = marcadas.ToArray();
            ViewBag.LimitesCopiados = limites;
            ViewBag.SedesDeCategoriaCopiadas = sedesDeCategoria;

            // Os nomes na ORDEM em que nasceram: é a mesma ordem em que o formulário desenha
            // os campos e a mesma que a preferência de quadra usa pra apontar.
            ViewBag.NomesDeQuadraCopiados = await _context.Quadras
                .Where(q => q.TorneioId == modelo.Id)
                .OrderBy(q => q.Id)
                .Select(q => q.Nome)
                .ToListAsync();

            // ⚠️ O CLUBE DE CADA QUADRA VIAJA JUNTO COM O NOME, na mesma ordem. Sem isto,
            // "copiar configurações" de um torneio de duas sedes devolveria um torneio de UMA —
            // com os nomes de quadra ainda dizendo "Central Nata" e "Central Batata", que é a
            // pior forma de errar: parece certo na tela e a grade mistura os dois clubes.
            // Vazio na posição = quadra do clube principal.
            ViewBag.SedesDeQuadraCopiadas = await _context.Quadras
                .Where(q => q.TorneioId == modelo.Id)
                .OrderBy(q => q.Id)
                .Select(q => q.ClubeId != null ? q.ClubeId.ToString() : "")
                .ToListAsync();

            if (categoriasDoModelo.FirstOrDefault(c => c.DeTimes) is { } deTimes)
            {
                ViewBag.CategoriaDeTimesCopiada = new CategoriaDeTimesCopiadaVM
                {
                    Nome = deTimes.Nome,
                    Quantidade = deTimes.QuantidadeTimes,
                    Grupos = deTimes.QuantidadeGrupos,
                    Classificados = deTimes.ClassificadosPorGrupo,
                };
            }

            // A tela avisa de onde veio — sem isso, o organizador abre um formulário
            // misteriosamente preenchido e não sabe o que conferir.
            ViewBag.CopiadoDe = modelo.Nome;

            var copia = DuplicacaoDeTorneio.ParaOFormularioDeCriacao(modelo);

            // A CÓPIA TAMBÉM NASCE COM TIE-BREAK DE 7 (15/11/2026). 🗣️ Felipe: *"deixa como padrao
            // ligado o tie-break de 7"* — o torneio novo já nascia assim, mas a cópia de um torneio
            // de antes de 12/09 passava o "sem" (zero) adiante, e o THE LAST DANCE chegou ao 8x8
            // sem contagem. Quem escolheu 7 ou 10 na origem fica com o que escolheu; o "sem" vira 7,
            // e quem quiser mesmo sem desliga no formulário (CopiarConfiguracaoNaCriacaoTests).
            int ComTieBreak(int pontos) => pontos > 0 ? pontos : TieBreakDoJogo.PontosPadrao;
            copia.PontosTieBreakGrupos = ComTieBreak(copia.PontosTieBreakGrupos);
            copia.PontosTieBreakMataMata = ComTieBreak(copia.PontosTieBreakMataMata);
            copia.PontosTieBreakFinal = ComTieBreak(copia.PontosTieBreakFinal);

            // ⚠️ RECUSA ETERNA, e ela só apareceu tentando publicar de verdade: se o torneio
            // copiado cobrava PELO SITE e quem está copiando não tem conta de recebimento, a
            // tela desabilita os rádios "pelo site" — e rádio desabilitado NÃO É ENVIADO pelo
            // navegador. O POST chegaria sem forma de pagamento, o binder cairia no valor do
            // modelo (que é "pelo site" de novo) e a recusa se repetiria pra sempre, sem a
            // pessoa entender o que mudar. É a mesma armadilha que o `Recusar` do POST já
            // documenta; aqui ela entra pela porta da cópia.
            if (!recebimentoConectado && copia.CobraPeloSite)
            {
                copia.FormaPagamento = FormaDePagamentoDoTorneio.Externo;
                ViewBag.PagamentoVirouExterno = true;
            }

            return copia;
        }

        // O "vai caber?" da tela de criação, respondido PELO SERVIDOR.
        //
        // ⚠️ Existe pra matar uma regra duplicada, não por comodidade: a tela calculava
        // grupos, mata-mata, o que fecha no Americano e a grade do dia em JavaScript, com um
        // comentário admitindo que divergir dos Services faria a tela mentir. A cópia em JS
        // é invisível pra suíte de testes, então a divergência só apareceria no dia do
        // torneio. Ver Services/PrevisaoDoTorneio.ParaATela.
        //
        // GET porque é pergunta, não mudança: não grava nada, não tem efeito colateral e
        // sai do filtro antifalsificação global (que só vale pros métodos que escrevem).
        [HttpGet]
        [Authorize]
        public IActionResult Previsao(
            string? formato, int numero, int duracao, int quadras,
            TimeSpan? horaInicio, TimeSpan? horaSeguintes, TimeSpan? horaFim,
            DateTime? dataInicio, DateTime? dataFim)
            => Json(PrevisaoDoTorneio.ParaATela(
                formato, numero, duracao, quadras,
                horaInicio, horaSeguintes, horaFim, dataInicio, dataFim));

        // ── Pacote "nós registramos os resultados para você" ──────────────────────────────
        // O organizador contrata o Padelizou pra mandar gente lançar os jogos durante o
        // torneio. É SOLICITAÇÃO, não compra: pode não haver ninguém livre naquela data e
        // naquela cidade, e por isso o botão diz "verificar disponibilidade".

        private async Task<string?> CriarSolicitacaoRegistroAsync(Torneio torneio, string? observacoes)
        {
            var jaTemAberta = await _context.SolicitacoesRegistroResultados.AnyAsync(s =>
                s.TorneioId == torneio.Id &&
                (s.Status == SolicitacaoRegistroResultados.Solicitada ||
                 s.Status == SolicitacaoRegistroResultados.Confirmada));

            var problema = RegistroDeResultados.ProblemaParaSolicitar(
                _registro.Habilitado, jaTemAberta, torneio.DataInicio, DateTime.Today,
                _registro.AntecedenciaMinimaDias);

            if (problema != null) return problema;

            var dias = RegistroDeResultados.DiasDoTorneio(torneio.DataInicio, torneio.DataFim);
            var pessoas = RegistroDeResultados.PessoasSugeridas(
                torneio.QuantidadeQuadras, _registro.QuadrasPorPessoa);

            // Quantos jogos o torneio tem HOJE. Num torneio recém criado isso é zero, e aí o
            // número fica nulo de propósito: melhor mostrar só a regra do que um total que vai
            // mudar a cada inscrição.
            //
            // ⚠️ E ele é FOTOGRAFIA, não cotação: o pedido sai com no mínimo 7 dias de
            // antecedência, ou seja, com as inscrições abertas. Quem cota pelo número de jogos
            // é o painel da resposta (AdminController.RegistroResultados), que conta ao vivo —
            // cotar por este aqui cobraria o mínimo de todo mundo.
            var jogos = await JogosDoTorneio.ContarAsync(_context, torneio.Id);

            _context.SolicitacoesRegistroResultados.Add(new SolicitacaoRegistroResultados
            {
                TorneioId = torneio.Id,
                Status = SolicitacaoRegistroResultados.Solicitada,
                QuadrasNaSolicitacao = torneio.QuantidadeQuadras,
                DiasNaSolicitacao = dias,
                PessoasSugeridas = pessoas,
                JogosPrevistos = jogos > 0 ? jogos : null,
                // A régua do dia, congelada aqui (ver SolicitacaoRegistroResultados): desde
                // 23/09/2026 é por jogo, e o percentual fica nulo. Pedido antigo carrega o
                // percentual dele e continua sendo lido por ele.
                PrecoPorJogoCotado = _registro.PrecoPorJogo,
                ValorMinimoCotado = _registro.ValorMinimo,
                Observacoes = string.IsNullOrWhiteSpace(observacoes) ? null : observacoes.Trim(),
                SolicitadoPorId = ObterJogadorIdLogado() ?? 0,
                SolicitadaEm = DateTime.Now,
            });

            await _context.SaveChangesAsync();

            // Avisa quem responde. Sem isto o pedido ficaria esperando alguém lembrar de
            // abrir o painel — e o organizador contando com uma equipe que ninguém viu pedir.
            try
            {
                var admins = await _context.Jogadores
                    .Where(j => (j.IsAdminGeral || j.IsAdminRaiz) && j.ExcluidoEm == null)
                    .ToListAsync();

                var url = Url.Action("RegistroResultados", "Admin");
                foreach (var admin in admins)
                {
                    await _pushService.EnviarParaJogadorAsync(admin.Id,
                        "Pedido de equipe para registrar resultados",
                        $"{torneio.Nome}: {pessoas} pessoa(s) por {dias} dia(s).", url);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao avisar admins do pedido de registro do torneio {TorneioId}.", torneio.Id);
            }

            return null;
        }

        // Pedir depois da criação: o organizador pode não ter decidido na hora, ou o torneio
        // pode ter crescido de 2 pra 6 quadras e virado outra história.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SolicitarRegistroResultados(int id, string? observacoes)
        {
            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();
            if (!await EhOrganizadorAsync(id, ObterJogadorIdLogado() ?? 0)) return Forbid();

            var problema = await CriarSolicitacaoRegistroAsync(torneio, observacoes);

            TempData[problema == null ? "Sucesso" : "Erro"] = problema
                ?? "Pedido enviado! Vamos verificar a disponibilidade e responder por aqui.";

            return RedirectToAction("Details", new { id });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelarRegistroResultados(int id)
        {
            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();
            if (!await EhOrganizadorAsync(id, ObterJogadorIdLogado() ?? 0)) return Forbid();

            var solicitacao = await _context.SolicitacoesRegistroResultados
                .Where(s => s.TorneioId == id)
                .OrderByDescending(s => s.SolicitadaEm)
                .FirstOrDefaultAsync();

            if (solicitacao == null) return RedirectToAction("Details", new { id });

            var problema = RegistroDeResultados.ProblemaParaCancelar(solicitacao.Status);
            if (problema != null)
            {
                TempData["Erro"] = problema;
                return RedirectToAction("Details", new { id });
            }

            solicitacao.Status = SolicitacaoRegistroResultados.Cancelada;
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = "Pedido cancelado.";
            return RedirectToAction("Details", new { id });
        }

        // OS CAMPOS QUE A TELA DE CRIAR PERGUNTA (25/12/2026). O resto do Torneio — situação, código,
        // datas de controle — é a ação quem preenche. Campo novo no formulário entra aqui também:
        // CamposDoFormularioDeTorneioTests compara as duas listas e quebra se uma andar sem a outra.
        public const string CamposDaCriacao =
            "Nome, ClubeId, DataInicio, DataFim, Formato, FormatoUnico, Oculto, Restrito, TimeExclusivoId, "
            + "LimiteDuplasTotal, PermiteMultiplasCategorias, ValidarPeloRankingRs, "
            + "PrecoInscricao, PrecoSegundaInscricao, TaxaPorImpedimento, FormaPagamento, ChavePixOrganizador, "
            + "PagamentoObrigatorioNaInscricao, PrazoPagamento, ExcluirSeNaoPagar, "
            + "PermiteImpedimentos, PermiteImpedimentoQuintaNoite, PermiteImpedimentoSextaNoite, "
            + "PermiteImpedimentoSabadoManha, PermiteImpedimentoSabadoTarde, "
            + "QuantidadeQuadras, HoraInicioDoDia, HoraInicioDiasSeguintes, HoraFimDoDia, SemHorarioPrevisto, "
            + "TempoPrevistoPartidaMinutos, TempoMataMataMinutos, TempoSemifinalMinutos, TempoFinalMinutos, "
            + "MinutosParaTrocarDeClube, "
            + "SetsFaseGrupos, GamesFaseGrupos, PontosTieBreakGrupos, SetsFaseMataMata, GamesFaseMataMata, "
            + "PontosTieBreakMataMata, SetsFaseFinal, GamesFaseFinal, PontosTieBreakFinal, SetsSoDaFinal, "
            + "GamesSoDaFinal, PontosTieBreakSoDaFinal, ContagemDeGames, TieBreakNaPenultima, "
            + "DesempateAmericano, PontuaNoRankingAmericano, "
            + "PrevisaoEncerramentoInscricoes, PrevisaoChaveamento, "
            + "RecadoAosInscritos, LinkGrupoWhatsApp, QuemMarcaPlacar, UsaCheckIn, UsaVotacaoDeMvp, PalpitometroEm";

        // 2. RECEBE OS DADOS E SALVA O TORNEIO
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create([Bind(CamposDaCriacao)] Torneio torneio, int[] categoriasSelecionadas, int[]? organizadoresSelecionados, string[]? nomesQuadras, IFormFile? capa, Dictionary<int, int?>? limiteCategoria, string? novoClubeNome = null,
            // A cidade do local, escrita junto com o nome. É dela que sai o estado do torneio
            // (Services/UfDoTorneio), e é o que faz o "Novo torneio aberto" ser mirado.
            string? novoClubeCidade = null, string? novoClubeEstado = null,
            bool querRegistroDeResultados = false, string? observacoesRegistro = null, string? chaveAcessoEscolhida = null,
            bool categoriaDeTimes = false, string? nomeCategoriaTimes = null,
            int? quantidadeTimes = null, int? quantidadeGruposTimes = null, int? classificadosPorGrupoTimes = null,
            // Caixa marcada por padrão na tela. Vem como `true` aqui também porque aba aberta
            // antes deste deploy não manda o campo, e o comportamento de sempre é abrir.
            bool abrirInscricoes = true,
            // A quadra preferida de cada categoria, em pares "categoriaDoCatálogo:posiçãoDa
            // Quadra" (ver Services/PreferenciaDeQuadra.Ler). Nulo = a seção ficou fechada,
            // que é o caso da maioria — e aí a grade escolhe quadra como sempre escolheu.
            string[]? quadrasPreferidas = null,
            // ── O torneio em MAIS DE UM CLUBE (Services/SedesDoTorneio) ──
            // `clubesDoTorneio` são as sedes ALÉM do clube principal. `clubesQuadras` é o clube
            // de cada quadra, na mesma posição de `nomesQuadras` — os dois saem do mesmo laço de
            // JavaScript, e é isso que garante que as posições casem. `clubesCategorias` são
            // pares "categoriaDoCatálogo:clube". Nulos = torneio de uma sede só, o caso de todos
            // até hoje.
            int[]? clubesDoTorneio = null,
            string[]? clubesQuadras = null,
            string[]? clubesCategorias = null,
            // TRETA (25/11/2026, TRETA.md): torneio-festa com chave DTN — fora do ranking, tie-break
            // no 5x5 e os últimos de cada grupo de toda categoria no DTN. O par da Finalíssima se
            // escolhe depois, na gestão de cada categoria.
            bool treta = false,
            // A CAIXA "a final tem regra própria" (12/09/2026). ⚠️ Ela precisa vir no POST
            // porque ESCONDER NÃO É NÃO ENVIAR: o `<div hidden>` da tela manda o valor padrão
            // dos campos igual, e sem esta pergunta todo torneio novo nasceria com uma final
            // de 9 games que ninguém pediu. Ver Torneio.GamesSoDaFinal.
            //
            // `bool` normal (e não `bool?` como na edição) porque aqui não existe dado gravado
            // a preservar: o torneio está nascendo, e o pior caso da caixa ausente é ele nascer
            // sem o desvio — que é o padrão de qualquer jeito.
            bool finalSeparada = false,
            bool mesmaDuracaoEmTodasAsFases = true)
        {
            var criadorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

            // A mesma trava do GET, agora no servidor. A tela esconde o formato Oficial de quem
            // não pode, mas POST montado à mão não passa por tela nenhuma — e é justamente
            // quem quer lotar o sistema que não usa o formulário.
            //
            // ⚠️ A pergunta leva o FORMATO junto: o Americano é livre, o Oficial não.
            if (!PermissaoDeOrganizador.PodeCriarTorneio(
                    await _context.Jogadores.FindAsync(criadorId), torneio.Formato))
            {
                TempData["Erro"] = PermissaoDeOrganizador.ComoPedirOPerfil;
                return RedirectToAction(nameof(Index));
            }

            // POST montado à mão pode mandar qualquer texto no modo de quem marca placar.
            // Modo desconhecido não abre nada — e também não é gravado: cai no padrão.
            if (!QuemMarcaOPlacar.Existe(torneio.QuemMarcaPlacar))
            {
                torneio.QuemMarcaPlacar = QuemMarcaOPlacar.Organizacao;
                ModelState.Remove(nameof(Torneio.QuemMarcaPlacar));
            }

            // E o mesmo pro alcance do palpitômetro (Services/AlcanceDoPalpitometro). Texto
            // desconhecido gravado deixaria a tela de gestão com os quatro rádios apagados, e
            // ninguém descobriria o que o torneio faz sem abrir a lista de jogos.
            torneio.PalpitometroEm = AlcanceDoPalpitometro.Normalizar(torneio.PalpitometroEm);
            ModelState.Remove(nameof(Torneio.PalpitometroEm));

            // ── As recusas vêm ANTES de qualquer gravação ────────────────────────────────
            // Inclusive antes de achar-ou-criar o clube: recusar depois deixaria um clube
            // novo no catálogo a cada tentativa recusada.
            async Task<IActionResult> Recusar(string motivo)
            {
                ViewBag.Erro = motivo;
                await PrepararTelaDeCriarAsync();
                // O que não é campo do Torneio e mora numa gaveta fechada: perdido, ninguém veria que sumiu.
                ViewBag.Treta = treta;
                ViewBag.FinalSeparada = finalSeparada;
                ViewBag.QuadrasPreferidas = quadrasPreferidas ?? [];
                ViewBag.QuerRegistro = querRegistroDeResultados;
                ViewBag.ObservacoesRegistro = observacoesRegistro;
                ViewBag.SedesDeCategoriaCopiadas = SedesDoTorneio.LerClubePorCategoria(
                    clubesCategorias, (clubesDoTorneio ?? []).Append(torneio.ClubeId).ToHashSet());
                ViewBag.NomesDeQuadraCopiados = (nomesQuadras ?? []).Select(n => n ?? "").ToList();
                ViewBag.SedesDeQuadraCopiadas = (clubesQuadras ?? []).Select(c => c ?? "").ToList();
                ViewBag.LimitesCopiados = (limiteCategoria ?? []).Where(l => l.Value > 0).ToDictionary(l => l.Key, l => l.Value!.Value);
                if (categoriaDeTimes)
                {
                    ViewBag.CategoriaDeTimesCopiada = new CategoriaDeTimesCopiadaVM
                    {
                        Nome = nomeCategoriaTimes ?? "Times",
                        Quantidade = quantidadeTimes,
                        Grupos = quantidadeGruposTimes,
                        Classificados = classificadosPorGrupoTimes,
                    };
                }
                // Sem isto, cada recusa apagava as categorias marcadas e o organizador
                // remarcava tudo de novo — oito cliques pra corrigir um campo de texto.
                ViewBag.CategoriasSelecionadas = categoriasSelecionadas ?? Array.Empty<int>();
                // Sem isto o formulário voltaria com as opções "pelo site" liberadas de novo,
                // e a recusa seguinte seria a mesma — o organizador em looping.
                bool conectado = _pagamentos.PodeReceberOnline(await _context.Jogadores.FindAsync(criadorId));
                ViewBag.RecebimentoConectado = conectado;

                // Rádio desativado não é enviado pelo navegador. Se o formulário voltasse com
                // "OnlinePix" marcado E desativado, o próximo envio viria SEM forma nenhuma e
                // o binder cairia no valor inicial do modelo — que é "OnlinePix" de novo. Ou
                // seja: recusa eterna, sem o organizador entender o que fazer.
                //
                // Corrigir só o objeto NÃO basta, e isso só apareceu testando no navegador: o
                // asp-for decide o marcado pelo ModelState (o que veio no POST), que ganha do
                // modelo. Tirar a chave de lá é o que faz a tela voltar em "Por fora".
                if (!conectado && torneio.CobraPeloSite)
                {
                    torneio.FormaPagamento = "Externo";
                    ModelState.Remove(nameof(Torneio.FormaPagamento));
                }

                return View(torneio);
            }

            // Nome é varchar(150) e o Postgres RECUSA o que passa — não corta. Quem cola a
            // descrição inteira do torneio no campo do nome perdia o formulário num erro 500.
            if (LimitesDeTexto.Problema(torneio.Nome, LimitesDeTexto.NomeDeTorneio, "O nome do torneio") is { } nomeLongo)
            {
                return await Recusar(nomeLongo);
            }

            // ⚠️ O NOME DA QUADRA É A IDENTIDADE DELA (ver Services/NomeDeQuadraUnico): a grade,
            // o link de transmissão e a troca de quadra acham a quadra POR NOME. Duas com o
            // mesmo nome fazem os três agirem sobre a errada, em silêncio. Recusado aqui pra o
            // organizador ler o motivo em vez de levar um erro do índice do banco na cara.
            if (nomesQuadras != null
                && NomeDeQuadraUnico.MotivoParaNaoSalvar(nomesQuadras,
                       maisDeUmClube: clubesDoTorneio is { Length: > 0 }) is { } quadraRepetida)
            {
                return await Recusar(quadraRepetida);
            }

            // ── O torneio em mais de um clube ────────────────────────────────────────────────
            // As sedes válidas são o clube PRINCIPAL mais as que o organizador acrescentou — e
            // só as que EXISTEM no banco. Sede que não passa por aqui é ignorada calada: é POST
            // desencontrado da tela, não escolha de ninguém.
            //
            // ⚠️ O PRINCIPAL PRECISA ENTRAR NA LISTA. Na tela, a primeira sede É o clube do
            // torneio, e a tabela de categoria×clube manda o Id REAL dele ("3:1") — só o seletor
            // das quadras é que manda vazio. Sem ele aqui, escolher "a 3ª joga no clube
            // principal" era descartado calado e a categoria nascia sem sede nenhuma.
            var sedesPermitidas = new HashSet<int>();
            if (clubesDoTorneio is { Length: > 0 })
            {
                var existem = await _context.Clubes
                    .Where(c => clubesDoTorneio.Contains(c.Id))
                    .Select(c => c.Id)
                    .ToListAsync();

                foreach (var clubeId in existem) sedesPermitidas.Add(clubeId);
                if (sedesPermitidas.Count > 0 && torneio.ClubeId > 0) sedesPermitidas.Add(torneio.ClubeId);
            }

            var clubePorCategoriaDoCatalogo = SedesDoTorneio.LerClubePorCategoria(clubesCategorias, sedesPermitidas);

            // Categoria num clube sem quadra nenhuma é recusado AQUI de propósito: a grade
            // sobreviveria (trata como "sem sede"), e é justamente por isso que precisa de
            // recusa — o organizador veria a tela salvar e o torneio faria o contrário calado.
            //
            // ⚠️ `?? ClubeId` porque quadra sem clube dito É do clube do torneio — a mesma regra
            // que Services/SedesDoTorneio aplica. Sem isso, um torneio com todas as quadras no
            // principal e a categoria também nele seria recusado por "clube sem quadra".
            if (sedesPermitidas.Count > 0
                && SedesDoTorneio.MotivoParaNaoSalvar(
                       Enumerable.Range(0, Math.Max(1, torneio.QuantidadeQuadras))
                           .Select(q => SedesDoTorneio.ClubeDaQuadraNaPosicao(clubesQuadras, q, sedesPermitidas)
                                        ?? (torneio.ClubeId > 0 ? torneio.ClubeId : (int?)null)),
                       clubePorCategoriaDoCatalogo.Values) is { } sedeSemQuadra)
            {
                return await Recusar(sedeSemQuadra);
            }

            // Preço negativo não estoura nada — e é justamente por isso que passava batido: a
            // cobrança some (PodeCobrar exige > 0) e o torneio fica anunciando "−R$ 50,00" pra
            // quem for se inscrever. Zero continua valendo: torneio de graça existe.
            if (torneio.PrecoInscricao < 0 || torneio.TaxaPorImpedimento < 0)
            {
                return await Recusar("Valor negativo não dá: use zero pra não cobrar nada.");
            }

            if (PrecoDaInscricao.ProblemaCom(torneio.PrecoSegundaInscricao) is { } problemaSegundoPreco)
            {
                return await Recusar(problemaSegundoPreco);
            }

            // Sem múltiplas categorias ninguém chega a uma segunda inscrição — guardar o valor
            // deixaria um preço escondido esperando pra valer sozinho se a chave fosse religada
            // meses depois.
            if (!torneio.PermiteMultiplasCategorias) torneio.PrecoSegundaInscricao = null;

            // "Pelo site" sem conta conectada era a armadilha mais cara que o sistema tinha:
            // o torneio nascia, as inscrições entravam e NENHUMA cobrança era criada, porque
            // PodeCobrar exige a conta. Nada disso aparecia — nem erro, nem aviso — e o
            // organizador só descobria ao ir atrás do dinheiro, com o torneio já rodando.
            // A tela também esconde as opções, mas a recusa precisa existir aqui: quem manda
            // o formulário na mão passaria direto pelo bloqueio do navegador.
            if (torneio.CobraPeloSite && torneio.PrecoInscricao > 0
                && _pagamentos.OQueFaltaParaReceber(await _context.Jogadores.FindAsync(criadorId)) is { } faltaConta)
            {
                return await Recusar($"{faltaConta} {ContaDeRecebimento.ComoResolver} " +
                    "Se preferir receber por fora, escolha essa opção em \"Como você vai receber as inscrições?\".");
            }

            // A chave escolhida é conferida antes de criar: recusar depois deixaria o torneio
            // no ar com uma chave que o organizador não pediu.
            if (torneio.Restrito && ChaveDeAcessoDoTorneio.ProblemaCom(chaveAcessoEscolhida) is { } problemaChave)
            {
                return await Recusar(problemaChave);
            }

            // TORNEIO DE UM TIME SÓ: o time precisa existir. O valor chega pelo POST e POST se
            // monta à mão — um id inventado viraria erro de chave estrangeira no SaveChanges,
            // ou seja, tela de erro 500 no lugar de uma frase. Zero vira nulo: `<select>` vazio
            // e "sem time" são a mesma intenção.
            if (torneio.TimeExclusivoId <= 0) torneio.TimeExclusivoId = null;
            if (torneio.TimeExclusivoId is int timeEscolhido
                && !await _context.Times.AnyAsync(t => t.Id == timeEscolhido))
            {
                return await Recusar("O time escolhido pra trancar a inscrição não existe mais. "
                    + "Escolha outro, ou deixe em branco pra abrir o torneio pra todo mundo.");
            }

            // O link do grupo vira um `href` na página do torneio. Endereço que não é o convite
            // do WhatsApp viraria um botão levando pra fora dele — e aceitar qualquer texto
            // aqui é o que transformaria o campo numa porta pra dentro da nossa página.
            if (GrupoDoTorneioNoWhatsApp.ProblemaCom(torneio.LinkGrupoWhatsApp) is { } problemaGrupo)
            {
                return await Recusar(problemaGrupo);
            }
            torneio.LinkGrupoWhatsApp = GrupoDoTorneioNoWhatsApp.Normalizar(torneio.LinkGrupoWhatsApp);

            // O álbum das fotos não tem campo NESTE formulário — torneio que está nascendo não
            // tem foto ainda, e o organizador preenche isso na gestão, depois que rolou. Mas o
            // model binder aceita a propriedade de qualquer POST montado à mão, então ela passa
            // pela mesma peneira dos outros: sem isto, o único caminho até o banco seria um que
            // ninguém confere.
            if (FotosDoTorneio.ProblemaCom(torneio.LinkDasFotos) is { } problemaFotos)
            {
                return await Recusar(problemaFotos);
            }
            torneio.LinkDasFotos = FotosDoTorneio.Normalizar(torneio.LinkDasFotos);

            // Torneio sem categoria nenhuma é um torneio em que NINGUÉM consegue se inscrever:
            // o formulário de inscrição escolhe a categoria, e sem opção não há o que escolher.
            // Ele era aceito em silêncio — o organizador compartilhava o link e descobria pelo
            // primeiro jogador que tentou entrar e não conseguiu. A caixa das categorias fica
            // no fim de um formulário longo, então passar batido é o caso comum, não o raro.
            // Torneio SÓ de times é válido: nele quem monta a lista é o organizador.
            if ((categoriasSelecionadas == null || categoriasSelecionadas.Length == 0) && !categoriaDeTimes)
            {
                return await Recusar("Escolha pelo menos uma categoria — é nela que os jogadores se inscrevem.");
            }

            // O formato vem de um radio, mas POST montado à mão pode mandar qualquer texto —
            // e um formato desconhecido criaria um torneio meio-Padrão que nenhuma tela sabe
            // sortear nem encerrar.
            if (!FormatoDoTorneio.Existe(torneio.Formato))
            {
                return await Recusar("Escolha o formato do torneio.");
            }

            // "Vale ponto no Ranking Americano" só existe no Americano — a caixa nem aparece no
            // formato Padrão. Vindo marcada num Padrão (aba antiga, POST à mão), some em vez de
            // recusar: é campo que não se aplica, não erro do organizador. E deixar gravado
            // criaria um torneio de chave cobrando por um ranking em que ele nunca entra.
            if (!FormatoDoTorneio.EhAmericano(torneio.Formato))
            {
                torneio.PontuaNoRankingAmericano = false;
            }

            // Categoria de times: a estrutura precisa fechar um quadro de mata-mata ANTES de
            // criar qualquer coisa — recusar depois deixaria o torneio no ar pela metade.
            if (categoriaDeTimes)
            {
                if (torneio.Formato != "Padrao")
                {
                    return await Recusar("Categoria de times só existe no formato padrão (grupos + mata-mata).");
                }
                if (CategoriaDeTimes.ProblemaNaConfiguracao(
                        quantidadeTimes, quantidadeGruposTimes, classificadosPorGrupoTimes) is { } problemaTimes)
                {
                    return await Recusar($"Categoria de times: {problemaTimes}");
                }
            }

            // Mesmo nome, mesmo organizador, torneio ainda de pé: quase sempre é o botão
            // apertado duas vezes (ver Services/NomeDoTorneio). Dois torneios iguais dividem
            // as inscrições entre si e ninguém sabe em qual entrar.
            var meusTorneioIds = await _context.TorneioOrganizadores
                .Where(o => o.JogadorId == criadorId)
                .Select(o => o.TorneioId)
                .ToListAsync();
            var meusTorneios = await _context.Torneios
                .Where(t => meusTorneioIds.Contains(t.Id))
                .Select(t => new { t.Nome, t.Status })
                .ToListAsync();

            if (NomeDoTorneio.JaExisteEntre(
                    meusTorneios.Select(t => (t.Nome, (string?)t.Status)), torneio.Nome) is { } jaExiste)
            {
                return await Recusar($"Você já tem um torneio chamado \"{jaExiste}\" em andamento. " +
                    "Use outro nome, ou continue no que já existe — ele está na sua lista de torneios.");
            }

            // O clube pode ser escrito na hora: numa base nova não existe nenhum, e um select
            // obrigatório e vazio impediria de criar o primeiro torneio.
            var clubeNovo = await CatalogoLocais.AcharOuCriarClubeAsync(
                _context, novoClubeNome, novoClubeCidade, novoClubeEstado);
            if (clubeNovo != null) torneio.ClubeId = clubeNovo.Id;

            // Sem clube o insert estouraria na chave estrangeira, com erro 500 e o formulário
            // inteiro perdido. Melhor recusar aqui, explicando o que fazer.
            //
            // O -1 é a opção "Meu clube não está na lista" (ver Create.cshtml) escolhida sem
            // escrever o nome: cai aqui igual ao 0 de quem não escolheu nada.
            if (torneio.ClubeId <= 0)
            {
                return await Recusar("Escolha o local na lista — ou, se ele não estiver lá, escolha "
                    + "\"Meu clube não está na lista\" e escreva o nome.");
            }

            // O local do torneio é o clube: pedir os dois era pedir o mesmo dado duas vezes.
            if (string.IsNullOrWhiteSpace(torneio.LocalTorneio))
            {
                torneio.LocalTorneio = clubeNovo?.Nome
                    ?? (await _context.Clubes.FindAsync(torneio.ClubeId))?.Nome;
            }

            // Validação de Segurança: Se for formato único, iguala todas as fases à Fase de Grupos
            if (torneio.FormatoUnico)
            {
                torneio.SetsFaseMataMata = torneio.SetsFaseGrupos;
                torneio.GamesFaseMataMata = torneio.GamesFaseGrupos;
                torneio.SetsFaseFinal = torneio.SetsFaseGrupos;
                torneio.GamesFaseFinal = torneio.GamesFaseGrupos;
                // O tie-break faz parte do formato: "todas as partidas com a mesma regra"
                // incluiria o número de pontos do 8x8, e deixá-lo de fora daria um torneio com
                // contagem nos grupos e nenhuma na final, sem ninguém ter pedido.
                torneio.PontosTieBreakMataMata = torneio.PontosTieBreakGrupos;
                torneio.PontosTieBreakFinal = torneio.PontosTieBreakGrupos;
                // "Todas as partidas com a mesma regra" inclui a final: deixar o desvio dela
                // de pé aqui daria um torneio de formato único com uma decisão de 3 sets que
                // ninguém pediu. Zero é o que desliga o desvio — ver Torneio.GamesSoDaFinal.
                torneio.SetsSoDaFinal = 0;
                torneio.GamesSoDaFinal = 0;
                torneio.PontosTieBreakSoDaFinal = 0;
            }

            // Caixa desmarcada: o desvio da final não existe, e os campos que vieram
            // escondidos junto com ela não gravam nada. Zero é o que desliga — ver
            // Torneio.GamesSoDaFinal. (O formato único, logo acima, já zerou por conta dele.)
            if (!finalSeparada)
            {
                torneio.SetsSoDaFinal = 0;
                torneio.GamesSoDaFinal = 0;
                torneio.PontosTieBreakSoDaFinal = 0;
            }

            // A CAIXA "Mesma duração em todas as fases" (19/11/2026, Services/DuracaoDaPartida).
            // Marcada — o padrão —, os campos escondidos que vieram junto não gravam nada: zero é
            // "igual aos grupos". Desmarcada, cada fase fica com o que veio, dentro da faixa do
            // campo (a tela já limita; isto é a fronteira pra POST montado à mão).
            if (mesmaDuracaoEmTodasAsFases)
            {
                torneio.TempoMataMataMinutos = 0;
                torneio.TempoSemifinalMinutos = 0;
                torneio.TempoFinalMinutos = 0;
            }
            else
            {
                torneio.TempoMataMataMinutos = Math.Clamp(torneio.TempoMataMataMinutos, 0, DuracaoDaPartida.MaximoDeMinutos);
                torneio.TempoSemifinalMinutos = Math.Clamp(torneio.TempoSemifinalMinutos, 0, DuracaoDaPartida.MaximoDeMinutos);
                torneio.TempoFinalMinutos = Math.Clamp(torneio.TempoFinalMinutos, 0, DuracaoDaPartida.MaximoDeMinutos);
            }

            // Como contar os games decide teto de placar e "já dá pra encerrar?", então um
            // valor inventado num POST montado à mão não pode passar: o que não for "Soma"
            // vira o "Ate" de sempre, que é o comportamento histórico.
            torneio.ContagemDeGames = ContagemDeGamesDoTorneio.Valido(torneio.ContagemDeGames);

            // Mesmo motivo, pro alvo do tie-break: número negativo ou absurdo num POST montado
            // à mão cai em "desligado", que é o comportamento de sempre (ver TieBreakDoJogo).
            torneio.PontosTieBreakGrupos = TieBreakDoJogo.AlvoValido(torneio.PontosTieBreakGrupos);
            torneio.PontosTieBreakMataMata = TieBreakDoJogo.AlvoValido(torneio.PontosTieBreakMataMata);
            torneio.PontosTieBreakFinal = TieBreakDoJogo.AlvoValido(torneio.PontosTieBreakFinal);
            torneio.PontosTieBreakSoDaFinal = TieBreakDoJogo.AlvoValido(torneio.PontosTieBreakSoDaFinal);

            // O torneio nasce ABERTO, a não ser que o organizador diga que ainda não quer
            // receber ninguém. Montar categoria, quadra e preço com o formulário já aceitando
            // gente é o caso comum de quem monta em duas sentadas — e a inscrição que entra no
            // meio disso pega o torneio pela metade.
            //
            // Nasce aberto (e não fechado) porque esse é o caminho de quem cria pra anunciar
            // agora, que é a maioria: inverter faria todo torneio precisar de um clique extra
            // pra existir de verdade, e o esquecimento seria silencioso — ninguém consegue se
            // inscrever e nada na tela explica por quê.
            torneio.Status = abrirInscricoes ? PortaDaInscricao.Aberta : PortaDaInscricao.Fechada;
            torneio.Codigo = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpper();
            // Escolhida pelo organizador quando ele digitou uma; sorteada quando deixou vazio.
            torneio.ChaveAcesso = torneio.Restrito ? ChaveDeAcessoDoTorneio.Definir(chaveAcessoEscolhida) : null;

            if (capa != null && capa.Length > 0)
            {
                var capaNova = await SalvarCapaAsync(capa);
                torneio.ImagemCapa = capaNova.Caminho;
                if (capaNova.DeuErro) TempData["ErroImagem"] = capaNova.Erro + " O torneio foi criado — dá pra pôr a capa depois, editando.";
            }

            // Salva o Torneio primeiro para gerar o ID dele
            // Treta: torneio-festa com chave DTN (TRETA.md). Formato segue Padrão de propósito —
            // os ~60 pontos que leem `Formato` tratam um valor novo de jeitos diferentes.
            if (treta)
            {
                torneio.ForaDoRanking = true;
                torneio.TieBreakNaPenultima = true;
            }
            _context.Torneios.Add(torneio);
            await _context.SaveChangesAsync();

            // Cria as quadras do torneio a partir da quantidade informada, usando o nome que o
            // organizador deu a cada uma (ou "Quadra A/B..." como fallback se deixou em branco).
            //
            // A lista guarda as quadras NA ORDEM em que o formulário as mostrou: é essa posição
            // que a preferência por categoria usa pra apontar a quadra, porque na hora em que a
            // caixinha foi marcada nenhuma delas tinha Id ainda.
            string alfabetoQuadras = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            int quantidadeQuadras = Math.Max(1, torneio.QuantidadeQuadras);
            var quadrasCriadas = new List<Quadra>();
            for (int q = 0; q < quantidadeQuadras && q < alfabetoQuadras.Length; q++)
            {
                string? nomeInformado = nomesQuadras != null && q < nomesQuadras.Length ? nomesQuadras[q]?.Trim() : null;
                string nomeQuadra = string.IsNullOrWhiteSpace(nomeInformado) ? $"Quadra {alfabetoQuadras[q]}" : nomeInformado;
                var quadraNova = new Quadra
                {
                    TorneioId = torneio.Id,
                    Nome = nomeQuadra,
                    // Nulo = no clube do torneio, que é o que toda quadra sempre foi. A posição
                    // aqui é a MESMA de `nomesQuadras` porque os dois campos saem do mesmo laço
                    // de JavaScript na tela — ver Services/SedesDoTorneio.
                    ClubeId = SedesDoTorneio.ClubeDaQuadraNaPosicao(clubesQuadras, q, sedesPermitidas),
                };
                _context.Quadras.Add(quadraNova);
                quadrasCriadas.Add(quadraNova);
            }
            await _context.SaveChangesAsync();

            // Quem criou o torneio já entra como organizador dele (o criadorId foi lido lá em
            // cima, junto com a checagem de nome repetido).
            _context.TorneioOrganizadores.Add(new TorneioOrganizador
            {
                TorneioId = torneio.Id,
                JogadorId = criadorId,
                NivelAcesso = "Criador"
            });

            // Co-organizadores escolhidos por CPF/Login na tela de criação
            if (organizadoresSelecionados != null)
            {
                foreach (var jogadorId in organizadoresSelecionados.Distinct())
                {
                    if (jogadorId == criadorId) continue;
                    _context.TorneioOrganizadores.Add(new TorneioOrganizador
                    {
                        TorneioId = torneio.Id,
                        JogadorId = jogadorId,
                        NivelAcesso = "Organizador"
                    });
                }
            }
            await _context.SaveChangesAsync();

            // Pega as categorias que o organizador marcou e salva na tabela Categoria do Torneio
            var semParNoRanking = new List<string>();
            int comParNoRanking = 0;
            // Categoria do CATÁLOGO → a categoria que nasceu dela neste torneio. É por aqui que
            // a preferência de quadra acha o Id novo: a caixinha marcada na tela conhece só o
            // id do catálogo, porque a categoria do torneio ainda não existia.
            var categoriasCriadas = new Dictionary<int, Categoria>();
            if (categoriasSelecionadas != null && categoriasSelecionadas.Length > 0)
            {
                foreach (var catId in categoriasSelecionadas)
                {
                    // Desligada entra na mesma vala do id que não existe: a tela não oferece,
                    // e o POST feito à mão não devolve a categoria pro ar por um atalho.
                    var catPadrao = await _context.CategoriasPadrao.FindAsync(catId);
                    if (catPadrao is { Ativa: true })
                    {
                        int? limite = limiteCategoria != null && limiteCategoria.TryGetValue(catId, out var l) && l is > 0 ? l : null;
                        var novaCategoria = new Categoria
                        {
                            TorneioId = torneio.Id,
                            Nome = catPadrao.Nome,
                            Codigo = catPadrao.Codigo,
                            LimiteDuplas = limite,
                            // Em que clube esta categoria joga, quando o torneio tem mais de um.
                            // Nulo = em qualquer quadra, que é o caso de todo torneio de uma
                            // sede só. A chave aqui é a categoria do CATÁLOGO, porque é só o que
                            // a tela conhecia na hora de marcar — esta aqui ainda não tinha Id.
                            ClubeId = clubePorCategoriaDoCatalogo.TryGetValue(catId, out var sedeDaCategoria)
                                ? sedeDaCategoria
                                : null,
                        };

                        // O de-para com o Ranking RS só é preenchido para quem PEDIU a conferência.
                        // O palpite é seguro aqui porque o nome vem do catálogo padrão, que sempre
                        // escreve o sexo ("2ª Categoria Masculina") — e é justamente o sexo que o
                        // Adivinhar exige pra casar (ver Services/CategoriaDoRankingRs).
                        //
                        // Aplicar o palpite calado seria errado, então ele NÃO é calado: a mensagem
                        // de sucesso diz quantas entraram, quais ficaram de fora, e onde revisar.
                        if (torneio.ValidarPeloRankingRs)
                        {
                            novaCategoria.RankingRsCategoriaId = CategoriaDoRankingRs.Adivinhar(catPadrao.Nome);
                            if (novaCategoria.RankingRsCategoriaId == null) semParNoRanking.Add(catPadrao.Nome);
                            else comParNoRanking++;
                        }

                        if (treta) novaCategoria.DuplasNoDtnPorGrupo = 1;
                        _context.Categorias.Add(novaCategoria);
                        categoriasCriadas[catId] = novaCategoria;
                    }
                }
                await _context.SaveChangesAsync();
            }

            // ── A quadra preferida de cada categoria ──────────────────────────────────────
            // Só agora: as duas pontas precisavam ter Id, e a tela só sabia falar em "categoria
            // do catálogo" e "a terceira quadra da lista". Par que não casa com nada (categoria
            // que não foi marcada, quadra além das que existem) é ignorado calado — é POST
            // desencontrado da tela, não escolha do organizador.
            //
            // A categoria de TIMES fica de fora aqui: ela não vem do catálogo e nasce sem par
            // pra oferecer na tela de criação. A preferência dela se escolhe na gestão do
            // torneio, onde toda categoria já existe com Id.
            foreach (var (doCatalogo, posicaoDaQuadra) in PreferenciaDeQuadra.Ler(quadrasPreferidas))
            {
                if (!categoriasCriadas.TryGetValue(doCatalogo, out var categoria)) continue;
                if (posicaoDaQuadra >= quadrasCriadas.Count) continue;

                _context.QuadrasDaCategoria.Add(new QuadraDaCategoria
                {
                    CategoriaId = categoria.Id,
                    QuadraId = quadrasCriadas[posicaoDaQuadra].Id,
                });
            }
            await _context.SaveChangesAsync();

            // Categoria de times (validada lá em cima, antes de qualquer gravação). Os times
            // em si são cadastrados depois, na tela de times do torneio.
            if (categoriaDeTimes)
            {
                _context.Categorias.Add(new Categoria
                {
                    TorneioId = torneio.Id,
                    Nome = string.IsNullOrWhiteSpace(nomeCategoriaTimes) ? "Times" : nomeCategoriaTimes.Trim(),
                    Codigo = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpper(),
                    DeTimes = true,
                    QuantidadeTimes = quantidadeTimes,
                    QuantidadeGrupos = quantidadeGruposTimes,
                    ClassificadosPorGrupo = classificadosPorGrupoTimes,
                });
                await _context.SaveChangesAsync();
            }

            // Pacote "nós registramos os resultados": vira uma solicitação, não uma compra.
            if (querRegistroDeResultados)
            {
                var problema = await CriarSolicitacaoRegistroAsync(torneio, observacoesRegistro);
                TempData[problema == null ? "Sucesso" : "Erro"] = problema
                    ?? "Torneio criado! Recebemos seu pedido de equipe para registrar os resultados "
                     + "e vamos confirmar a disponibilidade em breve.";
            }

            // Conferência pelo Ranking RS: diz o que foi decidido por palpite, pra não ser
            // surpresa. Só entra quando o organizador marcou — e não sobrescreve a mensagem do
            // pacote de registro de resultados, que é sobre dinheiro e vale mais.
            if (torneio.ValidarPeloRankingRs && TempData["Sucesso"] == null && TempData["Erro"] == null)
            {
                var recado = $"Torneio criado! As inscrições vão ser conferidas no {MarcaDoRanking.Nome} em "
                           + $"{comParNoRanking} categoria(s).";

                if (semParNoRanking.Count > 0)
                {
                    recado += $" Sem correspondência no ranking (não vão ser conferidas): "
                            + $"{string.Join(", ", semParNoRanking)}.";
                }

                TempData["Sucesso"] = recado + " Dá pra revisar categoria por categoria em Editar torneio.";
            }

            // ⚠️ O aviso "novo torneio aberto" NÃO sai daqui desde 07/08/2026 — ele sai da
            // APROVAÇÃO, no painel admin (AdminController.AprovarTorneio). Avisar na criação
            // entregaria à base inteira justamente o torneio que ninguém olhou ainda, que é o
            // contrário do que a aprovação existe pra fazer.
            //
            // Em compensação o organizador PRECISA saber que está esperando: sem esta frase
            // ele publica, não vê o torneio na listagem e conclui que quebrou. O recado vai
            // grudado no que já havia (Ranking RS, pacote de registro), nunca no lugar dele.
            var esperandoOk = " O torneio já está de pé e você pode compartilhar o link agora "
                + "mesmo — ele aparece na listagem e no aviso pra galera assim que a gente "
                + "conferir, o que costuma ser rápido.";

            TempData["Sucesso"] = TempData["Sucesso"] is string jaDito
                ? jaDito + esperandoOk
                : "Torneio criado!" + esperandoOk;

            // Avisa quem aprova. Sem isto o pedido ficaria esperando alguém lembrar de abrir o
            // painel — e o organizador esperando um OK que ninguém sabe que precisa dar.
            // (O mesmo aviso sai da duplicação de torneio, que também entra na fila.)
            await AvisarAdminsDeTorneioEsperandoAsync(torneio);

            return RedirectToAction("Details", new { id = torneio.Id });
        }

        // Autocomplete pra achar quem vai organizar o torneio. Usa a mesma busca do resto
        // do sistema (nome, apelido ou CPF completo, sem diferenciar maiúsculas) — antes
        // aqui era CPF parcial + login exato em maiúsculas, uma terceira regra própria.
        //
        // `categoriaId` é opcional e serve a UMA coisa: dizer quais dos achados já estão
        // inscritos SOZINHOS ali. Sem isso, escolher o parceiro pelo nome caía no mesmo beco
        // sem saída que o caminho por CPF já teve — o servidor recusa mandando marcar "juntar
        // com a inscrição que já existe", e a caixa nunca tinha aparecido, porque quem a fazia
        // aparecer era o CPF digitado. `ignorarDuplaId` é a dupla sendo editada: ela não pode
        // se acusar de já existir.
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> BuscarJogadorParaOrganizador(
            string termo, int? categoriaId = null, int? ignorarDuplaId = null)
        {
            if (string.IsNullOrWhiteSpace(termo) || termo.Trim().Length < 3) return Json(Array.Empty<object>());

            var achados = await BuscaJogador.BuscarAsync(_context, termo, limite: 8);

            // Uma consulta pros oito achados de uma vez, não uma por linha.
            var inscritosSozinhos = new Dictionary<int, string>();
            if (categoriaId is int cat && achados.Count > 0)
            {
                var repetidas = await InscricaoRepetida.ProcurarAsync(
                    _context, cat, achados.Select(j => j.Id), ignorarDuplaId);

                foreach (var r in InscricaoRepetida.QuePodemSerJuntadas(repetidas))
                {
                    inscritosSozinhos[r.JogadorId] = r.NomeJogador;
                }
            }

            return Json(achados.Select(j => new
            {
                j.Id,
                j.Nome,
                j.FotoPerfil,
                apelido = j.Apelido ?? "",
                // A tela mostra uma linha só: o apelido quando existir, senão o nome.
                exibicao = j.ComoChamar,
                // Ele já está inscrito sozinho nesta categoria? A tela oferece juntar.
                jaInscritoSozinho = inscritosSozinhos.ContainsKey(j.Id),
            }));
        }

        // Preenche sozinho os dados do jogador na tela de inscrição quando o CPF digitado já
        // existe. Exige CPF completo de propósito: com busca parcial daria pra varrer a base
        // e colher nome/celular/cidade de terceiros.
        //
        // ⚠️ TRÊS MUDANÇAS DE 10/08/2026, todas da mesma varredura de conformidade — porque
        // "exigir o CPF inteiro" não é a defesa que parecia:
        //
        //  1. POST, não GET. Com CPF na query string, o documento ia parar no log de acesso do
        //     Caddy, no histórico do navegador e no `Referer` de qualquer link clicado depois.
        //     O corpo do POST não vai pra nenhum dos três.
        //  2. Com trava por IP. CPF válido se GERA — o dígito verificador é uma conta, não um
        //     segredo. Sem limite, uma sessão logada varria a base inteira colhendo nome e
        //     telefone; com 60 por janela, varrer deixa de ser viável.
        //  3. CONTATO SÓ DO PRÓPRIO DONO. Nome e apelido são públicos (estão no ranking e na
        //     chave); celular e cidade não são. Quem digita o próprio CPF ("Sou eu") continua
        //     recebendo tudo pra preencher o formulário; pro CPF de terceiro vai só um "já
        //     está no cadastro dele", e quem completa é o servidor, na gravação. É a mesma
        //     regra que a busca por NOME já seguia (ver Services/BuscaJogador) — faltava aqui.
        [HttpPost]
        [Authorize]
        [EnableRateLimiting(TravaDeEntrada.PoliticaConsultaLogada)]
        public async Task<IActionResult> BuscarJogadorPorCpf(string cpf, int? categoriaId = null)
        {
            cpf = Documentos.SomenteDigitos(cpf);

            // CPF que não fecha o dígito verificador é dito na hora. Antes ele caía no mesmo
            // "não encontrado" de um CPF novo e legítimo, e a tela respondia "preencha os
            // dados abaixo" — convidando a pessoa a cadastrar alguém com CPF inventado, que é
            // exatamente como nasceu o jogador chamado "." no torneio real.
            if (!Documentos.CpfEhValido(cpf))
            {
                return Json(new { encontrado = false, cpfInvalido = Documentos.CpfTemFormatoValido(cpf) });
            }

            var jogador = await _context.Jogadores
                .Where(j => j.Cpf == cpf)
                .Select(j => new { j.Id, j.Nome, j.Apelido, j.Celular, j.Cidade, j.Estado })
                .FirstOrDefaultAsync();

            if (jogador == null) return Json(new { encontrado = false });

            // O CPF digitado é o de quem está logado? Só nesse caso o contato volta pra tela.
            bool souEu = jogador.Id == ObterJogadorIdLogado();

            // A categoria mais FORTE que a pessoa marcou no próprio cadastro (Preferências).
            // Serve pro aviso da inscrição: quem se diz 4ª e entra na 5ª ouve a pergunta antes
            // de confirmar. Não é trava — a trava por histórico é outra (RestricaoCategoria).
            var declaradas = await _context.JogadorCategorias
                .Where(c => c.JogadorId == jogador.Id)
                .Select(c => c.CategoriaPadrao.Nome)
                .ToListAsync();

            var maisForte = declaradas
                .OrderByDescending(EstatisticasService.OrdemCategoria)
                .FirstOrDefault();

            // Ele já está inscrito NESTA categoria? A tela avisa na hora em que o CPF é
            // digitado — antes valia o silêncio, e a pessoa só descobria depois de já existir
            // uma inscrição repetida. Sozinho vira oferta de juntar; com dupla fechada, um
            // não. Ver Services/InscricaoRepetida.
            var repetidas = categoriaId is int cat
                ? await InscricaoRepetida.ProcurarAsync(_context, cat, new[] { jogador.Id })
                : new List<InscricaoRepetida.Achado>();

            var solo = InscricaoRepetida.QuePodemSerJuntadas(repetidas).FirstOrDefault();
            var fechada = repetidas.FirstOrDefault(r => r.Situacao == InscricaoRepetida.Situacao.ComParceiro);

            return Json(new
            {
                encontrado = true,
                id = jogador.Id,
                nome = jogador.Nome,
                // A tela mostra "achamos: Fulano" — o apelido confirma que é quem se pensa.
                apelido = jogador.Apelido ?? "",
                // Contato de TERCEIRO não sai daqui (ver o aviso no topo da ação). O que a
                // tela precisa saber é só se o campo já está preenchido no cadastro dele:
                // com `tem*` ela tranca o campo e tira o `required`; sem, deixa digitar,
                // porque cadastro antigo pode não ter celular e a inscrição não pode empacar.
                celular = souEu ? jogador.Celular ?? "" : "",
                cidade = souEu ? jogador.Cidade ?? "" : "",
                estado = souEu ? jogador.Estado ?? "" : "",
                temCelular = !string.IsNullOrWhiteSpace(jogador.Celular),
                temCidade = !string.IsNullOrWhiteSpace(jogador.Cidade),
                temEstado = !string.IsNullOrWhiteSpace(jogador.Estado),
                categoriaDeclarada = maisForte ?? "",
                forcaDeclarada = EstatisticasService.OrdemCategoria(maisForte),
                jaInscritoSozinho = solo != null,
                jaInscritoComParceiro = fechada != null,
                parceiroAtual = fechada?.NomeDoParceiro ?? "",
            });
        }

        // Adiciona um co-organizador já cadastrado (achado por CPF/Login) na aba "Gerenciar Torneio"
        // ── Categorias de um torneio já publicado ─────────────────────────────────────────
        // Na criação a escolha é livre (ninguém inscrito). Depois, cada categoria pode ter
        // gente dentro — as regras de quando dá pra tirar moram em Services/CategoriasDoTorneio.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarCategoria(int torneioId, int categoriaPadraoId, int? limiteDuplas)
        {
            if (!await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();

            // `Ativa: false` é categoria tirada de circulação — vale onde já está, mas não
            // entra em torneio novo, nem por aqui.
            var catPadrao = await _context.CategoriasPadrao.FindAsync(categoriaPadraoId);
            if (catPadrao is not { Ativa: true })
            {
                TempData["Erro"] = "Categoria inválida.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId }, fragment: "categoriasDoTorneio");
            }

            // Casa pelo NOME, que é o que o jogador vê na tela: duas linhas com o mesmo nome
            // dividiriam os inscritos entre si e ninguém saberia em qual entrar.
            bool jaTem = await _context.Categorias
                .AnyAsync(c => c.TorneioId == torneioId && c.Nome == catPadrao.Nome);

            if (jaTem)
            {
                TempData["Erro"] = $"O torneio já tem a categoria \"{catPadrao.Nome}\".";
                return RedirectToAction("Details", "Torneios", new { id = torneioId }, fragment: "categoriasDoTorneio");
            }

            _context.Categorias.Add(new Categoria
            {
                TorneioId = torneioId,
                Nome = catPadrao.Nome,
                Codigo = catPadrao.Codigo,
                LimiteDuplas = limiteDuplas is > 0 ? limiteDuplas : null,
            });
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = $"Categoria \"{catPadrao.Nome}\" adicionada.";
            return RedirectToAction("Details", "Torneios", new { id = torneioId }, fragment: "categoriasDoTorneio");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        // CATEGORIA COM NOME PRÓPRIO (25/11/2026) — 🗣️ Rafael (Treta): "não tem branco, preto e
        // verde"; Felipe: "categoria fora do padrão, para ele categorizar como quiser".
        //
        // ⚠️ SÓ EM TORNEIO FORA DO RANKING: o ranking por categoria agrupa pelo NOME
        // (EstatisticasService), e um nome livre num torneio que conta inventaria uma categoria
        // de ranking que o catálogo não tem. No torneio-festa não há ranking pra bagunçar.
        public async Task<IActionResult> AdicionarCategoriaComNomeProprio(int torneioId, string? nome, int? limiteDuplas)
        {
            if (!await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();
            IActionResult Voltar() =>
                RedirectToAction("Details", "Torneios", new { id = torneioId }, fragment: "categoriasDoTorneio");

            var torneio = await _context.Torneios.FindAsync(torneioId);
            if (torneio == null) return NotFound();
            // ⚠️ Em torneio que CONTA, a categoria nasce fora do ranking (🗣️ Felipe, 01/12/2026: *"pode
            // liberar, já nascendo fora do ranking"*): o ranking agrupa pelo nome, e um nome livre
            // criaria uma categoria de ranking que o catálogo não tem. Até ali, era recusada.

            nome = (nome ?? "").Trim();
            // 50 = a coluna Categoria.Nome.
            if (nome.Length == 0 || nome.Length > 50)
            {
                TempData["Erro"] = "Dê um nome de até 50 letras pra categoria.";
                return Voltar();
            }

            // Mesmo motivo do AdicionarCategoria: dois nomes iguais dividem os inscritos.
            var nomeMinusculo = nome.ToLower();
            if (await _context.Categorias.AnyAsync(c => c.TorneioId == torneioId && c.Nome.ToLower() == nomeMinusculo))
            {
                TempData["Erro"] = $"O torneio já tem a categoria \"{nome}\".";
                return Voltar();
            }

            _context.Categorias.Add(new Categoria
            {
                TorneioId = torneioId,
                Nome = nome,
                // Código: as letras do nome, em maiúscula (a coluna aceita 50).
                Codigo = new string(nome.Where(char.IsLetterOrDigit).Take(40).ToArray()).ToUpperInvariant() is { Length: > 0 } cod
                    ? cod : "CAT",
                LimiteDuplas = limiteDuplas is > 0 ? limiteDuplas : null,
                ForaDoRanking = !torneio.ForaDoRanking,
                // Nasce já com DTN quando o torneio é Treta, como as do catálogo na criação.
                DuplasNoDtnPorGrupo = await _context.Categorias.AnyAsync(c =>
                    c.TorneioId == torneioId && c.PapelDaChave == null && c.DuplasNoDtnPorGrupo > 0) ? 1 : 0,
            });
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = $"Categoria \"{nome}\" adicionada.";
            return Voltar();
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoverCategoria(int categoriaId)
        {
            var categoria = await _context.Categorias
                .Include(c => c.Duplas)
                .Include(c => c.Torneio)
                .FirstOrDefaultAsync(c => c.Id == categoriaId);
            if (categoria == null) return NotFound();

            int torneioId = categoria.TorneioId;
            if (!await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();

            bool temGrupoOuJogo =
                await _context.Partidas.AnyAsync(p => p.CategoriaId == categoriaId)
                || await _context.Set<GrupoTorneio>().AnyAsync(g => g.CategoriaId == categoriaId)
                // Inscrição do Americano individual mora fora de `Duplas`.
                || await _context.InscricoesAmericanas.AnyAsync(i => i.CategoriaId == categoriaId);
            var motivo = CategoriasDoTorneio.MotivoParaNaoRemover(categoria, categoria.Torneio, temGrupoOuJogo);
            if (motivo == null)
            {
                var quantasSobram = await _context.Categorias.CountAsync(c => c.TorneioId == torneioId) - 1;
                motivo = CategoriasDoTorneio.MotivoParaNaoFicarSemNenhuma(quantasSobram);
            }

            if (motivo != null)
            {
                TempData["Erro"] = motivo;
                return RedirectToAction("Details", "Torneios", new { id = torneioId }, fragment: "categoriasDoTorneio");
            }

            var nome = categoria.Nome;
            _context.Categorias.Remove(categoria);
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = $"Categoria \"{nome}\" removida.";
            return RedirectToAction("Details", "Torneios", new { id = torneioId }, fragment: "categoriasDoTorneio");
        }

        // O limite de vagas muda sozinho, sem precisar tirar e pôr a categoria de volta —
        // "abriu mais uma quadra, cabem mais 4 duplas" é o ajuste mais comum do dia.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AtualizarLimiteCategoria(int categoriaId, int? limiteDuplas)
        {
            var categoria = await _context.Categorias.FirstOrDefaultAsync(c => c.Id == categoriaId);
            if (categoria == null) return NotFound();

            if (!await EhOrganizadorAsync(categoria.TorneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();

            categoria.LimiteDuplas = limiteDuplas is > 0 ? limiteDuplas : null;
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = categoria.LimiteDuplas == null
                ? $"\"{categoria.Nome}\" ficou sem limite de vagas."
                : $"\"{categoria.Nome}\" agora aceita {categoria.LimiteDuplas} dupla(s).";
            // Volta pra LINHA mexida, não pro topo (Felipe, 26/10/2026: *"ao alterar um e salvar, ele
            // volta para o inicio"*). O script do Details abre a aba Gerenciar e rola até ela.
            return RedirectToAction("Details", "Torneios", new { id = categoria.TorneioId }, fragment: $"categoria-{categoria.Id}");
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarOrganizador(int torneioId, int jogadorId)
        {
            var chamadorId = ObterJogadorIdLogado() ?? 0;
            if (!await EhOrganizadorAsync(torneioId, chamadorId)) return Forbid();

            if (!await EhOrganizadorAsync(torneioId, jogadorId))
            {
                _context.TorneioOrganizadores.Add(new TorneioOrganizador
                {
                    TorneioId = torneioId,
                    JogadorId = jogadorId,
                    NivelAcesso = "Organizador"
                });
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("Details", new { id = torneioId });
        }

        // ── Marcadores do torneio ─────────────────────────────────────────────────────────
        // Quem ADICIONA marcador é organizador (mesma porta do AdicionarOrganizador); o
        // marcador em si não adiciona ninguém. Papel e limites em Models/TorneioMarcador.

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AdicionarMarcador(int torneioId, int jogadorId)
        {
            if (!await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();

            // Organizador virar marcador seria só ruído: ele já pode tudo que o marcador
            // pode. E o Any antes do Add é o que faz o clique duplo não estourar na chave
            // composta (torneio, jogador).
            var jaEhMarcador = await _context.TorneioMarcadores
                .AnyAsync(m => m.TorneioId == torneioId && m.JogadorId == jogadorId);

            if (!jaEhMarcador && !await EhOrganizadorAsync(torneioId, jogadorId))
            {
                _context.TorneioMarcadores.Add(new TorneioMarcador
                {
                    TorneioId = torneioId,
                    JogadorId = jogadorId,
                });
                await _context.SaveChangesAsync();
                TempData["Sucesso"] = "Marcador adicionado: ele já pode abrir a Mesa de Controle e marcar os jogos.";
            }

            return RedirectToAction("Details", new { id = torneioId });
        }

        // Marcador é papel de UM evento — a pessoa que ajudou neste fim de semana não fica
        // com a chave da mesa pra sempre. Por isso remover existe desde o primeiro dia
        // (organizador não tem remoção; marcador roda por torneio).
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoverMarcador(int torneioId, int jogadorId)
        {
            if (!await EhOrganizadorAsync(torneioId, ObterJogadorIdLogado() ?? 0)) return Forbid();

            var marcador = await _context.TorneioMarcadores
                .FirstOrDefaultAsync(m => m.TorneioId == torneioId && m.JogadorId == jogadorId);

            if (marcador != null)
            {
                _context.TorneioMarcadores.Remove(marcador);
                await _context.SaveChangesAsync();
                TempData["Sucesso"] = "Marcador removido.";
            }

            return RedirectToAction("Details", new { id = torneioId });
        }
        // Aba "Gerenciar Torneio": edita os dados do torneio já criado (inclusive trocar a capa)
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(
            // `localTorneio` não é mais lido: o local do torneio É o clube (ver abaixo). Fica na
            // assinatura só pra aba aberta antes deste deploy não estourar por parâmetro extra.
            int id, string nome, string? localTorneio, DateTime? dataInicio, decimal precoInscricao, int clubeId,
            int quantidadeQuadras, string[]? nomesQuadras,
            bool permiteImpedimentos, bool permiteImpedimentoSextaNoite, bool permiteImpedimentoSabadoManha, bool permiteImpedimentoSabadoTarde,
            string? restricaoCategoria,
            IFormFile? capa,
            // Opcionais com valor padrão: assim um formulário antigo (aba aberta antes deste
            // deploy) continua salvando o resto em vez de estourar por parâmetro faltando.
            decimal? taxaPorImpedimento = null,
            // PARIDADE COM A TELA DE CRIAÇÃO (Felipe, 18/08/2026). Todos opcionais: aba antiga
            // em cache não manda o campo, e nulo aqui quer dizer "mantém o que está gravado" —
            // nunca "apaga". As regras de quando PODE mudar moram em MudancaDepoisDeAberto.
            int? limiteDuplasTotal = null, bool? limiteSemTeto = null,
            bool? permiteMultiplasCategorias = null, bool? pontuaNoRankingAmericano = null,
            bool? desempateAmericano = null, bool? excluirSeNaoPagar = null,
            string? chavePixOrganizador = null, string? recadoAosInscritos = null,
            // Convite do grupo no WhatsApp. Segue a mesma regra dos dois de cima: campo em
            // branco APAGA o link (e com ele o botão), que é como o organizador desfaz um
            // grupo que acabou.
            string? linkGrupoWhatsApp = null,
            // Onde as fotos do torneio foram parar. Mesma regra: campo em branco APAGA o link
            // (e com ele o botão), que é como o organizador desfaz um álbum que saiu do ar.
            string? linkDasFotos = null,
            // O @ de quem divulga o torneio, que assina a arte do jogo pro story. Mesma regra
            // dos dois de cima: campo em branco APAGA — e aí a arte sai sem a linha dele.
            string? instagramDoOrganizador = null,
            DateTime? previsaoEncerramentoInscricoes = null, DateTime? previsaoChaveamento = null,
            bool usaCheckIn = false,
            // ⚠️ `bool?` e não `bool`, ao contrário do usaCheckIn logo acima — e a diferença
            // existe porque este campo nasce LIGADO. Caixa desmarcada não vai no POST, então
            // um `bool` normal não distingue "o organizador desmarcou" de "esta aba foi aberta
            // antes do deploy e não tem o campo". No usaCheckIn os dois casos dão o mesmo
            // resultado (desligado, que é o padrão dele); aqui o segundo caso DESLIGARIA a
            // votação de todo torneio salvo por uma aba antiga, sem ninguém pedir. Nulo =
            // mantém o que está gravado, igual ao permiteImpedimentoQuintaNoite.
            bool? usaVotacaoDeMvp = null,
            // ⚠️ SEM `oculto` aqui, desde 18/08/2026: publicar e esconder o torneio saiu do
            // formulão de edição e virou botão próprio (AlternarVisibilidade). Caixa marcada
            // dentro de um form de 40 campos é caixa que se desmarca sem querer — e o que ela
            // desmarcava era o torneio inteiro sumindo, ou pior, aparecendo antes da hora.
            bool restrito = false, string? chaveAcessoEscolhida = null,
            // ---- TORNEIO DE UM TIME SÓ (16/09/2026) ----
            // O time que tranca a inscrição, ou nulo pra abrir pra todo mundo.
            //
            // ⚠️ VEM ACOMPANHADO de `timeExclusivoInformado`, e o par não é cerimônia: um
            // `int?` sozinho não distingue "o organizador escolheu «sem time»" de "esta aba foi
            // aberta antes do deploy e não tem o campo" — os dois chegam nulos. Sem o par,
            // salvar o preço numa aba antiga DESTRANCARIA o torneio, calado, e a próxima pessoa
            // de fora entraria normalmente. É a armadilha do `usaVotacaoDeMvp` e do
            // `VerPalpitometro`, agora no lado que abre uma porta em vez de desligar um aviso.
            //
            // ⚠️ E é por isso que aqui NÃO se copiou o `bool restrito` logo acima: aquele campo
            // tem a mesma exposição e sobrevive porque destrancar a CHAVE ainda deixa o torneio
            // visível do mesmo jeito. Aqui a trava é a única coisa que existe.
            int? timeExclusivoId = null, bool timeExclusivoInformado = false,
            // Formato das partidas. Nulo = aba antiga (sem os campos) ou campo em branco:
            // nesse caso o que está gravado FICA, em vez de virar zero e deixar a Mesa sem
            // limite nenhum.
            int? setsFaseGrupos = null, int? gamesFaseGrupos = null,
            int? setsFaseMataMata = null, int? gamesFaseMataMata = null,
            int? setsFaseFinal = null, int? gamesFaseFinal = null,
            // Nulo = aba antiga sem o campo: a contagem gravada FICA. Trocar pra "Ate" por
            // omissão mudaria a regra do jogo de um torneio em andamento, calado.
            string? contagemDeGames = null,
            // ATÉ QUANTOS PONTOS VAI O TIE-BREAK, por fase (12/09/2026). Nulo = a aba não tem o
            // campo (aberta antes deste deploy): o que está gravado FICA. Zero é "desligado", e
            // é um valor que o organizador escolhe de propósito — por isso nulo e zero não podem
            // significar a mesma coisa aqui.
            //
            // ⚠️ Editável com o torneio RODANDO, e é o caso de uso: ligar a contagem valendo
            // pros próximos jogos. Placar já gravado não muda — o que muda é o que a tela
            // oferece daqui pra frente, igual ao número de games logo acima.
            int? pontosTieBreakGrupos = null, int? pontosTieBreakMataMata = null,
            int? pontosTieBreakFinal = null,
            // A FINAL COM REGRA PRÓPRIA (12/09/2026). Ver Torneio.GamesSoDaFinal.
            //
            // ⚠️ `bool?` e NÃO `bool`, pelo mesmo motivo do `usaVotacaoDeMvp` lá em cima:
            // caixa desmarcada não vai no POST, então um `bool` normal não distingue "o
            // organizador desmarcou" de "esta aba foi aberta antes do deploy". O segundo caso
            // APAGARIA a regra da final de quem só queria trocar o nome do torneio, calado.
            // Nulo = o campo não veio, e o que está gravado FICA.
            bool? finalSeparada = null,
            int? setsSoDaFinal = null, int? gamesSoDaFinal = null,
            // Torneio.TieBreakNaPenultima (25/11/2026). `bool?` pelo mesmo motivo do de cima.
            bool? tieBreakNaPenultima = null,
            // Torneio.ForaDoRanking (25/11/2026). `bool?` pelo mesmo motivo.
            bool? foraDoRanking = null,
            // TIPO DO TORNEIO (25/11/2026): Padrao, Treta, Americano, AmericanoDuplas — ver
            // Services/TrocaDoTipoDoTorneio. Nulo = aba antiga, mantém.
            string? tipoDoTorneio = null,
            int? pontosTieBreakSoDaFinal = null,
            bool? mesmaDuracaoEmTodasAsFases = null,
            int? tempoMataMataMinutos = null, int? tempoSemifinalMinutos = null, int? tempoFinalMinutos = null,
            // Nulo = o campo não veio, e aí a forma gravada FICA. O rádio só é desenhado
            // enquanto o torneio não tem inscrito — ver FormaDePagamentoDoTorneio.
            string? formaPagamento = null,
            // Quem pode marcar placar (Services/QuemMarcaOPlacar). Nulo = aba antiga sem o
            // campo: o modo gravado FICA. Editável a qualquer momento, inclusive no meio do
            // torneio — abrir pros jogadores quando a mesa aperta é o caso de uso.
            string? quemMarcaPlacar = null,
            // Onde o palpitômetro vale (Services/AlcanceDoPalpitometro). Nulo = aba antiga sem
            // o campo: o alcance gravado FICA. Editável a qualquer momento, inclusive com o
            // torneio rolando — o palpite já dado continua gravado e contando no ranking, e o
            // que muda é só o que a tela oferece daqui pra frente.
            string? palpitometroEm = null,
            bool? ocultarQuemPalpitou = null,
            // "Só confirmo a inscrição depois de pago". Nulo = campo ausente (aba antiga, ou
            // torneio que não cobra pelo site e por isso nem desenha a chave): o que está
            // gravado FICA.
            bool? pagamentoObrigatorio = null,
            // Preço da 2ª categoria do mesmo jogador. Nulo = campo ausente (aba antiga, ou
            // torneio sem múltiplas categorias): o que está gravado FICA. Pra TIRAR o desconto
            // o organizador manda o campo vazio, que chega como string vazia → 0? não: o
            // binder devolve null. Ver `limparSegundoPreco` logo abaixo.
            decimal? precoSegundaInscricao = null,
            bool limparSegundoPreco = false,
            // Turno de QUINTA. A tela de gestão manda sempre (a linha existe escondida, e quem
            // decide se aparece é a data de início, ao vivo). Nulo = aba aberta antes deste
            // deploy: o que está gravado FICA, senão um impedimento que alguém já marcou e
            // pagou sumiria calado.
            bool? permiteImpedimentoQuintaNoite = null,
            int? tempoPrevistoPartidaMinutos = null, bool semHorarioPrevisto = false,
            // Até quando o organizador tem a quadra. O par com `dataFimInformada` existe porque
            // aqui nulo tem DOIS sentidos: "apaguei o limite de propósito" (campo em branco) e
            // "meu formulário nem tem esse campo" (aba aberta antes deste deploy). Sem a marca,
            // a segunda apagaria a primeira — a mesma armadilha do preço da 2ª categoria.
            DateTime? dataFim = null, bool dataFimInformada = false,
            // A janela de jogos, agora editável depois de criado: horário de quadra é das
            // primeiras coisas que o clube remarca. Nulo = campo ausente, e aí o que está
            // gravado FICA — trocar por 00:00 faria a grade abrir à meia-noite.
            TimeSpan? horaInicioDoDia = null, TimeSpan? horaInicioDiasSeguintes = null,
            TimeSpan? horaFimDoDia = null,
            // Validação pelo Ranking RS. As duas listas andam em par, posição a posição:
            // rankingCategoriaId[i] é a categoria DAQUI e rankingRsId[i] é a do ranking
            // (0 = "não validar esta"). Par de arrays, e não dicionário, porque é o que o
            // binder do ASP.NET monta a partir de campos repetidos num formulário comum.
            bool validarPeloRankingRs = false,
            int[]? rankingCategoriaId = null, int[]? rankingRsId = null,
            // A quadra preferida de cada categoria, em pares "categoria:posiçãoDaQuadra" (ver
            // Services/PreferenciaDeQuadra.Ler). O par com `quadrasPreferidasInformadas` existe
            // pelo mesmo motivo do `dataFimInformada`: caixa desmarcada não vai no POST, então
            // sem a marca "desmarquei todas" e "minha aba nem tem esse campo" chegariam iguais —
            // e a segunda apagaria a escolha inteira, calada.
            string[]? quadrasPreferidas = null, bool quadrasPreferidasInformadas = false)
        {
            // ⚠️ AS SEDES SAÍRAM DAQUI EM 08/09/2026 (pedido do Felipe: "move o editor de sedes
            // pra aba nova"). Em que clube cada quadra fica, em que clube cada categoria joga e
            // a folga pra atravessar a cidade agora têm POST próprio, na sub-aba "Quadras e
            // sedes" — ver TorneiosController.Inscricoes.AlterarSedesDoTorneio.
            //
            // Junto foi embora a marca `sedesInformadas`, que existia só pra impedir que um POST
            // sem os campos apagasse as sedes. Ela não faz falta porque este método NÃO ESCREVE
            // MAIS em `Quadra.ClubeId`, `Categoria.ClubeId` nem `MinutosParaTrocarDeClube` —
            // travado em SedesNaAbaDeQuadrasTests.Salvar_a_gestao_do_torneio_nao_mexe_em_sede_nenhuma.
            var jogadorId = ObterJogadorIdLogado() ?? 0;
            if (!await EhOrganizadorAsync(id, jogadorId)) return Forbid();

            var torneio = await _context.Torneios.FindAsync(id);
            if (torneio == null) return NotFound();

            if (LimitesDeTexto.Problema(nome, LimitesDeTexto.NomeDeTorneio, "O nome do torneio") is { } nomeLongo)
            {
                TempData["Erro"] = nomeLongo;
                return RedirectToAction("Details", new { id });
            }

            // A SEGUNDA PORTA do nome de quadra — a primeira é a criação. Ver
            // Services/NomeDeQuadraUnico: o nome é a identidade da quadra, e é por ele que a
            // grade, o link de transmissão e a troca de quadra a encontram.
            // ⚠️ `maisDeUmClube` vem do BANCO agora, e não do formulário: as sedes mudaram de
            // tela, mas a explicação continua tendo que ser a certa. Ela muda só o TEXTO da
            // recusa — num torneio de duas sedes o organizador cai aqui porque os dois clubes
            // têm uma "Quadra 1", e a saída dele é outra (pôr o clube no nome).
            bool torneioEmMaisDeUmClube = await _context.Quadras
                .AnyAsync(q => q.TorneioId == id && q.ClubeId != null && q.ClubeId != torneio.ClubeId);

            if (nomesQuadras != null
                && NomeDeQuadraUnico.MotivoParaNaoSalvar(nomesQuadras,
                       maisDeUmClube: torneioEmMaisDeUmClube) is { } quadraRepetida)
            {
                TempData["Erro"] = quadraRepetida;
                return RedirectToAction("Details", new { id });
            }

            if (precoInscricao < 0)
            {
                TempData["Erro"] = "Valor negativo não dá: use zero pra não cobrar nada.";
                return RedirectToAction("Details", new { id });
            }

            // O TIPO DO TORNEIO (25/11/2026, Services/TrocaDoTipoDoTorneio). Conferido ANTES de
            // gravar qualquer coisa, como a chave logo abaixo: recusa não deixa meio salvo.
            List<Categoria>? categoriasDoTipo = null;
            if (tipoDoTorneio != null)
            {
                categoriasDoTipo = await _context.Categorias.Where(c => c.TorneioId == id).ToListAsync();
                bool temInscricaoOuJogo =
                    await _context.Duplas.AnyAsync(d => d.Categoria.TorneioId == id)
                    || await _context.InscricoesAmericanas.AnyAsync(i => i.Categoria.TorneioId == id)
                    || await _context.Partidas.AnyAsync(p => p.TorneioId == id);
                var quem = await _context.Jogadores.FindAsync(jogadorId);
                if (TrocaDoTipoDoTorneio.Problema(torneio, categoriasDoTipo, tipoDoTorneio,
                        temInscricaoOuJogo, quem) is { } problemaDoTipo)
                {
                    TempData["Erro"] = problemaDoTipo;
                    return RedirectToAction("Details", new { id });
                }
            }

            // A chave é conferida ANTES de qualquer gravação: recusar depois deixaria o
            // torneio salvo pela metade, com o resto dos campos já alterados.
            if (restrito && ChaveDeAcessoDoTorneio.ProblemaCom(chaveAcessoEscolhida) is { } problemaChave)
            {
                TempData["Erro"] = problemaChave;
                return RedirectToAction("Details", new { id });
            }

            // Pelo mesmo motivo, e antes de gravar qualquer coisa: o link do grupo vira botão
            // na página do torneio, e endereço que não é convite do WhatsApp leva pra fora dele.
            if (GrupoDoTorneioNoWhatsApp.ProblemaCom(linkGrupoWhatsApp) is { } problemaGrupo)
            {
                TempData["Erro"] = problemaGrupo;
                return RedirectToAction("Details", new { id });
            }

            // E o mesmo pro álbum das fotos, que vira o botão "Ver as fotos" na página.
            if (FotosDoTorneio.ProblemaCom(linkDasFotos) is { } problemaFotos)
            {
                TempData["Erro"] = problemaFotos;
                return RedirectToAction("Details", new { id });
            }

            // ⚠️ RECUSA, e não normalização pra nulo. Sem esta conferência um erro de digitação
            // ("er padel", com espaço) viraria nulo em silêncio e APAGARIA o @ que estava certo —
            // e a arte voltaria a sair sem assinatura sem ninguém ter pedido.
            if (ArrobaDoInstagram.ProblemaCom(instagramDoOrganizador) is { } problemaDoArroba)
            {
                TempData["Erro"] = problemaDoArroba;
                return RedirectToAction("Details", new { id });
            }

            // Formato das partidas. Zero ou negativo é recusado ANTES de gravar: com zero
            // games a Mesa de Controle não deixaria marcar nem um ponto, e o organizador só
            // descobriria com a quadra ocupada.
            var formatoPedido = new[] {
                setsFaseGrupos, gamesFaseGrupos, setsFaseMataMata,
                gamesFaseMataMata, setsFaseFinal, gamesFaseFinal,
                // A regra própria da final entra na MESMA recusa, e só quando ela está ligada:
                // com a caixa desmarcada esses campos vêm em branco de propósito, e recusar
                // ali travaria a edição de quem nem usa o desvio.
                finalSeparada == true ? setsSoDaFinal : null,
                finalSeparada == true ? gamesSoDaFinal : null };
            if (formatoPedido.Any(v => v is <= 0))
            {
                TempData["Erro"] = "Sets e games precisam ser pelo menos 1.";
                return RedirectToAction("Details", new { id });
            }

            // Duração zerada faria a grade marcar todos os jogos no mesmo minuto. Quem não
            // quer horário nenhum tem a chave própria pra isso, logo abaixo.
            if (tempoPrevistoPartidaMinutos is <= 0)
            {
                TempData["Erro"] = "A duração de cada jogo precisa ser de pelo menos 1 minuto. "
                                 + "Pra jogar sem hora marcada, use \"Sem horário previsto\".";
                return RedirectToAction("Details", new { id });
            }

            // A duração de cada fase, quando a caixa "Mesma duração em todas as fases" veio
            // DESMARCADA. Mesma faixa do campo dos grupos na tela de gestão.
            if (mesmaDuracaoEmTodasAsFases == false
                && new[] { tempoMataMataMinutos, tempoSemifinalMinutos, tempoFinalMinutos }
                    .Any(m => m is int v && (v < 1 || v > DuracaoDaPartida.MaximoDeMinutos)))
            {
                TempData["Erro"] = $"A duração de cada fase precisa ficar entre 1 e {DuracaoDaPartida.MaximoDeMinutos} minutos.";
                return RedirectToAction("Details", new { id });
            }

            // ── A janela de jogos ────────────────────────────────────────────────────────
            // Vale o que veio no formulário; campo ausente (aba antiga) mantém o que está
            // gravado. As recusas olham o resultado FINAL, e não só o campo digitado: mexer
            // num horário só é o jeito mais fácil de deixar a janela torta em relação aos
            // outros dois.
            var inicioDoDia = horaInicioDoDia ?? torneio.HoraInicioDoDia;
            var inicioDosSeguintes = horaInicioDiasSeguintes ?? torneio.HoraInicioDiasSeguintes;
            var fimDoDia = horaFimDoDia ?? torneio.HoraFimDoDia;

            // Último jogo COMEÇANDO antes de o dia abrir não é janela curta: é janela que não
            // existe. A grade não teria como virar o dia e empilharia o torneio inteiro numa
            // data só, madrugada adentro (ver Services/GradeDeJogos). O erro típico é digitar
            // 07:00 no lugar de 19:00, e ele só apareceria depois do sorteio das chaves.
            if (fimDoDia <= inicioDoDia || fimDoDia <= inicioDosSeguintes)
            {
                TempData["Erro"] = "A hora do último jogo tem que ser depois das horas de abertura "
                                 + "— senão a grade não tem dia nenhum pra marcar os jogos.";
                return RedirectToAction("Details", new { id });
            }

            // Terminar antes de começar é erro de digitação, e ele não fica quieto: a previsão
            // passaria a avisar "os jogos não cabem" em todo torneio.
            var fimPedido = dataFimInformada ? dataFim : torneio.DataFim;
            if (fimPedido is DateTime ultimoDia && dataInicio is DateTime primeiroDia
                && ultimoDia.Date < primeiroDia.Date)
            {
                TempData["Erro"] = "A data de término não pode ser antes da data de início.";
                return RedirectToAction("Details", new { id });
            }

            // ── Trocar a forma de recebimento (só enquanto não há inscrito) ─────────────
            // Nulo ou igual ao que já está gravado não é troca: a aba antiga em cache não
            // manda o campo, e mexer aqui por omissão mudaria como o torneio cobra sem
            // ninguém ter pedido.
            if (formaPagamento != null && formaPagamento != torneio.FormaPagamento)
            {
                if (!FormaDePagamentoDoTorneio.Existe(formaPagamento))
                {
                    TempData["Erro"] = "Escolha como você vai receber as inscrições.";
                    return RedirectToAction("Details", new { id });
                }

                // Gestão Padelizou vive do split: por fora, a taxa da gestão não teria de onde
                // sair. Quem liga e desliga a gestão é o raiz (AdminController.AlternarGestaoPadelizou).
                if (torneio.GestaoPadelizou && formaPagamento == FormaDePagamentoDoTorneio.Externo)
                {
                    TempData["Erro"] = "Este torneio está na Gestão Padelizou, que recebe pelo site. Fale com o Padelizou pra mudar.";
                    return RedirectToAction("Details", new { id });
                }

                if (!FormaDePagamentoDoTorneio.PodeTrocar(await TemAlguemInscritoAsync(id)))
                {
                    TempData["Erro"] = FormaDePagamentoDoTorneio.PorqueTravou;
                    return RedirectToAction("Details", new { id });
                }

                // A mesma recusa da criação, pelo mesmo motivo: "pelo site" sem conta
                // conectada é o torneio rodando e NENHUMA cobrança nascendo, calado. A tela
                // já trava os rádios, mas quem manda o formulário na mão passaria direto.
                if (FormaDePagamentoDoTorneio.EhPeloSite(formaPagamento) && precoInscricao > 0
                    && _pagamentos.OQueFaltaParaReceber(await _pagamentos.ObterRecebedorTorneioAsync(id))
                        is { } faltaConta)
                {
                    TempData["Erro"] = $"{faltaConta} {ContaDeRecebimento.ComoResolver}";
                    return RedirectToAction("Details", new { id });
                }

                torneio.FormaPagamento = formaPagamento;
            }

            // ── Quem pode marcar placar — sem trava de inscrito, de propósito ───────────
            // Não é dinheiro nem contrato com quem entrou: é operação do dia. Modo
            // desconhecido (POST montado à mão) não grava — o que está salvo fica.
            if (quemMarcaPlacar != null && QuemMarcaOPlacar.Existe(quemMarcaPlacar))
                torneio.QuemMarcaPlacar = quemMarcaPlacar;

            // ── Onde o palpitômetro vale — mesma régua do vizinho de cima ───────────────
            // Alcance desconhecido (POST montado à mão, ou aba antiga sem o campo) não grava: o
            // que está salvo fica. Aqui o `Normalizar` NÃO serve — ele devolveria "Todas" e um
            // POST torto RELIGARIA o palpitômetro que o organizador desligou.
            if (AlcanceDoPalpitometro.Existe(palpitometroEm))
                torneio.PalpitometroEm = palpitometroEm!;

            // "Ocultar quem votou" (Torneio.OcultarQuemPalpitou). Nulo = aba antiga: fica o gravado.
            if (ocultarQuemPalpitou is bool ocultarNomes) torneio.OcultarQuemPalpitou = ocultarNomes;

            // ── "Só confirmo a inscrição depois de pago", agora editável ────────────────
            // A chave só existia na tela de CRIAÇÃO, e o Editar nunca a lia — o mesmo buraco
            // que a forma de recebimento tinha até hoje de manhã.
            //
            // ⚠️ Isso não é preciosismo: desligada, NENHUMA cobrança é gerada em lugar nenhum
            // (os dois únicos caminhos que criam cobrança de torneio passam por ela). Um
            // torneio que trocou pra "pelo site" com a chave desligada fica cobrando pelo site
            // só no nome — foi o que aconteceu no NATA PADEL TOUR, que nasceu "por fora".
            //
            // Vale pra quem se inscrever DAQUI PRA FRENTE: ligar não cria cobrança retroativa
            // pra quem já entrou, e a tela diz isso.
            if (pagamentoObrigatorio is bool exigePagar)
            {
                torneio.PagamentoObrigatorioNaInscricao = exigePagar;

                // "Aceito pagamento até o fechamento das inscrições" não é só desligar a
                // exigência: é PROMETER uma data. Ela vem do "Inscrições fecham em", que o
                // organizador preenche logo acima — assim a tela e a cobrança falam do mesmo
                // dia, e o prazo não fica em aberto por esquecimento.
                //
                // ⚠️ Sem data de encerramento não há prazo a gravar: prometer "até o
                // fechamento" quando ninguém marcou o fechamento seria promessa vazia. Ver
                // Services/PrazoParaPagar.
                torneio.PrazoPagamento = exigePagar ? null : previsaoEncerramentoInscricoes;
            }

            // ── Preço da 2ª categoria do mesmo jogador ──────────────────────────────────
            // Editável depois de criado desde o primeiro dia: três recursos hoje mostraram que
            // interruptor que só existe na tela de CRIAÇÃO vira beco (forma de recebimento,
            // reabrir inscrições e "só confirmo depois de pago").
            //
            // ⚠️ Desde 18/11/2026 quem AINDA NÃO PAGOU acompanha o preço novo ao salvar; quem
            // pagou (inteiro ou parte) fica com o que combinou. Ver Services/ReajusteDoPrecoDasInscricoes.
            if (limparSegundoPreco)
            {
                torneio.PrecoSegundaInscricao = null;
            }
            else if (precoSegundaInscricao is decimal segundoPreco)
            {
                if (PrecoDaInscricao.ProblemaCom(segundoPreco) is { } problemaPreco)
                {
                    TempData["Erro"] = problemaPreco;
                    return RedirectToAction("Details", new { id });
                }

                torneio.PrecoSegundaInscricao = segundoPreco;
            }

            torneio.Nome = nome;
            torneio.DataInicio = dataInicio;
            torneio.PrecoInscricao = precoInscricao;
            torneio.ClubeId = clubeId;

            // Só mexe no dia de término se o formulário disse que traz o campo — aí o nulo
            // dele é "apaguei o limite", e não "não tenho esse campo". Ver `dataFimInformada`.
            if (dataFimInformada) torneio.DataFim = dataFim;

            torneio.HoraInicioDoDia = inicioDoDia;
            torneio.HoraInicioDiasSeguintes = inicioDosSeguintes;
            torneio.HoraFimDoDia = fimDoDia;

            // Nulo = campo não veio (aba antiga em cache) — mantém o que já estava gravado.
            torneio.SetsFaseGrupos = setsFaseGrupos ?? torneio.SetsFaseGrupos;
            torneio.GamesFaseGrupos = gamesFaseGrupos ?? torneio.GamesFaseGrupos;
            torneio.SetsFaseMataMata = setsFaseMataMata ?? torneio.SetsFaseMataMata;
            torneio.GamesFaseMataMata = gamesFaseMataMata ?? torneio.GamesFaseMataMata;
            torneio.SetsFaseFinal = setsFaseFinal ?? torneio.SetsFaseFinal;
            torneio.GamesFaseFinal = gamesFaseFinal ?? torneio.GamesFaseFinal;

            torneio.PontosTieBreakGrupos = TieBreakDoJogo.AlvoValido(pontosTieBreakGrupos ?? torneio.PontosTieBreakGrupos);
            torneio.PontosTieBreakMataMata = TieBreakDoJogo.AlvoValido(pontosTieBreakMataMata ?? torneio.PontosTieBreakMataMata);
            torneio.PontosTieBreakFinal = TieBreakDoJogo.AlvoValido(pontosTieBreakFinal ?? torneio.PontosTieBreakFinal);
            torneio.TieBreakNaPenultima = tieBreakNaPenultima ?? torneio.TieBreakNaPenultima;
            torneio.ForaDoRanking = foraDoRanking ?? torneio.ForaDoRanking;
            // Depois das caixas soltas: escolher "Treta" ganha delas (é o que liga as duas).
            if (tipoDoTorneio != null && categoriasDoTipo != null)
                TrocaDoTipoDoTorneio.Aplicar(torneio, categoriasDoTipo, tipoDoTorneio);

            // A REGRA PRÓPRIA DA FINAL. Os três só mexem quando a caixa VEIO no formulário —
            // nulo é a aba antiga em cache, e aí o que está gravado fica (ver o comentário na
            // assinatura). Desmarcada, zera o trio inteiro: meio configurado é o estado que
            // faria uma edição futura reviver um desvio que o organizador desligou.
            if (finalSeparada == true)
            {
                torneio.SetsSoDaFinal = setsSoDaFinal ?? torneio.SetsSoDaFinal;
                torneio.GamesSoDaFinal = gamesSoDaFinal ?? torneio.GamesSoDaFinal;
                torneio.PontosTieBreakSoDaFinal =
                    TieBreakDoJogo.AlvoValido(pontosTieBreakSoDaFinal ?? torneio.PontosTieBreakSoDaFinal);
            }
            else if (finalSeparada == false)
            {
                torneio.SetsSoDaFinal = 0;
                torneio.GamesSoDaFinal = 0;
                torneio.PontosTieBreakSoDaFinal = 0;
            }

            // Só troca a contagem se o campo veio E é um valor que existe: um "Soma" mal
            // digitado virando "Ate" em silêncio mudaria como a Mesa fecha todo jogo.
            if (ContagemDeGamesDoTorneio.Existe(contagemDeGames))
            {
                torneio.ContagemDeGames = contagemDeGames!;
            }
            torneio.TempoPrevistoPartidaMinutos = tempoPrevistoPartidaMinutos ?? torneio.TempoPrevistoPartidaMinutos;

            // A caixa "Mesma duração em todas as fases" (Services/DuracaoDaPartida). Nula = aba
            // antiga, e o gravado FICA; marcada zera as três (= igual aos grupos), mesmo que os
            // campos escondidos tenham mandado número; desmarcada grava o que veio.
            if (mesmaDuracaoEmTodasAsFases == true)
            {
                torneio.TempoMataMataMinutos = 0;
                torneio.TempoSemifinalMinutos = 0;
                torneio.TempoFinalMinutos = 0;
            }
            else if (mesmaDuracaoEmTodasAsFases == false)
            {
                torneio.TempoMataMataMinutos = tempoMataMataMinutos ?? torneio.TempoMataMataMinutos;
                torneio.TempoSemifinalMinutos = tempoSemifinalMinutos ?? torneio.TempoSemifinalMinutos;
                torneio.TempoFinalMinutos = tempoFinalMinutos ?? torneio.TempoFinalMinutos;
            }

            // ⚠️ LIGAR "sem horário previsto" TEM QUE APAGAR o horário que já existe. A chave
            // só evitava marcar horário no sorteio SEGUINTE — quem sorteou antes e ligou
            // depois ficava com a tela se contradizendo: a faixa dizendo "os jogos não têm
            // horário" em cima de uma lista de jogos com hora marcada.
            //
            // Aconteceu de verdade em 07/08/2026, no "Americano das Gurias do Padel": 10 jogos
            // anunciando 00:54 às 04:14 da MADRUGADA pras jogadoras, num torneio que ia rodar
            // por ordem de chamada. Horário que ninguém vai cumprir é pior que horário nenhum.
            //
            // Só o que ainda não começou: jogo em quadra ou finalizado tem hora REAL, e isso é
            // registro do que aconteceu — não se apaga.
            bool virouPorOrdem = semHorarioPrevisto && !torneio.SemHorarioPrevisto;
            torneio.SemHorarioPrevisto = semHorarioPrevisto;

            if (virouPorOrdem)
            {
                var semHoraAgora = await _context.Partidas
                    .Where(p => p.TorneioId == id
                             && p.Status == "Agendada"
                             && p.HorarioInicioReal == null
                             && p.HorarioPrevisto != null)
                    .ToListAsync();

                foreach (var jogo in semHoraAgora) jogo.HorarioPrevisto = null;
            }

            // O local É o clube. A tela de edição pedia os dois — o mesmo dado duas vezes — e
            // eles podiam divergir: o cabeçalho do torneio mostra o LocalTorneio, então dava
            // pra anunciar um lugar e ter o torneio marcado em outro. O nome do clube manda.
            //
            // O parâmetro `localTorneio` continua na assinatura só pra aba antiga em cache não
            // estourar; o valor dela é ignorado de propósito.
            var clubeEscolhido = await _context.Clubes.FindAsync(clubeId);
            if (clubeEscolhido != null) torneio.LocalTorneio = clubeEscolhido.Nome;
            // ⚠️ A QUANTIDADE NÃO SE GRAVA AQUI — sai da reconciliação lá embaixo, como o número
            // de linhas que sobrou (09/09/2026). Antes era o número digitado, e ele podia
            // discordar da lista (30 digitado, 26 criadas pelo alfabeto); com os campos fora
            // desta tela, gravaria ZERO. A quantidade é a lista, sempre — ver Planejamento.
            torneio.PermiteImpedimentos = permiteImpedimentos;

            // A TAXA DE IMPEDIMENTO passou a ser editável com o torneio já aberto (Felipe,
            // 18/08/2026) — o preço da inscrição já era, e deixar só ela presa na tela de
            // criação era o mesmo beco de sempre: interruptor que só existe no cadastro vira
            // "não dá pra mudar".
            //
            // ⚠️ Nulo = campo não veio (aba antiga em cache), e aí mantém o que está gravado.
            // Zero é escolha explícita: "parei de cobrar por impedimento".
            //
            // ⚠️ Como o preço da inscrição, a taxa nova vale pra quem ainda não pagou (ver
            // Services/ReajusteDoPrecoDasInscricoes). Quem avisa na tela é Services/AvisoDeMudancaDePreco.
            if (taxaPorImpedimento is decimal novaTaxa)
            {
                if (novaTaxa < 0)
                {
                    TempData["Erro"] = "A taxa por impedimento não pode ser negativa.";
                    return RedirectToAction("Details", new { id });
                }

                torneio.TaxaPorImpedimento = novaTaxa;
            }

            // ── PARIDADE COM A CRIAÇÃO ────────────────────────────────────────────────────
            // Nulo = campo não veio (aba antiga): mantém o gravado. Nunca apaga por omissão.
            int inscricoesJaFeitas =
                await _context.Duplas.CountAsync(d => d.Categoria.TorneioId == id)
                + await _context.InscricoesAmericanas.CountAsync(i => i.Categoria.TorneioId == id);

            // ⚠️ O limite tem trava própria: baixar abaixo de quem já entrou não apaga
            // ninguém — faz o torneio se comportar como lotado, em silêncio.
            // `limiteSemTeto` existe porque "vazio" no número já quer dizer "não veio o campo";
            // sem um sinal separado não daria pra TIRAR o limite depois de posto.
            if (limiteSemTeto == true)
            {
                torneio.LimiteDuplasTotal = null;
            }
            else if (limiteDuplasTotal.HasValue)
            {
                if (MudancaDepoisDeAberto.ProblemaComOLimite(limiteDuplasTotal, inscricoesJaFeitas) is { } problemaLimite)
                {
                    TempData["Erro"] = problemaLimite;
                    return RedirectToAction("Details", new { id });
                }

                torneio.LimiteDuplasTotal = limiteDuplasTotal;
            }

            if (permiteMultiplasCategorias.HasValue)
            {
                torneio.PermiteMultiplasCategorias = permiteMultiplasCategorias.Value;
                // Mesma amarração da criação: sem múltiplas categorias não existe segundo preço.
                if (!torneio.PermiteMultiplasCategorias) torneio.PrecoSegundaInscricao = null;
            }

            if (pontuaNoRankingAmericano.HasValue) torneio.PontuaNoRankingAmericano = pontuaNoRankingAmericano.Value;
            if (excluirSeNaoPagar.HasValue) torneio.ExcluirSeNaoPagar = excluirSeNaoPagar.Value;
            if (desempateAmericano.HasValue) torneio.DesempateAmericano = desempateAmericano.Value;
            torneio.RestricaoCategoria = string.IsNullOrEmpty(restricaoCategoria) ? "Livre" : restricaoCategoria;
            torneio.ValidarPeloRankingRs = validarPeloRankingRs;
            await SalvarDeParaDoRankingAsync(id, rankingCategoriaId, rankingRsId);
            // Nulo = aba aberta antes deste deploy, que não tem o campo. Mantém o que está
            // gravado em vez de desligar.
            if (permiteImpedimentoQuintaNoite is bool quinta) torneio.PermiteImpedimentoQuintaNoite = quinta;
            torneio.PermiteImpedimentoSextaNoite = permiteImpedimentoSextaNoite;
            torneio.PermiteImpedimentoSabadoManha = permiteImpedimentoSabadoManha;
            torneio.PermiteImpedimentoSabadoTarde = permiteImpedimentoSabadoTarde;

            // Campo em branco vira null, não string vazia: é a diferença entre "o organizador
            // não pôs recado" e "pôs um recado vazio", e a tela decide o que mostrar por isso.
            torneio.ChavePixOrganizador = string.IsNullOrWhiteSpace(chavePixOrganizador) ? null : chavePixOrganizador.Trim();
            torneio.RecadoAosInscritos = string.IsNullOrWhiteSpace(recadoAosInscritos) ? null : recadoAosInscritos.Trim();
            // Já passou pela recusa lá em cima; aqui só falta guardar em formato único (com
            // https na frente), pra o botão não depender de como o organizador colou.
            torneio.LinkGrupoWhatsApp = GrupoDoTorneioNoWhatsApp.Normalizar(linkGrupoWhatsApp);
            torneio.LinkDasFotos = FotosDoTorneio.Normalizar(linkDasFotos);
            torneio.InstagramDoOrganizador = ArrobaDoInstagram.Normalizar(instagramDoOrganizador);
            torneio.PrevisaoEncerramentoInscricoes = previsaoEncerramentoInscricoes;
            torneio.PrevisaoChaveamento = previsaoChaveamento;
            // Caixa desmarcada não vai no POST, então o `false` do parâmetro é o "desliguei".
            torneio.UsaCheckIn = usaCheckIn;
            // Nulo = aba aberta antes deste deploy, que não tem o campo: mantém o que está
            // gravado em vez de desligar a votação sem ninguém ter pedido.
            if (usaVotacaoDeMvp is bool querMvp) torneio.UsaVotacaoDeMvp = querMvp;

            // ---- Torneio restrito (chave de acesso), agora editável ----
            // Só se decidia isso na criação, e "esqueci de marcar restrito" obrigava a criar
            // outro torneio e reinscrever todo mundo.
            //
            // A regra delicada é o campo VAZIO com o torneio já restrito: significa "não quis
            // mexer na chave", e não "apaga a chave". Trocar a chave sozinho aqui derrubaria
            // quem já recebeu a antiga no grupo do WhatsApp.
            if (restrito)
            {
                torneio.Restrito = true;
                var chaveDigitada = ChaveDeAcessoDoTorneio.Normalizar(chaveAcessoEscolhida);
                if (chaveDigitada != null) torneio.ChaveAcesso = chaveDigitada;
                else if (string.IsNullOrWhiteSpace(torneio.ChaveAcesso)) torneio.ChaveAcesso = ChaveDeAcessoDoTorneio.Sortear();
            }
            else
            {
                // Deixou de ser restrito: a chave sai junto. Guardá-la seria manter uma senha
                // que não tranca nada e que voltaria a valer sozinha se ele religasse.
                torneio.Restrito = false;
                torneio.ChaveAcesso = null;
            }

            // ---- Torneio de um time só, também editável ----
            // Mesmo motivo do restrito logo acima: "esqueci de marcar" não pode obrigar a
            // recriar o torneio e perder o link já compartilhado. E abre o caminho contrário,
            // que é o mais pedido: o interno do time que decidiu aceitar convidado.
            //
            // ⚠️ A trava sai/entra só quando a TELA MANDOU o campo — ver o par de parâmetros lá
            // em cima. Aba antiga não destranca torneio nenhum.
            //
            // ⚠️ Mudar isto NÃO mexe em quem já está inscrito, de propósito (decisão do Felipe):
            // a trava vale na porta. Trancar um torneio que já tem gente de fora dentro não
            // expulsa ninguém — só impede os próximos.
            if (timeExclusivoInformado)
            {
                if (timeExclusivoId <= 0) timeExclusivoId = null;

                if (timeExclusivoId is int timeEscolhido
                    && !await _context.Times.AnyAsync(t => t.Id == timeEscolhido))
                {
                    TempData["Erro"] = "O time escolhido pra trancar a inscrição não existe mais. "
                        + "Escolha outro, ou deixe em branco pra abrir o torneio pra todo mundo.";
                    return RedirectToAction("Details", new { id });
                }

                torneio.TimeExclusivoId = timeExclusivoId;
            }

            // ⚠️ `Oculto` NÃO se mexe aqui, de propósito. Era `torneio.Oculto = restrito &&
            // oculto`, e essa linha fazia duas coisas erradas de uma vez: prendia o esconder ao
            // restrito (o torneio ABERTO que ainda não foi divulgado — o caso comum — não tinha
            // como ficar escondido) e deixava um salvamento qualquer da edição publicar o
            // torneio sem ninguém pedir. Agora quem manda na visibilidade é o botão
            // AlternarVisibilidade, e desligar o restrito não revela mais nada sozinho.

            if (capa != null && capa.Length > 0)
            {
                // Falhou o processamento: fica a capa antiga. Zerar aqui apagaria a arte do
                // torneio por causa de um envio que não deu certo.
                var capaSalva = await SalvarCapaAsync(capa);
                if (capaSalva.Salvou) torneio.ImagemCapa = capaSalva.Caminho;
                else if (capaSalva.DeuErro) TempData["ErroImagem"] = capaSalva.Erro;
            }

            // A preferência de quadra antiga sai INTEIRA antes de mexer nas quadras, e é
            // regravada logo abaixo a partir do que veio da tela. Regravar tudo (em vez de
            // comparar e ajustar) é o que faz a tela ser a verdade — e é também o que limpa
            // sozinha a escolha que apontava pra uma quadra que este mesmo salvamento remove.
            if (quadrasPreferidasInformadas)
            {
                _context.QuadrasDaCategoria.RemoveRange(
                    await _context.QuadrasDaCategoria.Where(q => q.Categoria.TorneioId == id).ToListAsync());
            }

            // Reconcilia a lista de Quadras com a nova quantidade/nomes (por posição).
            // `quadrasPorPosicao` é essa mesma ordem, e é ela que traduz a caixinha marcada na
            // tela ("a terceira quadra") na quadra de verdade — inclusive quando a terceira
            // está nascendo agora.
            //
            // ⚠️ SÓ QUANDO A TELA MANDOU QUADRA (09/09/2026). Nome e quantidade SAÍRAM desta tela
            // — o lugar único de quadra passou a ser o planejador (TorneiosController.
            // Planejamento), com local e janela por quadra. O navegador agora manda este POST
            // sem os dois campos: `quantidadeQuadras` chega 0 e `nomesQuadras` chega VAZIO — não
            // nulo: pra parâmetro de topo de tipo coleção, o model binder entrega uma coleção
            // vazia quando o campo não vem. A guarda de 09/09 perguntava `!= null`, era sempre
            // verdadeira, e o `Math.Max(1, 0)` APAGAVA todas as quadras menos uma, calado, no
            // meio de um salvamento de preço (achado no ensaio do Er, 10/09/2026 — ver
            // EditarNaoApagaAsQuadrasTests). A reconciliação fica (o Create partilha a receita e
            // há chamadores que ainda mandam quantidade), mas só corre quando algo veio DE FATO.
            var quadrasAtuais = await _context.Quadras.Where(q => q.TorneioId == id).OrderBy(q => q.Id).ToListAsync();
            var quadrasPorPosicao = new List<Quadra>();
            bool quadrasInformadas = nomesQuadras is { Length: > 0 } || quantidadeQuadras > 0;
            if (!quadrasInformadas) quadrasPorPosicao.AddRange(quadrasAtuais);

            string alfabetoQuadras = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            int quantidade = quadrasInformadas ? Math.Max(1, quantidadeQuadras) : 0;
            for (int i = 0; i < quantidade && i < alfabetoQuadras.Length; i++)
            {
                string? nomeInformado = nomesQuadras != null && i < nomesQuadras.Length ? nomesQuadras[i]?.Trim() : null;
                string nomeQuadra = string.IsNullOrWhiteSpace(nomeInformado) ? $"Quadra {alfabetoQuadras[i]}" : nomeInformado;

                // ⚠️ O CLUBE DA QUADRA NÃO SE ESCREVE AQUI (08/09/2026). Esta tela cuida do NOME
                // e da QUANTIDADE; onde a quadra fica é a sub-aba "Quadras e sedes". A quadra
                // que nasce agora fica sem clube = "no clube do torneio", que é o certo: quem
                // acabou de criá-la ainda não disse onde ela fica, e chutar a sede alugada
                // mandaria jogo pra um lugar que o organizador não escolheu.
                if (i < quadrasAtuais.Count)
                {
                    quadrasAtuais[i].Nome = nomeQuadra;
                    quadrasPorPosicao.Add(quadrasAtuais[i]);
                }
                else
                {
                    var quadraNova = new Quadra { TorneioId = id, Nome = nomeQuadra };
                    _context.Quadras.Add(quadraNova);
                    quadrasPorPosicao.Add(quadraNova);
                }
            }
            if (quadrasInformadas && quadrasAtuais.Count > quantidade)
            {
                _context.Quadras.RemoveRange(quadrasAtuais.Skip(quantidade));
            }

            // A quantidade É a lista (regra 1 do planejador). Sem quadra informada, fica o que
            // está — que já é o número de linhas, mantido pelo planejador.
            if (quadrasInformadas) torneio.QuantidadeQuadras = quadrasPorPosicao.Count;

            // Quem ainda não pagou acompanha o preço salvo agora (inscrição, segunda inscrição e
            // taxa de impedimento). Ver Services/ReajusteDoPrecoDasInscricoes.
            int inscricoesReajustadas = await ReajusteDoPrecoDasInscricoes.AplicarAsync(_context, torneio);

            await _context.SaveChangesAsync();

            // Agora as quadras novas têm Id, e a preferência pode ser gravada.
            //
            // ⚠️ A categoria é conferida contra ESTE torneio: o valor vem do navegador, e sem a
            // conferência um POST montado à mão gravaria preferência na categoria de outro
            // organizador — que a grade dele obedeceria no sorteio seguinte.
            if (quadrasPreferidasInformadas)
            {
                var categoriasDaqui = (await _context.Categorias
                    .Where(c => c.TorneioId == id).Select(c => c.Id).ToListAsync()).ToHashSet();

                foreach (var (categoriaId, posicaoDaQuadra) in PreferenciaDeQuadra.Ler(quadrasPreferidas))
                {
                    if (!categoriasDaqui.Contains(categoriaId)) continue;
                    if (posicaoDaQuadra >= quadrasPorPosicao.Count) continue;

                    _context.QuadrasDaCategoria.Add(new QuadraDaCategoria
                    {
                        CategoriaId = categoriaId,
                        QuadraId = quadrasPorPosicao[posicaoDaQuadra].Id,
                    });
                }

                await _context.SaveChangesAsync();
            }

            // Em que clube cada categoria joga. Só quando a tela mandou o campo — o motivo é o
            // mesmo da preferência de quadra logo acima, e aqui doeria mais: apagar a sede da
            // categoria não a deixa sem escolha, deixa a grade livre pra mandá-la pro OUTRO
            // clube na próxima vez que alguém refizesse a grade.
            //
            // ⚠️ A categoria é conferida contra ESTE torneio pelo mesmo motivo da preferência:
            // o valor vem do navegador.
            TempData["Sucesso"] = "Dados do torneio atualizados!" + ReajusteDoPrecoDasInscricoes.Frase(inscricoesReajustadas);
            return RedirectToAction("Details", new { id });
        }

        // PEDIR A LIBERAÇÃO DO TORNEIO OFICIAL.
        //
        // Até aqui a recusa mandava a pessoa "falar com a gente pelo WhatsApp". Funciona, e
        // vaza gente: quem decidiu criar um torneio às 23h de um domingo não abre conversa com
        // desconhecido — fecha o app. Um toque transforma a recusa numa fila, e a fila é o que
        // o admin consegue resolver em dois minutos no dia seguinte.
        //
        // ⚠️ Não mexe em permissão nenhuma: só registra que a pessoa quer. Quem libera é o
        // admin raiz, na tela dele (AdminController.Organizadores).
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SolicitarPerfilDeOrganizador(string? motivo, string? voltarPara = null)
        {
            var jogador = await _context.Jogadores.FindAsync(ObterJogadorIdLogado() ?? 0);
            if (jogador == null) return Forbid();

            if (PermissaoDeOrganizador.MotivoParaNaoPedir(jogador) is { } recusa)
            {
                TempData["Erro"] = recusa;
                return VoltarDoPedido(voltarPara);
            }

            jogador.SolicitouOrganizadorEm = DateTime.Now;
            // Corta em vez de recusar: o motivo é OPCIONAL e ninguém pode perder o pedido
            // porque escreveu demais — a coluna aceita 500 e o excedente não faz falta.
            var texto = motivo?.Trim();
            jogador.MotivoDoPedidoDeOrganizador = string.IsNullOrEmpty(texto)
                ? null
                : texto.Length > 500 ? texto[..500] : texto;

            // Pedido novo limpa a recusa antiga: um "não" de meses atrás não pode fazer o
            // pedido de hoje nascer marcado como já negado na tela do admin.
            jogador.PedidoDeOrganizadorRecusadoEm = null;
            await _context.SaveChangesAsync();

            // O admin precisa saber que tem gente esperando — senão a fila só é descoberta
            // quando alguém lembra de abrir a tela. Enfileira e segue: a entrega sai por fora
            // da requisição (Services/FilaDeAvisos).
            try
            {
                var admins = await _context.Jogadores
                    .Where(j => j.IsAdminRaiz && j.ExcluidoEm == null)
                    .Select(j => j.Id)
                    .ToListAsync();

                foreach (var adminId in admins)
                {
                    await _pushService.EnviarParaJogadorAsync(adminId,
                        "Alguém quer criar torneios",
                        $"{NomeBonito.Formatar(jogador.Nome)} pediu liberação pro torneio Oficial.",
                        Url.Action("Organizadores", "Admin"));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao avisar os admins do pedido de organizador de {JogadorId}.", jogador.Id);
            }

            TempData["Sucesso"] = TextoDoPedidoDeOrganizador
                .Frase(PermissaoDeOrganizador.EstadoDoPedido.Esperando);
            return VoltarDoPedido(voltarPara);
        }

        // Tem gente inscrita neste torneio? É o que libera (ou trava) a troca da forma de
        // recebimento, e por isso mora num lugar só: a TELA usa a resposta pra desenhar os
        // rádios e o POST usa pra recusar — discordando, a tela ofereceria o que o servidor
        // nega, que é o pior dos dois mundos.
        //
        // ⚠️ Olha as DUAS tabelas de inscrição, porque cada formato grava na sua: o Oficial e
        // o Americano de Duplas em `Duplas`, o Americano individual em `InscricoesAmericanas`.
        // Contar só a primeira deixaria todo Americano individual destravado com gente dentro
        // — o mesmo buraco que zerou o Ranking Americano de duplas em 07/08.
        //
        // Lista de espera CONTA: quem está na fila leu o anúncio e vai ser chamado do jeito
        // que o torneio prometeu. Time NÃO conta — ele é cadastrado pelo próprio organizador
        // e não paga inscrição pelo sistema, a mesma exceção de TaxaDoTorneioExterno.
        //
        // ⚠️ `NomeTime == null` e não `!d.EhTime`: EhTime é [NotMapped] e o EF não traduz
        // propriedade calculada pra SQL — a consulta estouraria em tempo de execução.
        private async Task<bool> TemAlguemInscritoAsync(int torneioId) =>
            await _context.Duplas.AnyAsync(d => d.Categoria.TorneioId == torneioId && d.NomeTime == null)
            || await _context.InscricoesAmericanas.AnyAsync(i => i.Categoria.TorneioId == torneioId);

        // Lista fechada de destinos: `voltarPara` vem do formulário, e campo de formulário
        // nunca vira redirecionamento pra qualquer lugar.
        private IActionResult VoltarDoPedido(string? voltarPara) =>
            voltarPara == "Create"
                ? RedirectToAction(nameof(Create))
                : RedirectToAction(nameof(Index));
    }
}
