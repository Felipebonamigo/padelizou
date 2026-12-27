using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using System.Security.Claims;

namespace Padelizou.Controllers
{
    public class DuplasController : Controller
    {
        private readonly DbPadelContext _context;
        private readonly IEstatisticasService _estatisticas;
        // Sem IEmailService de propósito: e-mail daqui sai pela FilaDeAvisos, junto do push
        // (EnviarParaJogadorAsync enfileira os dois canais). O SMTP inline foi o que deixou a
        // inscrição lenta a ponto de gente clicar três vezes no evento de teste.
        private readonly IPushNotificationService _pushService;
        private readonly IPagamentoInscricaoService _pagamentos;
        private readonly ValidacaoPeloRankingRs _rankingRs;
        private readonly AvisoDeInscricaoNoTorneio _avisoDeInscricao;
        private readonly ILogger<DuplasController> _logger;

        public DuplasController(DbPadelContext context, IEstatisticasService estatisticas,
            IPushNotificationService pushService,
            IPagamentoInscricaoService pagamentos, ValidacaoPeloRankingRs rankingRs,
            AvisoDeInscricaoNoTorneio avisoDeInscricao,
            ILogger<DuplasController> logger)
        {
            _context = context;
            _estatisticas = estatisticas;
            _pushService = pushService;
            _pagamentos = pagamentos;
            _rankingRs = rankingRs;
            _avisoDeInscricao = avisoDeInscricao;
            _logger = logger;
        }

        // Cidade em branco continua nula: campo vazio não pode virar cidade de nome vazio,
        // que todo mundo depois passaria a reusar.
        private static string? CidadeDigitada(string? digitada, IEnumerable<string> conhecidas)
        {
            var nome = CidadesSemRepetir.EscritaComoAsOutras(digitada, conhecidas);
            return nome.Length == 0 ? null : nome;
        }

        // Notifica quem segue algum dos dois jogadores recém-inscritos e tem
        // NotificarSeguidosTorneio marcado — mesma lógica do gancho equivalente em
        // TorneiosController.InscreverIndividual, duplicada aqui de propósito (mesmo padrão
        // de helper pequeno duplicado por controller já usado no resto do app).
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
            // morava aqui saía em dobro (a fila já cobre o canal) e foi um dos motivos de a
            // inscrição demorar a ponto de gente clicar três vezes.
            //
            // ⚠️ SEM E-MAIL desde 09/08/2026 (decisão do Felipe, cortando volume depois de a
            // cota do Gmail estourar): que um amigo se inscreveu é bilhete social — bom de ver,
            // não pede resposta, não tem hora pra ser lido. E é exatamente o tipo de e-mail que
            // faz a pessoa marcar o remetente como lixo, e aí ela perde junto o aviso de que a
            // chave saiu. Push e caixa de entrada seguem iguais; ali o aviso não custa cota.
            //
            // ⚠️ A cópia gêmea deste gancho está em TorneiosController — mudar aqui só resolve
            // metade, porque a inscrição individual passa pela outra.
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

        // Quantos impedimentos esta inscrição tem. Hoje é sempre 0 ou 1 (ver
        // Services/ImpedimentoUnico), mas a conta é a soma mesmo assim: o dia em que o
        // organizador puder marcar dois, o preço acompanha sozinho.
        private static int ImpedimentosDa(Dupla dupla) =>
            (dupla.ImpedimentoQuintaNoite ? 1 : 0)
            + (dupla.ImpedimentoSextaNoite ? 1 : 0)
            + (dupla.ImpedimentoSabadoManha ? 1 : 0)
            + (dupla.ImpedimentoSabadoTarde ? 1 : 0);

        // Recebe os dados do formulário de inscrição em dupla, que vive em
        // Views/Torneios/Details.cshtml (não há GET aqui: /Duplas/Create sozinho
        // não teria o torneioId e a inscrição falharia).
        // Quem INSCREVE precisa estar logado; o PARCEIRO não precisa ter conta. Antes a
        // inscrição era aberta a qualquer visitante que soubesse a senha do portão, e o portão
        // não identifica ninguém — dava pra criar cadastro com CPF de terceiro sem deixar
        // rastro de quem fez. Agora existe autor: é dele o aviso "Fulano inscreveu você" e é
        // ele quem responde pelo que digitou.
        //
        // O parceiro continua entrando como PRÉ-CADASTRO (Jogador sem senha, achado por CPF).
        // Quando ele se cadastrar depois, o próprio CPF reencontra esta linha e ele assume a
        // conta com o histórico junto — ver AuthController.Cadastro.
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create(
            int torneioId, int categoriaId,
            string nome1, string cpf1, string? celular1, string? cidade1, string? estado1,
            string? nome2, string? cpf2, string? celular2, string? cidade2, string? estado2,
            bool impQuintaNoite, bool impSextaNoite, bool impSabadoManha, bool impSabadoTarde,
            bool semParceiro = false, bool ignorarBloqueio = false, string? chaveAcesso = null,
            // "Ele já está inscrito sozinho — pode juntar." Vem marcado na tela, depois de o
            // aviso aparecer (ver Services/InscricaoRepetida). Sem isto, o servidor recusa e
            // repete a pergunta, porque juntar APAGA a inscrição do outro.
            bool juntarComInscricaoSolo = false,
            // Forma que o jogador declarou no checkout. Só é perguntada quando o organizador
            // abriu todas as formas — é ela que decide a taxa (ver CobrancaDoTorneio).
            string? formaPagamentoEscolhida = null,
            // "Pagar agora" ou "pagar depois", quando o torneio aceita as duas — ver
            // Services/QuandoPagarInscricao. Nulo vale como "depois", que é o lado seguro:
            // nenhuma cobrança nasce sem alguém ter pedido.
            string? quandoPagar = null,
            // Parceiro escolhido pelo NOME, na lista de sugestões — quem já tem conta é
            // achado por aqui, e ninguém precisa saber o CPF dele pra inscrever a dupla.
            int? jogador2Id = null,
            // O MESMO pro jogador 1 (pedido do Felipe, 14/08/2026): quem inscreve outra
            // pessoa sabe o nome, não o CPF. Antes só o parceiro tinha essa porta.
            int? jogador1Id = null,
            // De que lado o jogador 1 joga — só vale na inscrição SEM parceiro. A tela manda
            // pré-selecionado com o lado do perfil; nulo cai em "Ambos" na normalização.
            string? ladoJogador1 = null,
            // O tamanho da camiseta de brinde de cada um (Services/CamisetaDeBrinde). Opcional, e
            // nunca derruba a inscrição.
            string? camiseta1 = null, string? camiseta2 = null,
            // O organizador confirmou o aviso "incluir agora refaz o sorteio e o chaveamento da
            // categoria" (02/12/2026). Só vale pra ele, e só depois do sorteio.
            bool refazerChave = false)
        {
            // A coluna CPF tem 11 chars: se vier "111.444.777-35" do formulário, o INSERT
            // estoura com "value too long" e o jogador só vê a página de erro. A tela pede
            // "apenas números", mas isso não impede quem digita com máscara ou cola de outro
            // lugar — então a limpeza é feita aqui, no servidor.
            cpf1 = Documentos.SomenteDigitos(cpf1);
            cpf2 = Documentos.SomenteDigitos(cpf2 ?? "");
            celular1 = Documentos.SomenteDigitosOuNulo(celular1);
            celular2 = Documentos.SomenteDigitosOuNulo(celular2);

            // No máximo UM impedimento (ver Services/ImpedimentoUnico). A tela já não deixa
            // marcar dois, mas página em cache e POST feito à mão não passam pela tela — e
            // dupla sem turno nenhum disponível trava o chaveamento inteiro.
            (impQuintaNoite, impSextaNoite, impSabadoManha, impSabadoTarde) =
                ImpedimentoUnico.Apenas(impQuintaNoite, impSextaNoite, impSabadoManha, impSabadoTarde);

            // PARCEIRO ESCOLHIDO PELA LISTA DE NOMES. O CPF de terceiro não sai do servidor
            // (a busca por nome devolve só Id, nome e foto — Services/BuscaJogador), então
            // quem chega por aqui traz o Id e o resto vem do cadastro dele.
            //
            // Preencher cpf2/nome2 aqui, e não mais adiante, é de propósito: daqui pra baixo
            // tudo continua sendo a mesma inscrição por CPF de sempre — a checagem de CPF
            // válido, a de inscrição repetida, o "juntar com a inscrição solo". Um caminho
            // paralelo teria que repetir as quatro, e é assim que duas telas divergem.
            if (jogador2Id is int idParceiro && !semParceiro)
            {
                var escolhido = await _context.Jogadores
                    .Where(j => j.Id == idParceiro)
                    .Select(j => new { j.Cpf, j.Nome })
                    .FirstOrDefaultAsync();

                if (escolhido == null)
                {
                    TempData["Erro"] = "Não encontrei esse parceiro. Escolha de novo na lista ou informe o CPF.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                cpf2 = escolhido.Cpf;
                nome2 = escolhido.Nome;
            }

            // JOGADOR 1 ESCOLHIDO PELA LISTA DE NOMES — mesma porta, mesmo motivo, e de novo
            // preenchendo cpf1/nome1 AQUI em cima pra tudo daqui pra baixo continuar sendo a
            // inscrição por CPF de sempre: a checagem de CPF válido, o nome que parece nome, a
            // inscrição repetida, o juntar com a solo. Caminho paralelo seria repetir as quatro.
            if (jogador1Id is int idJogador1)
            {
                var escolhido = await _context.Jogadores
                    .Where(j => j.Id == idJogador1)
                    .Select(j => new { j.Cpf, j.Nome })
                    .FirstOrDefaultAsync();

                if (escolhido == null)
                {
                    TempData["Erro"] = "Não encontrei esse jogador. Escolha de novo na lista ou informe o CPF.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                cpf1 = escolhido.Cpf;
                nome1 = escolhido.Nome;
            }

            // Marcou "ainda não tenho parceiro"? Então tudo do jogador 2 é ignorado — mesmo
            // que o formulário tenha mandado algo preenchido antes de o check ser marcado.
            if (semParceiro)
            {
                nome2 = null; cpf2 = ""; celular2 = null; cidade2 = null; estado2 = null;
            }

            // CPF com dígito verificador, não só 11 números. Foi por aqui que entrou no
            // torneio real um jogador chamado "." com um CPF inventado — e CPF errado é pior
            // do que parece: é por ele que o parceiro sem conta assume o próprio cadastro
            // depois. Errado, o histórico fica preso num fantasma.
            if (!Documentos.CpfEhValido(cpf1) || (!semParceiro && !Documentos.CpfEhValido(cpf2)))
            {
                TempData["Erro"] = "CPF inválido — confira os números. "
                    + (semParceiro ? "" : "Se for o do parceiro e você não tiver, marque \"ainda não tenho parceiro\" e feche a dupla depois pelo link de convite.");
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Nome que pareça nome. O `required` do HTML aceita um ponto, e foi exatamente um
            // ponto que alguém digitou pra passar do campo do parceiro que não sabia preencher.
            nome1 = NomeDePessoa.Arrumar(nome1);
            nome2 = semParceiro ? null : NomeDePessoa.Arrumar(nome2);

            var nomeEstranho = NomeDePessoa.Problema(nome1, "O nome do jogador 1")
                               ?? (semParceiro ? null : NomeDePessoa.Problema(nome2, "O nome do parceiro"));
            if (nomeEstranho != null)
            {
                TempData["Erro"] = nomeEstranho;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Nome é varchar(100) e o Postgres RECUSA o que passa disso — não corta. Nome
            // colado da agenda do celular (com apelido, empresa e tudo) estourava a inscrição
            // com erro 500 no lugar de um aviso.
            var nomeLongo = LimitesDeTexto.Problema(nome1, LimitesDeTexto.NomeDeJogador, "O nome do jogador 1")
                            ?? (semParceiro ? null : LimitesDeTexto.Problema(nome2, LimitesDeTexto.NomeDeJogador, "O nome do jogador 2"));
            if (nomeLongo != null)
            {
                TempData["Erro"] = nomeLongo;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            var categoria = await _context.Categorias.FindAsync(categoriaId);
            if (categoria == null || categoria.TorneioId != torneioId)
            {
                TempData["Erro"] = "Categoria inválida para este torneio.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Treta: DTN e Finalíssima são montadas pelo robô (ou pelo organizador) com quem já
            // joga o módulo. Nem nascem durante as inscrições; isto segura o POST montado à mão.
            if (categoria.PapelDaChave != null)
            {
                TempData["Erro"] = "Essa chave é montada pelo organizador — não dá pra se inscrever nela.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Categoria de TIMES não aceita inscrição de dupla: quem cadastra time é o
            // organizador. A tela nem oferece a opção; isto segura o POST montado à mão.
            if (categoria.DeTimes)
            {
                TempData["Erro"] = "Essa categoria é de times — os times são cadastrados pelo organizador.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            var torneio = await _context.Torneios.FindAsync(torneioId);
            // O ORGANIZADOR inscreve também com as inscrições encerradas, até o sorteio (02/12/2026, 🗣️
            // Felipe: *"depois que encerrar as inscrições os organizadores podem [...] adicionar duplas"*).
            // Cancelado e finalizado continuam fechados pra todo mundo.
            //
            // DEPOIS DO SORTEIO (parte 2, 02/12/2026): 🗣️ *"avisa que terá que refazer o sorteio e
            // chaveamento, e se o usuario aceitar, refaz o chaveamento"*. Só com `refazerChave`, e só
            // a categoria da dupla é sorteada de novo (Services/ChaveDaCategoria).
            bool jaSorteou = await _context.Partidas.AnyAsync(p => p.TorneioId == torneioId);
            bool ehOrganizador = torneio != null && await UsuarioEhOrganizadorAsync(torneioId);
            bool organizadorPode = torneio != null && ehOrganizador
                && !CancelamentoDoTorneio.EstaCancelado(torneio.Status) && torneio.Status != "Finalizado";
            if (torneio == null || (torneio.Status != "Inscrições Abertas" && !organizadorPode))
            {
                TempData["Erro"] = "As inscrições deste torneio não estão mais abertas.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }
            var chaveDaCategoria = new ChaveDaCategoria(_context, _estatisticas);
            if (jaSorteou)
            {
                if (!ehOrganizador)
                {
                    TempData["Erro"] = "As chaves deste torneio já foram sorteadas.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }
                if (!refazerChave)
                {
                    TempData["Erro"] = "As chaves já foram sorteadas — incluir esta dupla refaz o sorteio e o "
                        + "chaveamento da categoria. Marque a confirmação pra seguir.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }
                var categoriaDoSorteio = await _context.Categorias.FirstOrDefaultAsync(c => c.Id == categoriaId && c.TorneioId == torneioId);
                if (categoriaDoSorteio != null && await chaveDaCategoria.PorQueNaoRefazAsync(categoriaDoSorteio) is { } motivoDaChave)
                {
                    TempData["Erro"] = motivoDaChave;
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }
            }

            // ⚠️ TURNO QUE O TORNEIO NÃO TEM NÃO ENTRA, e aqui é onde isso custa dinheiro: o
            // `ValorInscricao` é congelado logo abaixo somando `TaxaPorImpedimento` por turno
            // marcado, e `JanelasDeImpedimento.Da` não produz janela nenhuma pra um dia que não
            // é dia deste torneio — a dupla pagaria pela sexta de um torneio que começa no
            // sábado e seria escalada nela do mesmo jeito. A tela já não oferece (ver
            // Services/TurnosDoTorneio), mas aba velha e o aplicativo instalado com o
            // JavaScript da abertura anterior continuam mandando o que ela oferecia ontem.
            //
            // Fica DEPOIS do `ImpedimentoUnico.Apenas` lá em cima de propósito: aquele escolhe
            // UM entre os marcados, este decide se esse um existe. Invertido, "quinta + sábado"
            // num torneio de sábado perderia o sábado pra uma quinta que seria descartada em
            // seguida — e a dupla ficaria sem o impedimento que podia ter.
            impQuintaNoite &= TurnosDoTorneio.Tem(torneio, TurnoDoImpedimento.QuintaNoite);
            impSextaNoite &= TurnosDoTorneio.Tem(torneio, TurnoDoImpedimento.SextaNoite);
            impSabadoManha &= TurnosDoTorneio.Tem(torneio, TurnoDoImpedimento.SabadoManha);
            impSabadoTarde &= TurnosDoTorneio.Tem(torneio, TurnoDoImpedimento.SabadoTarde);

            // Quantos sobraram — hoje 0 ou 1 (ver ImpedimentoUnico), e a soma dos QUATRO.
            //
            // ⚠️ A QUINTA FALTAVA NESTA CONTA até 07/10/2026, nos dois lugares em que ela era
            // escrita à mão (o `ValorInscricao` e a cobrança do "pagar agora"). Quem marcava
            // "Quinta à noite" levava a janela de graça — e, como as outras três contas do
            // sistema (`ImpedimentosDa`, `ContarImpedimentos`, `QuantoMudaOValor`) sempre
            // contaram as quatro, tirar o impedimento depois DERRUBAVA o valor devido abaixo do
            // preço da inscrição. Uma variável só, usada nos dois pontos: é assim que as duas
            // não voltam a divergir.
            int impedimentosMarcados = (impQuintaNoite ? 1 : 0) + (impSextaNoite ? 1 : 0)
                + (impSabadoManha ? 1 : 0) + (impSabadoTarde ? 1 : 0);

            if (torneio.Restrito && !string.Equals(chaveAcesso?.Trim(), torneio.ChaveAcesso, StringComparison.OrdinalIgnoreCase))
            {
                TempData["Erro"] = "Chave de acesso inválida. Confira com o organizador do torneio.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Torneio OCULTO: quem não pode nem ABRIR a página também não se inscreve por ela.
            // A tela some inteira pra essa pessoa (o Details devolve 404), então quem chega
            // aqui é POST montado à mão ou aba aberta antes de o organizador esconder — e o
            // organizador inscrevendo alguém à mão continua passando, porque ele cuida do
            // torneio. Régua única em Services/VisibilidadeDoTorneio.
            if (!await VisibilidadeDoTorneio.PodeAbrirAsync(_context, torneio, ObterJogadorIdLogado()))
                return NotFound();

            // 1. Verifica se os JOGADORES já existem (por CPF) — ainda NÃO cria ninguém,
            //    porque a regra anti-sandbagging precisa checar o histórico antes.
            var jogador1 = await _context.Jogadores.FirstOrDefaultAsync(j => j.Cpf == cpf1);
            var jogador2 = semParceiro ? null : await _context.Jogadores.FirstOrDefaultAsync(j => j.Cpf == cpf2);

            if (!semParceiro && cpf1 == cpf2)
            {
                TempData["Erro"] = "Os dois CPFs são iguais — informe o parceiro certo ou marque \"ainda não tenho parceiro\".";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // 2. REGRA ANTI-SANDBAGGING: quem comprovou nível numa categoria mais forte
            //    não pode se inscrever numa mais fraca. O organizador logado pode liberar.
            if (!string.IsNullOrEmpty(torneio.RestricaoCategoria) && torneio.RestricaoCategoria != "Livre")
            {
                bool liberado = ignorarBloqueio && await UsuarioEhOrganizadorAsync(torneioId);
                if (!liberado)
                {
                    var erro = await MotivoBloqueioCategoriaAsync(categoria.Nome, jogador1, jogador2, torneio.RestricaoCategoria);
                    if (erro != null)
                    {
                        TempData["Erro"] = erro;
                        return RedirectToAction("Details", "Torneios", new { id = torneioId });
                    }
                }
            }

            // 2a. A MESMA pergunta, feita pro Ranking RS (mundodoatleta.com.br), quando o
            //     organizador ligou a validação neste torneio. A regra acima olha só o
            //     histórico dentro do Padelizou; esta olha o ranking gaúcho, onde a pessoa
            //     pode ter pontuado numa categoria mais forte sem nunca ter jogado aqui.
            //
            //     ⚠️ Reprovar aqui NÃO é a palavra final: a recusa vira linha em
            //     BloqueioDoRanking e o organizador decide depois se ela fica de pé. E ranking
            //     fora do ar nunca vira recusa — ver Services/ValidacaoPeloRankingRs.
            if (!(ignorarBloqueio && await UsuarioEhOrganizadorAsync(torneioId)))
            {
                var pessoas = new List<ValidacaoPeloRankingRs.Pessoa> { new(nome1, cpf1) };
                if (!semParceiro) pessoas.Add(new(nome2!, cpf2));

                var barrado = await _rankingRs.MotivoDeRecusaAsync(torneio, categoria, pessoas);
                if (barrado != null)
                {
                    TempData["Erro"] = barrado;
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }
            }

            // 2a². TORNEIO DE UM TIME SÓ: a camisa é a condição de entrada (Felipe,
            //      16/09/2026). Vale pros DOIS da dupla — ver Services/TimeExclusivoDoTorneio,
            //      que é a régua única, compartilhada com a inscrição do Americano.
            //
            //      ⚠️ Fica DEPOIS do achar-por-CPF de propósito: é `jogador1`/`jogador2` que
            //      dizem qual time a pessoa veste, e CPF que o sistema não conhece chega aqui
            //      como nulo — que é exatamente o "não tem perfil" que a frase precisa
            //      distinguir. Antes do achar, todo mundo pareceria igualmente sem time.
            //
            //      ⚠️ E fica ANTES de qualquer criação de Jogador: recusar depois deixaria um
            //      pré-cadastro órfão no banco pra cada tentativa barrada.
            if (!(ignorarBloqueio && await UsuarioEhOrganizadorAsync(torneioId)))
            {
                var doTime = new List<TimeExclusivoDoTorneio.Pessoa>
                {
                    new(nome1, jogador1?.TimeId, TemPerfil: jogador1 != null),
                };
                if (!semParceiro) doTime.Add(new(nome2!, jogador2?.TimeId, TemPerfil: jogador2 != null));

                // O nome do time só é buscado quando a trava está ligada: numa inscrição
                // comum (a esmagadora maioria) isto não custa consulta nenhuma.
                var nomeDoTime = TimeExclusivoDoTorneio.Vale(torneio)
                    ? (await _context.Times.FindAsync(torneio.TimeExclusivoId))?.Nome
                    : null;

                if (TimeExclusivoDoTorneio.MotivoDaRecusa(torneio, nomeDoTime, doTime) is { } foraDoTime)
                {
                    TempData["Erro"] = foraDoTime;
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }
            }

            // 2b. Uma categoria por jogador, quando o organizador desligou as múltiplas.
            //     Só checa quem já existe: jogador novo obviamente não está inscrito.
            var idsExistentes = new[] { jogador1?.Id, jogador2?.Id }
                .Where(i => i != null).Select(i => i!.Value).ToList();
            var bloqueioCategorias = await InscricaoTorneio.MotivoBloqueioMultiplasCategoriasAsync(
                _context, torneio, idsExistentes);
            if (bloqueioCategorias != null)
            {
                TempData["Erro"] = bloqueioCategorias;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // 2b². MISTA e CASAIS são de um homem e uma mulher (Felipe, 08/08/2026).
            //
            //      Vem DEPOIS do achar-ou-criar dos jogadores porque precisa dos dois objetos
            //      — inclusive do parceiro que acabou de nascer como pré-cadastro, que é
            //      justamente quem costuma estar sem o dado.
            //
            //      A recusa por "não informou" e a por "mesmo sexo" são frases diferentes de
            //      propósito: uma pede uma ação, a outra explica um impedimento. Ver
            //      Services/SexoDoJogador.
            if (SexoDoJogador.MotivoParaNaoEntrar(categoria.Nome, jogador1!, jogador2) is { } motivoSexo)
            {
                TempData["Erro"] = motivoSexo;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // 2c. O MESMO jogador duas vezes na mesma categoria. Aconteceu de verdade: o
            //     Otávio ficou como parceiro de um e, logo abaixo, sozinho procurando
            //     parceiro — duas vagas pra uma pessoa só, e uma dupla fantasma no sorteio.
            //
            //     Quando a inscrição que já existe é SOLO, ela é justamente a que esta veio
            //     substituir: o certo é oferecer juntar, não dar um "não" seco. A regra e as
            //     frases moram em Services/InscricaoRepetida.
            var repetidas = await InscricaoRepetida.ProcurarAsync(_context, categoriaId, idsExistentes);

            var recusa = InscricaoRepetida.MotivoParaRecusar(repetidas);
            if (recusa != null)
            {
                TempData["Erro"] = recusa;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            var juntaveis = InscricaoRepetida.QuePodemSerJuntadas(repetidas);
            if (juntaveis.Count > 0 && !juntarComInscricaoSolo)
            {
                // Sem a confirmação não se apaga nada: quem chegou por aba velha (ou por POST
                // montado à mão) tem que ver a pergunta antes.
                TempData["Erro"] = InscricaoRepetida.PerguntaParaJuntar(juntaveis)
                    + " Marque \"juntar com a inscrição que já existe\" na tela de inscrição e envie de novo.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // 3. Agora sim, cria os jogadores que não existiam e completa o cadastro.
            if (jogador1 == null)
            {
                jogador1 = new Jogador { Nome = nome1, Cpf = cpf1 };
                _context.Jogadores.Add(jogador1);
            }
            // A cidade digitada aqui vira opção do filtro do ranking, e este formulário é
            // PÚBLICO e preenchido às pressas no dia da inscrição — é dele que saem
            // "GRAVATAI" e "porto alegre". Grava do jeito que o cadastro já escreve.
            var cidadesConhecidas = await _context.Jogadores
                .Where(j => j.Cidade != null && j.Cidade != "")
                .Select(j => j.Cidade!)
                .ToListAsync();

            jogador1.Celular = string.IsNullOrWhiteSpace(jogador1.Celular) ? celular1?.Trim() : jogador1.Celular;
            jogador1.Cidade = string.IsNullOrWhiteSpace(jogador1.Cidade) ? CidadeDigitada(cidade1, cidadesConhecidas) : jogador1.Cidade;
            jogador1.Estado = string.IsNullOrWhiteSpace(jogador1.Estado) ? estado1?.Trim() : jogador1.Estado;

            if (!semParceiro)
            {
                if (jogador2 == null)
                {
                    jogador2 = new Jogador { Nome = nome2!, Cpf = cpf2 };
                    _context.Jogadores.Add(jogador2);
                }
                jogador2.Celular = string.IsNullOrWhiteSpace(jogador2.Celular) ? celular2?.Trim() : jogador2.Celular;
                jogador2.Cidade = string.IsNullOrWhiteSpace(jogador2.Cidade) ? CidadeDigitada(cidade2, cidadesConhecidas) : jogador2.Cidade;
                jogador2.Estado = string.IsNullOrWhiteSpace(jogador2.Estado) ? estado2?.Trim() : jogador2.Estado;
            }

            // A camiseta vai AQUI, antes de o caminho se dividir entre "dupla agora" e "dupla
            // quando o pagamento confirmar": o tamanho é da pessoa, não da dupla. Checkout
            // abandonado deixa uma escolha de quem não entrou — o resumo do organizador só conta
            // inscritos (CamisetaDeBrinde.ResumoAsync), então ela não pesa em nada.
            var agoraCamiseta = DateTime.Now;
            await CamisetaDeBrinde.AnotarNaInscricaoAsync(_context, torneio, jogador1, camiseta1, agoraCamiseta, ObterJogadorIdLogado());
            if (!semParceiro && jogador2 != null)
                await CamisetaDeBrinde.AnotarNaInscricaoAsync(_context, torneio, jogador2, camiseta2, agoraCamiseta, ObterJogadorIdLogado());

            // Salva os jogadores (se forem novos) para gerar os IDs que usaremos na dupla
            await _context.SaveChangesAsync();

            // 4. Torneio pago com recebimento ativado? Então a dupla ainda NÃO é criada: o
            //    jogador vai pro checkout e a inscrição nasce quando o webhook confirmar o
            //    pagamento (PagamentoInscricaoService.EfetivarAsync).
            var recebedor = await _pagamentos.ObterRecebedorTorneioAsync(torneioId);
            bool podeCobrar = _pagamentos.PodeCobrar(torneio, recebedor);
            // Pagar na hora só é obrigatório se o organizador quis assim. Senão a inscrição
            // nasce agora mesmo, marcada como não paga, e o acerto vem depois.
            if (podeCobrar && torneio.PagamentoObrigatorioNaInscricao)
            {
                // Juntar com a inscrição solo NÃO vale aqui. A dupla só nasce quando o
                // webhook confirma o pagamento, e apagar a inscrição do outro agora deixaria
                // ele sem nada caso o checkout fosse abandonado — que é o desfecho mais
                // comum de um checkout.
                if (juntaveis.Count > 0)
                {
                    TempData["Erro"] = InscricaoRepetida.PerguntaParaJuntar(juntaveis)
                        + " Como este torneio cobra pelo site, primeiro desista da inscrição "
                        + "sozinha e depois faça a inscrição da dupla — assim ninguém fica sem "
                        + "vaga se o pagamento não for concluído.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                // SemParceiro marca que isto é uma DUPLA aberta, não um americano — os dois
                // chegam aqui com Jogador2Id nulo (ver DadosInscricaoTorneio).
                var dadosInscricao = new DadosInscricaoTorneio(
                    torneioId, categoriaId, jogador1.Id, jogador2?.Id,
                    impQuintaNoite, impSextaNoite, impSabadoManha, impSabadoTarde,
                    SemParceiro: semParceiro,
                    // Quem clicou vai junto: a dupla só nasce quando o webhook confirmar, e lá
                    // não há ninguém logado pra perguntar quem inscreveu quem.
                    InscritoPorId: ObterJogadorIdLogado());

                var checkout = await _pagamentos.IniciarCobrancaTorneioAsync(
                    torneio, recebedor!, jogador1, "TorneioDupla", dadosInscricao, formaPagamentoEscolhida);

                if (checkout != null) return Redirect(checkout);

                TempData["Erro"] = "Não foi possível gerar a cobrança agora. Tente novamente em instantes.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // 5. Vagas: se a categoria ou o torneio já bateram no limite, a dupla entra
            //    na lista de espera em vez de ser bloqueada — pode ser promovida depois
            //    se alguém desistir (ver TorneiosController.RemoverDupla).
            // ⚠️ As inscrições sozinhas que esta vem JUNTAR não ocupam vaga na conta: elas
            // saem logo abaixo, no mesmo SaveChanges. Contá-las mandaria pra lista de espera
            // uma dupla que está justamente devolvendo a vaga que sobra — o oposto do que o
            // texto de juntar promete ("a vaga é a mesma, ninguém perde lugar").
            var idsQueSaem = juntaveis.Select(j => j.DuplaId).Distinct().ToList();

            bool emListaDeEspera = await CategoriaOuTorneioEstaCheioAsync(categoria, torneio, idsQueSaem);

            // 6. Monta a DUPLA e vincula à Categoria
            // ⚠️ QUEM JÁ ESTAVA no torneio se pergunta ANTES de adicionar esta inscrição:
            // depois, a própria pessoa apareceria na consulta e ganharia o desconto de segunda
            // inscrição já na primeira.
            // ...e as inscrições que estão sendo juntadas ficam de fora pelo mesmo motivo de
            // sempre: elas somem neste mesmo SaveChanges, e o preço de segunda inscrição não
            // pode nascer de uma linha que vai deixar de existir.
            var jaNoTorneio = await QuemJaEstaNoTorneio.DentreAsync(
                _context, torneioId, new[] { jogador1.Id, jogador2?.Id ?? 0 }, idsQueSaem);

            // ⚠️ SÓ ENTRA NA CONTA QUEM ESTÁ NA INSCRIÇÃO (Felipe, 08/08/2026). Dupla ainda
            // "procurando parceiro" custa UMA pessoa: cobrar duas seria cobrar por alguém que
            // não foi definido — a mesma régua que TaxaDoTorneioExterno já usava na base da
            // taxa. Quando o parceiro entrar, o valor é recalculado (ver TrocarParceiro).
            //
            // Quem repete no torneio paga o preço de segunda; o parceiro que ainda não existe
            // não entra aqui de jeito nenhum.
            var quemPaga = jogador2 == null
                ? new[] { jaNoTorneio.Contains(jogador1.Id) }
                : new[] { jaNoTorneio.Contains(jogador1.Id), jaNoTorneio.Contains(jogador2.Id) };

            var dupla = new Dupla
            {
                CategoriaId = categoriaId,
                Jogador1Id = jogador1.Id,
                Jogador2Id = jogador2?.Id,   // nulo = ainda procurando parceiro
                // De que lado o jogador 1 joga, pra quem procura parceiro ver na lista.
                // ⚠️ Só na inscrição SOZINHA: com parceiro definido a pergunta não foi feita
                // (a tela esconde o campo), e gravar o que veio no POST seria guardar um
                // palpite. Ver Models/Dupla.LadoJogador1 e Services/LadoNaQuadra.
                LadoJogador1 = semParceiro ? LadoNaQuadra.Normalizar(ladoJogador1) : null,
                ImpedimentoQuintaNoite = impQuintaNoite,
                ImpedimentoSextaNoite = impSextaNoite,
                ImpedimentoSabadoManha = impSabadoManha,
                ImpedimentoSabadoTarde = impSabadoTarde,
                EmListaDeEspera = emListaDeEspera,
                // Quanto ESTA inscrição custa, gravado agora: é o número que os somatórios de
                // dinheiro leem depois, e o único que sabe quem pagou o preço de segunda.
                ValorInscricao = PrecoDaInscricao.Total(torneio, quemPaga, impedimentosMarcados),
            };

            // Depois do sorteio, a chave da categoria sai quando entra gente nela — ou quando a inscrição
            // sozinha que esta substitui já estava lá: apagar a sozinha com jogo marcado dava erro, e a
            // dupla não entrava (25/12/2026).
            bool refazAChave = jaSorteou && (!emListaDeEspera || idsQueSaem.Count > 0);
            if (refazAChave) await chaveDaCategoria.LimparAsync(categoria);

            _context.Duplas.Add(dupla);

            JuntarInscricoes.ImpedimentoAoJuntar? impedimentoAoJuntar = null;
            var solosParaSair = new List<Dupla>();

            // As inscrições sozinhas que esta veio substituir saem JUNTO, no mesmo
            // SaveChanges: apagar antes deixaria a pessoa sem vaga nenhuma se a criação
            // falhasse no meio.
            if (idsQueSaem.Count > 0)
            {
                solosParaSair = await _context.Duplas.Where(d => idsQueSaem.Contains(d.Id)).ToListAsync();

                // O impedimento da sozinha entra aqui quando o formulário não marcou nenhum —
                // com a taxa somada ao valor que acabou de ser calculado (Felipe, 13/10/2026).
                // Regra em Services/JuntarInscricoes.
                impedimentoAoJuntar = JuntarInscricoes.LevarOImpedimento(dupla, solosParaSair, torneio);

                // ⚠️ QUEM JÁ PAGOU CONTINUA PAGO (Felipe, 19/08/2026), pela parte dele e no preço
                // que combinou. Sem isto, quem pagou sozinho e depois foi inscrito em dupla virava
                // devedor de um dinheiro que já estava na conta. Regra em Services/JuntarInscricoes.
                var acertaram = new List<int>();
                foreach (var solo in solosParaSair)
                {
                    acertaram.AddRange((await JuntarInscricoes.DinheiroDeAsync(_context, torneio, solo)).PorFora);
                    if (JuntarInscricoes.PrecoCombinado(torneio, solosParaSair, solo.Jogador1Id, ImpedimentosDa) is decimal combinado)
                        dupla.ValorInscricao += combinado - PrecoDaInscricao.PorPessoa(torneio, jaNoTorneio.Contains(solo.Jogador1Id));
                }
                await JuntarInscricoes.MarcarAsync(_context, dupla, acertaram);

                _context.Duplas.RemoveRange(solosParaSair);
            }

            await _context.SaveChangesAsync(); // Inscrição finalizada!

            // As cobranças de "pagar depois" só podem ser repontadas AQUI: antes do
            // SaveChanges esta inscrição ainda não tem Id pra elas apontarem.
            string fraseDoPagamento = "";
            if (idsQueSaem.Count > 0)
            {
                await JuntarInscricoes.ReapontarCobrancasDoPagarDepoisAsync(
                    _context, torneioId, idsQueSaem, dupla.Id);
                await _context.SaveChangesAsync();
                fraseDoPagamento = await JuntarInscricoes.FecharAContaAsync(_context, torneio, dupla, solosParaSair);
            }

            await AvisarImpedimentoQueNaoEntrouAsync(torneio, dupla, impedimentoAoJuntar);

            string chaveRefeita = "";
            if (refazAChave)
            {
                chaveRefeita = await chaveDaCategoria.SortearDeNovoAsync(torneioId, categoria.Id) is { } erroDaChave
                    ? $" ⚠️ A chave não foi sorteada de novo: {erroDaChave}"
                    : " A chave da categoria foi sorteada de novo — confira os grupos e os horários.";
            }

            var inscritos = jogador2 == null
                ? new[] { jogador1.Id }
                : new[] { jogador1.Id, jogador2.Id };

            // QUEM FOI POSTO AQUI POR OUTRA PESSOA (16/09/2026). Uma linha por pessoa que não
            // clicou — é ela que sustenta o aviso "Você foi inscrito para um torneio por
            // Maickel", a faixa da tela do torneio e a recusa. Ver Models/InscritoPorOutro.
            //
            // ⚠️ Depois do SaveChanges de propósito: antes dele a dupla ainda não tem Id.
            _context.InscritosPorOutro.AddRange(InscricaoDeOutraPessoa.Perguntas(
                dupla.Id, dupla.Jogador1Id, dupla.Jogador2Id, ObterJogadorIdLogado(), DateTime.Now));
            await _context.SaveChangesAsync();

            await NotificarSeguidoresDeInscricaoAsync(torneioId, inscritos);
            await NotificarInscricaoConfirmadaAsync(torneio, categoria.Nome, inscritos, emListaDeEspera, dupla.Id);

            // O "Apitouuuu!" pra quem SEGUE ESTE TORNEIO. Serviço único, chamado também da
            // inscrição individual (TorneiosController.Inscricoes) — ⚠️ são as duas portas, e
            // mexer só numa deixaria metade das inscrições passando calada.
            //
            // Lista de espera fica de fora: quem segue quer saber quem entrou na chave, e a
            // lista de espera ainda não é vaga. Anunciar como inscrição faria o seguidor
            // contar adversário que talvez nunca jogue.
            if (!emListaDeEspera)
            {
                var nomes = jogador2 == null
                    ? new[] { jogador1.Nome }
                    : new[] { jogador1.Nome, jogador2.Nome };

                await _avisoDeInscricao.NotificarAsync(torneioId, categoria.Nome, nomes, inscritos,
                    Url.Action("Details", "Torneios", new { id = torneioId }));
            }

            // ── "QUERO PAGAR AGORA" ──────────────────────────────────────────────────────────
            // A cobrança nasce AQUI, e não lá em cima: a inscrição já está gravada, então um
            // checkout abandonado deixa a pessoa inscrita e devendo — não a apaga. É a diferença
            // inteira entre este caminho e o "só confirmo depois de pago".
            //
            // ⚠️ Lista de espera não gera cobrança: a vaga ainda não é dela, e cobrar por uma
            // vaga que talvez não exista é o pior desfecho possível — daria trabalho de estorno
            // pro organizador e sensação de golpe pro jogador.
            // ⚠️ `!dupla.Pago`: quando esta inscrição JUNTOU uma sozinha que já estava paga,
            // ela nasce paga — abrir checkout aqui seria cobrar de novo o dinheiro que já
            // entrou, e o botão "pagar agora" da tela não sabe disso.
            if (QuandoPagarInscricao.VaiPagarAgora(torneio, podeCobrar, quandoPagar)
                && !emListaDeEspera && !dupla.Pago)
            {
                var checkoutAgora = await _pagamentos.IniciarCobrancaDeInscricaoAsync(
                    torneio, recebedor!, jogador1, inscricaoDeDupla: true,
                    impedimentos: impedimentosMarcados,
                    new DadosPagamentoDeInscricao(torneioId, dupla.Id, null),
                    formaPagamentoEscolhida,
                    // Juntou uma sozinha já paga: cobra só o que falta.
                    idsQueSaem.Count > 0 ? (await ContaDaDupla.DeAsync(_context, torneio, dupla)).Falta : null);

                if (checkoutAgora != null) return Redirect(checkoutAgora);

                // Falhou o gateway, mas a INSCRIÇÃO está feita — e é isso que a mensagem
                // precisa deixar claro, senão a pessoa tenta se inscrever de novo.
                TempData["Erro"] = "Inscrição confirmada, mas não deu pra abrir o pagamento agora. "
                    + "Use o botão \"Pagar agora\" na tela do torneio.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            var juntadas = juntaveis.Count > 0
                ? $" {(juntaveis.Count > 1 ? "As inscrições sozinhas saíram" : "A inscrição sozinha saiu")} — agora é uma só."
                  + fraseDoPagamento
                : "";

            TempData["Sucesso"] = (emListaDeEspera
                ? "Vagas esgotadas — sua inscrição entrou na lista de espera. Se alguém desistir, você é chamado na ordem de inscrição."
                : jogador2 == null
                    ? "Inscrição confirmada! Você está sem parceiro — defina o parceiro pela tela do torneio quando encontrar alguém."
                    : "Inscrição confirmada com sucesso!") + juntadas + chaveRefeita;

            // A tela do torneio convida a instalar o app. É o melhor momento que existe: a
            // pessoa acabou de se inscrever e a próxima notícia que ela espera — o sorteio
            // das chaves e o horário do primeiro jogo — é exatamente o que o aviso entrega.
            TempData[ConviteDeInstalarApp.ChaveTempData] = ConviteDeInstalarApp.InscricaoConfirmada;
            return RedirectToAction("Details", "Torneios", new { id = torneioId });
        }

        // Define ou troca um dos dois nomes de uma inscrição já feita. Qualquer um dos dois
        // integrantes pode fazer isso (e o organizador também) — quem sai é avisado, quem entra
        // também. `saiId` escolhe QUAL dos dois sai; sem ele é o segundo nome, como sempre foi.
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> TrocarParceiro(int duplaId, string cpfNovoParceiro, string? nomeNovoParceiro,
            // "Ele já está inscrito sozinho — pode juntar." Marcado na tela depois do aviso.
            bool juntarComInscricaoSolo = false,
            // Parceiro escolhido pelo NOME, na lista de sugestões. Mesma porta que a inscrição
            // já tinha (Create.jogador2Id): quem define o parceiro depois sabe o nome dele, não
            // o CPF — e o organizador, corrigindo a inscrição de outra pessoa, muito menos.
            int? novoParceiroId = null,
            int? saiId = null)
        {
            var jogadorLogadoId = ObterJogadorIdLogado();
            if (jogadorLogadoId == null) return Forbid();

            var dupla = await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Jogador2)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.Id == duplaId);

            if (dupla == null) return NotFound();

            var torneio = dupla.Categoria.Torneio;
            int torneioId = torneio.Id;

            // Time não tem parceiro. E aqui a recusa não é formalidade: o time é gravado como
            // Dupla com Jogador1Id = ORGANIZADOR (ver TorneiosController.Times), então nada
            // aqui estouraria — a troca simplesmente penduraria um jogador na linha do time,
            // sem erro nenhum, quebrando a premissa de que nenhuma regra de jogador enxerga
            // essa linha. Quem monta a lista de times é o organizador, na tela de times.
            if (dupla.EhTime)
            {
                TempData["Erro"] = "Time não tem parceiro — a lista de times se altera em \"Gerenciar times e estrutura\".";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Só quem está na dupla ou organiza o torneio pode mexer.
            //
            // ⚠️ O `ehOrganizador` é apurado SEMPRE, e não só quando `ehDaDupla` é falso: ele
            // decide a JANELA logo abaixo, não só a entrada. Curto-circuitá-lo por `ehDaDupla`
            // custaria uma consulta a menos e daria a janela estreita ao organizador que também
            // está inscrito no próprio torneio — que é o caso do Felipe em metade dos torneios.
            bool ehDaDupla = dupla.Jogador1Id == jogadorLogadoId || dupla.Jogador2Id == jogadorLogadoId;
            bool ehOrganizador = await UsuarioEhOrganizadorAsync(torneioId);
            if (!ehDaDupla && !ehOrganizador) return Forbid();

            // ⚠️ QUAL DOS DOIS NOMES SAI (12/09/2026). Até aqui esta ação escrevia UMA linha,
            // `dupla.Jogador2Id = novo.Id`: o titular não tinha como sair.
            // 🗣️ Felipe, no card de uma dupla paga: *"precisamos mudar o alexandre nesse caso de
            // agora"* — o Alexandre era o `Jogador1`, e o único caminho que sobrava era remover a
            // inscrição e refazê-la, perdendo vaga na chave, lugar na grade e o pagamento. É a
            // mesma perda que a janela larga do organizador (10/09) tinha acabado de eliminar
            // pro OUTRO dos dois nomes.
            //
            // ⚠️ NENHUMA RÉGUA NOVA, e isso é decisão e não economia. 🗣️ Felipe: *"antes de fechar
            // as chaves organizador e os dois da dupla, depois que fechar, só o organizador"* —
            // que é letra por letra o par que a janela logo abaixo já aplicava. Uma terceira
            // régua seria mais uma cópia pra dessincronizar (ver a Mesa de Controle em 31/07).
            //
            // Sem `saiId` é o segundo nome, como sempre foi: todo formulário anterior a hoje
            // posta assim, e nada muda pra eles.
            bool tirarOTitular = saiId != null && saiId == dupla.Jogador1Id;

            // `saiId` é campo de formulário, e portanto entrada de fora: um id que não é de
            // nenhum dos dois não pode cair no "então é o segundo nome" e trocar, calado, um
            // nome que ninguém pediu pra trocar.
            if (saiId != null && !tirarOTitular && saiId != dupla.Jogador2Id)
            {
                TempData["Erro"] = "Essa pessoa não está nesta inscrição.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // QUEM FICA é o par de quem entra — e é contra ele que as checagens daqui pra baixo
            // comparam: o "não pode ser você mesmo" e a régua de sexo de Mista/Casais.
            // QUEM SAI é lido AGORA, antes de qualquer escrita, porque é ele quem recebe o aviso
            // e quem aparece na mensagem de sucesso.
            //
            // ⚠️ O `if` em vez de um ternário com `!` é o que prova ao compilador que
            // `dupla.Jogador2` não é nulo aqui (CS8602 é erro desde 22/08, e `!` cala o
            // compilador sem mudar o risco).
            Jogador fica;
            Jogador? antigo;
            if (tirarOTitular)
            {
                if (dupla.Jogador2 == null)
                {
                    TempData["Erro"] = "Essa inscrição está sem parceiro — o caso é definir "
                        + "o que falta, não tirar quem está.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                fica = dupla.Jogador2;
                antigo = dupla.Jogador1;
            }
            else
            {
                fica = dupla.Jogador1;
                antigo = dupla.Jogador2;
            }

            // ⚠️ DUAS JANELAS DIFERENTES, e a diferença é o coração da mudança de 09/09/2026:
            // esta ação faz DUAS coisas na mesma porta — DEFINIR o segundo nome que falta e
            // TROCAR um parceiro que já existe.
            //
            //   • DEFINIR vale até a dupla entrar em quadra (Services/JanelaDoParceiro): a
            //     inscrição sozinha entra na chave com a vaga em aberto, e é essa vaga que o
            //     segundo nome vem preencher. Sem isso, "manter o Paulo e colocar o parceiro
            //     depois" não teria por onde acontecer.
            //   • TROCAR continua preso em "Inscrições Abertas" PRO JOGADOR, onde sempre esteve.
            //     Trocar A por B numa chave já sorteada bagunçaria jogos que os inscritos já
            //     estão vendo — depois do sorteio, sair da chave é assunto do organizador.
            //     ⚠️ 10/09/2026: o ORGANIZADOR passou a ter a janela larga aqui também
            //     (JanelaDoParceiro.MotivoParaOrganizadorNaoTrocar). 🗣️ Felipe, no card da 3ª do
            //     Er: "troque o parceiro do paulo prass (er guex) pelo ... Arthur Prass" — a
            //     chave já estava sorteada, e o único caminho que sobrava era remover a
            //     inscrição e refazê-la, perdendo vaga na chave, lugar na grade e o pagamento.
            //     É o mesmo par de AlteracaoDeImpedimento: jogador pelo status, organizador
            //     pela grade.
            if (dupla.Completa)
            {
                var foraDaJanelaDeTrocar = ehOrganizador
                    ? JanelaDoParceiro.MotivoParaOrganizadorNaoTrocar(dupla, torneio,
                        await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id))
                    : torneio.Status != "Inscrições Abertas"
                        ? "O parceiro só pode ser TROCADO enquanto as inscrições estão abertas. Fale com o organizador."
                        : null;

                if (foraDaJanelaDeTrocar != null)
                {
                    TempData["Erro"] = foraDaJanelaDeTrocar;
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }
            }
            else if (JanelaDoParceiro.MotivoParaNaoDefinir(dupla, torneio,
                         await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id)) is { } foraDaJanela)
            {
                TempData["Erro"] = foraDaJanela;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // ESCOLHIDO PELA LISTA DE NOMES. Preenche cpf/nome AQUI, antes de tudo, pelo mesmo
            // motivo de Create: daqui pra baixo continua sendo a troca por CPF de sempre — o
            // "não pode ser você mesmo", o "já é o parceiro desta inscrição", o
            // MotivoParaNaoSerParceiroAsync e o juntar com a inscrição solo. Um caminho
            // paralelo teria que repetir os quatro, e é assim que dois fluxos divergem.
            //
            // A busca por nome devolve só Id, nome e foto (Services/BuscaJogador) — CPF de
            // terceiro não sai do servidor. Quem completa o resto é o cadastro, pelo Id.
            if (novoParceiroId is int idEscolhido)
            {
                var escolhido = await _context.Jogadores
                    .Where(j => j.Id == idEscolhido)
                    .Select(j => new { j.Cpf, j.Nome })
                    .FirstOrDefaultAsync();

                if (escolhido == null)
                {
                    TempData["Erro"] = "Não encontrei esse parceiro. Escolha de novo na lista ou informe o CPF.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                cpfNovoParceiro = escolhido.Cpf;
                nomeNovoParceiro = escolhido.Nome;
            }

            var cpf = Documentos.SomenteDigitos(cpfNovoParceiro ?? "");
            if (!Documentos.CpfEhValido(cpf))
            {
                TempData["Erro"] = "CPF inválido — confira os números do novo parceiro.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // Contra QUEM FICA, e não contra o `Jogador1` fixo: tirando o titular, quem não pode
            // se repetir é o parceiro que ficou. Sem isto a inscrição terminaria com a mesma
            // pessoa nos dois campos — uma dupla de um só, passando por completa em toda
            // consulta que lê `Completa`.
            if (cpf == fica.Cpf)
            {
                TempData["Erro"] = tirarOTitular
                    ? $"{fica.ComoChamar} já está nesta inscrição — escolha outra pessoa."
                    : "O parceiro não pode ser você mesmo.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            var novo = await _context.Jogadores.FirstOrDefaultAsync(j => j.Cpf == cpf);
            if (novo == null)
            {
                if (string.IsNullOrWhiteSpace(nomeNovoParceiro))
                {
                    TempData["Erro"] = "Esse CPF ainda não tem cadastro — informe também o nome do parceiro.";
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                // Mesma régua da inscrição: nome que pareça nome (ver Services/NomeDePessoa).
                var nomeArrumado = NomeDePessoa.Arrumar(nomeNovoParceiro);
                var problemaNoNome = NomeDePessoa.Problema(nomeArrumado, "O nome do parceiro");
                if (problemaNoNome != null)
                {
                    TempData["Erro"] = problemaNoNome;
                    return RedirectToAction("Details", "Torneios", new { id = torneioId });
                }

                novo = new Jogador { Nome = nomeArrumado, Cpf = cpf };
                _context.Jogadores.Add(novo);
                await _context.SaveChangesAsync();
            }

            // Escolher quem está saindo é pedir pra não mudar nada — e é `antigo`, não o
            // `Jogador2Id` fixo, porque quem sai agora pode ser o titular.
            if (novo.Id == antigo?.Id)
            {
                TempData["Sucesso"] = tirarOTitular
                    ? $"{novo.Nome} já está nesta inscrição."
                    : $"{novo.Nome} já é o parceiro desta inscrição.";
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            var impedimento = await MotivoParaNaoSerParceiroAsync(dupla, torneio, novo, juntarComInscricaoSolo, fica);
            if (impedimento != null)
            {
                TempData["Erro"] = impedimento;
                return RedirectToAction("Details", "Torneios", new { id = torneioId });
            }

            // A inscrição sozinha dele, se existir, sai junto: é ela que esta troca veio
            // substituir, e deixá-la de pé é o defeito que se está corrigindo.
            var absorvidas = juntarComInscricaoSolo
                ? InscricaoRepetida.QuePodemSerJuntadas(
                    await InscricaoRepetida.ProcurarAsync(_context, dupla.CategoriaId, new[] { novo.Id }, ignorarDuplaId: dupla.Id))
                : new List<InscricaoRepetida.Achado>();

            var dinheiroAntes = await JuntarInscricoes.DinheiroDeAsync(_context, torneio, dupla);

            // ⚠️ A conta do parceiro é feita ANTES de gravá-lo na dupla. Depois, esta própria
            // inscrição já o coloca "no torneio", e ele ganharia o preço de segunda inscrição
            // por causa de si mesmo.
            // ⚠️ As inscrições ABSORVIDAS ficam de fora da conta: elas saem neste mesmo
            // SaveChanges, e dar o preço de segunda inscrição por causa de uma linha que vai
            // deixar de existir é cobrar (a menos) por uma inscrição que ninguém tem.
            var precisaCobrarOSegundo = antigo == null;
            var segundoRepete = precisaCobrarOSegundo
                && await QuemJaEstaNoTorneio.EstaAsync(_context, torneio.Id, novo.Id,
                       absorvidas.Select(a => a.DuplaId).Distinct());

            // QUEM FICA SOBE PRO LUGAR DO TITULAR, e daqui pra baixo é a troca do segundo nome
            // de sempre. 🗣️ Felipe escolheu assim pra que `Jogador1` continue querendo dizer
            // alguma coisa — o mais antigo dos dois que estão na inscrição — em vez de virar
            // mera posição. Ranking, Padelímetro e estatística leem os DOIS campos
            // (`Jogador1Id` ou `Jogador2Id`), então o que não pode em hipótese nenhuma é o
            // nome que saiu sobrar num deles.
            //
            // ⚠️ SÓ A FK, e a navegação `dupla.Jogador1` vem de graça: o ChangeTracker a arruma
            // no `SaveChangesAsync` logo abaixo, e `AvisarTrocaDeParceiroAsync` — que monta o
            // aviso com `dupla.Jogador1.Nome` — só roda DEPOIS disso. Medido, não suposto: sem
            // esta ordem o push chegaria ao Alexandre dizendo que o Alexandre trocou de
            // parceiro. Quem segura a ordem é
            // `O_aviso_de_quem_saiu_nomeia_quem_FICOU_e_nao_quem_saiu`.
            if (tirarOTitular)
            {
                dupla.Jogador1Id = fica.Id;
            }

            dupla.Jogador2Id = novo.Id;

            var ids = absorvidas.Select(a => a.DuplaId).Distinct().ToList();
            var solosParaSair = ids.Count == 0
                ? new List<Dupla>()
                : await _context.Duplas.Where(d => ids.Contains(d.Id)).ToListAsync();

            // O impedimento da inscrição sozinha dele entra ANTES da conta do valor: a taxa
            // herdada faz parte do que a dupla deve, e a pergunta "ainda está quitada?" logo
            // abaixo precisa vê-la. Regra em Services/JuntarInscricoes (Felipe, 13/10/2026).
            var impedimentoAoJuntar = JuntarInscricoes.LevarOImpedimento(dupla, solosParaSair, torneio);

            // A dupla estava SOZINHA e ganhou o segundo nome: o valor da inscrição passa a
            // contar duas pessoas — com TETO, porque quem se inscreveu antes de 08/08/2026 já
            // pagou pelos dois. Ver PrecoDaInscricao.AoEntrarOParceiro.
            //
            // ⚠️ ISTO NÃO COBRA NINGUÉM: só corrige o número que os somatórios de dinheiro, a
            // devolução e a base da taxa leem. A diferença é acertada com o organizador.
            if (precisaCobrarOSegundo && dupla.ValorInscricao is decimal valorAntes)
            {
                dupla.ValorInscricao = PrecoDaInscricao.AoEntrarOParceiro(
                    torneio, valorAntes, segundoRepete, ImpedimentosDa(dupla),
                    JuntarInscricoes.PrecoCombinado(torneio, solosParaSair, novo.Id, ImpedimentosDa));
            }

            // A dupla que ficou mais cara (o segundo nome, ou o impedimento que veio com ele) deixa de
            // estar quitada, e o dinheiro de cada um segue com ele (Services/ContaDaDupla). Dupla
            // quitada que só troca de parceiro continua quitada: a marca de quem saiu passa pra quem entra.
            var tambemAcertaram = new List<int>();
            if (dupla.Pago && antigo != null && dinheiroAntes.PorFora.Contains(antigo.Id)) tambemAcertaram.Add(novo.Id);
            foreach (var solo in solosParaSair)
                tambemAcertaram.AddRange((await JuntarInscricoes.DinheiroDeAsync(_context, torneio, solo)).PorFora);
            await JuntarInscricoes.LevarODinheiroAsync(_context, torneio, dupla, dinheiroAntes, tambemAcertaram);

            if (ids.Count > 0)
            {
                await JuntarInscricoes.ReapontarCobrancasDoPagarDepoisAsync(
                    _context, torneio.Id, ids, dupla.Id);

                _context.Duplas.RemoveRange(solosParaSair);
            }

            // ── QUEM ENTRA POR UMA TROCA TAMBÉM NÃO CLICOU EM NADA (16/09/2026) ──────────
            //
            // A segunda porta de "alguém te pôs numa dupla": o parceiro definido depois. A
            // pergunta de QUEM SAIU morre aqui — linha órfã traria a faixa de volta numa
            // inscrição que não é mais dele —, e a de quem entra nasce logo abaixo, depois do
            // SaveChanges: apagar e criar a mesma chave numa tacada só é o que o ChangeTracker
            // recusa quando a pessoa que entra é a mesma que acabou de sair.
            var perguntasQueSaem = await _context.InscritosPorOutro
                .Where(p => p.DuplaId == dupla.Id
                            && (p.JogadorId == (antigo == null ? 0 : antigo.Id) || p.JogadorId == novo.Id))
                .ToListAsync();
            _context.InscritosPorOutro.RemoveRange(perguntasQueSaem);

            await _context.SaveChangesAsync();

            // ⚠️ `ObterJogadorIdLogado()` e não `dupla.Jogador1Id`: quem faz a troca pode ser o
            // organizador, e é o nome de quem clicou que o aviso e a faixa precisam dizer.
            // Quem define o PRÓPRIO parceiro não gera pergunta nenhuma pra si (a régua já tira
            // o autor), e quem entra na dupla de quem clicou ganha a dele.
            _context.InscritosPorOutro.AddRange(InscricaoDeOutraPessoa.Perguntas(
                dupla.Id, novo.Id, null, ObterJogadorIdLogado(), DateTime.Now));
            await _context.SaveChangesAsync();

            var fraseDoPagamento = await JuntarInscricoes.FecharAContaAsync(_context, torneio, dupla, solosParaSair);

            await AvisarTrocaDeParceiroAsync(dupla, torneio, antigo, novo);
            await AvisarImpedimentoQueNaoEntrouAsync(torneio, dupla, impedimentoAoJuntar);

            var juntou = absorvidas.Count > 0
                ? " A inscrição sozinha dele saiu — agora é uma só."
                  + fraseDoPagamento
                : "";
            TempData["Sucesso"] = (antigo == null
                ? $"Parceiro definido: {novo.Nome}. Sua dupla está completa!"
                : $"Parceiro alterado de {antigo.Nome} para {novo.Nome}.") + juntou;
            return RedirectToAction("Details", "Torneios", new { id = torneioId });
        }

        // UM IMPEDIMENTO POR DUPLA: quem trazia o seu e viu a dupla ficar com o do outro é
        // avisado — perder calado é o "não está ficando salvo" do Andrey (Felipe, 13/10/2026).
        // Depois do SaveChanges de propósito: aviso de uma junção que não gravou mentiria.
        private async Task AvisarImpedimentoQueNaoEntrouAsync(
            Torneio torneio, Dupla dupla, JuntarInscricoes.ImpedimentoAoJuntar? juntou)
        {
            if (juntou == null || juntou.FicaramDeFora.Count == 0) return;

            var daDupla = AlteracaoDeImpedimento.TurnoAtual(dupla);
            var url = Url.Action("Details", "Torneios", new { id = torneio.Id });

            foreach (var deFora in juntou.FicaramDeFora)
            {
                await _pushService.EnviarParaJogadorAsync(deFora.JogadorId,
                    JuntarInscricoes.TituloDoImpedimentoQueNaoEntrou,
                    JuntarInscricoes.CorpoDoImpedimentoQueNaoEntrou(torneio.Nome, deFora.Turno, daDupla),
                    url, alcance: AlcanceDoAviso.AppSemEmail);
            }
        }

        // As regras que impedem alguém de entrar nesta dupla, num lugar só: valem tanto pra
        // quem é escolhido pelo CPF (TrocarParceiro) quanto pra quem aceita um convite.
        // Separar as duas cópias deixaria o caminho do convite mais frouxo que o outro — e
        // é justamente o caminho aberto por link, o que qualquer um alcança.
        // Devolve a mensagem do impedimento, ou null quando pode entrar.
        // `quemFicaNaDupla` é o par de quem entra. Só o caminho do TrocarParceiro sabe disso —
        // lá quem sai pode ser o titular (12/09/2026), e aí quem fica é o Jogador2. Quem não
        // passa (o aceite de convite) cai na dedução de sempre, logo abaixo.
        private async Task<string?> MotivoParaNaoSerParceiroAsync(
            Dupla dupla, Torneio torneio, Jogador candidato, bool juntarComInscricaoSolo = false,
            Jogador? quemFicaNaDupla = null)
        {
            // Não pode já estar em outra dupla desta MESMA categoria. Mas "já está inscrito"
            // tem dois sabores muito diferentes (ver Services/InscricaoRepetida): com dupla
            // fechada é um não; SOZINHO é justamente a inscrição que esta troca vem
            // substituir, e aí a resposta certa é perguntar se junta.
            var repetidas = await InscricaoRepetida.ProcurarAsync(
                _context, dupla.CategoriaId, new[] { candidato.Id }, ignorarDuplaId: dupla.Id);

            var recusa = InscricaoRepetida.MotivoParaRecusar(repetidas);
            if (recusa != null) return recusa;

            var juntaveis = InscricaoRepetida.QuePodemSerJuntadas(repetidas);
            if (juntaveis.Count > 0 && !juntarComInscricaoSolo)
            {
                return InscricaoRepetida.PerguntaParaJuntar(juntaveis)
                     + " Marque \"juntar com a inscrição que já existe\" e confirme de novo.";
            }

            // ⚠️ NÃO DÁ PRA ABSORVER UMA INSCRIÇÃO QUE JÁ ESTÁ NA CHAVE (09/09/2026).
            //
            // Juntar duas inscrições sozinhas APAGA a que sobra (FecharDuplaComAsync). Isso
            // sempre foi seguro porque inscrição sozinha ficava fora do sorteio — não havia
            // jogo apontando pra ela. Agora ela ENTRA na chave com os jogos dela, e
            // `Partida.Dupla1Id/Dupla2Id` são NOT NULL: o DELETE bate na FK e o jogador leva um
            // 500 ao tocar em "Aceitar". Passar seria pior que o erro — sumiria com jogos já
            // marcados no grupo de outras duplas.
            //
            // Escolher sozinho qual das duas vagas morre não é decisão de código: quem enxerga
            // a grade inteira é o organizador. Aqui a resposta é recusar e dizer o porquê.
            var idsJuntaveis = juntaveis.Select(j => j.DuplaId).Distinct().ToList();
            if (idsJuntaveis.Count > 0 && await _context.Partidas
                    .AnyAsync(p => idsJuntaveis.Contains(p.Dupla1Id) || idsJuntaveis.Contains(p.Dupla2Id)))
            {
                return $"{candidato.ComoChamar} já está inscrito sozinho nesta categoria e a inscrição dele "
                     + "JÁ TEM JOGO NA CHAVE. Juntar as duas agora apagaria esses jogos — fale com o "
                     + "organizador pra ele resolver as duas inscrições.";
            }

            // ...nem violar a regra de uma categoria por jogador (ignorando esta categoria,
            // onde a dupla já está inscrita).
            var bloqueio = await InscricaoTorneio.MotivoBloqueioMultiplasCategoriasAsync(
                _context, torneio, new[] { candidato.Id }, ignorarCategoriaId: dupla.CategoriaId);
            if (bloqueio != null) return bloqueio;

            // Mista e Casais são de um homem e uma mulher — e ESTA é a porta que a checagem
            // não podia deixar de fora: sem ela, bastava entrar sozinho na categoria e trocar
            // o parceiro depois pra furar a regra inteira. É o mesmo motivo que já traz o
            // Ranking RS pra cá.
            //
            // O par é o candidato com quem FICA na dupla — quando o titular é o próprio
            // candidato (troca do parceiro 2), quem fica é o Jogador1.
            var quemFica = quemFicaNaDupla
                ?? (dupla.Jogador1Id == candidato.Id ? dupla.Jogador2 : dupla.Jogador1);
            if (SexoDoJogador.MotivoParaNaoEntrar(dupla.Categoria.Nome, candidato, quemFica) is { } motivoSexo)
                return motivoSexo;

            // Anti-sandbagging pelo histórico DENTRO do Padelizou: o parceiro precisa poder
            // jogar nesta categoria.
            if (!string.IsNullOrEmpty(torneio.RestricaoCategoria) && torneio.RestricaoCategoria != "Livre")
            {
                var bloqueioHistorico = await MotivoBloqueioCategoriaAsync(
                    dupla.Categoria.Nome, candidato, null, torneio.RestricaoCategoria);
                if (bloqueioHistorico != null) return bloqueioHistorico;
            }

            // ...e anti-sandbagging pelo RANKING RS, que é a outra metade da mesma pergunta e
            // olha pra fora do Padelizou. As duas convivem: passar numa não isenta da outra.
            // Trocar de parceiro é uma das DUAS portas que inscrevem gente numa categoria — a
            // outra é o Create. Se esta checagem existisse só lá, bastava entrar sozinho e
            // trocar o parceiro depois pra furar a regra inteira.
            return await _rankingRs.MotivoDeRecusaAsync(torneio, dupla.Categoria,
                new[] { new ValidacaoPeloRankingRs.Pessoa(candidato.Nome, candidato.Cpf) });
        }

        // ── Convite de parceiro ────────────────────────────────────────────────────────
        // O link que fecha a dupla sem ninguém digitar o CPF do outro. Regras em
        // Services/ConviteDeParceiro.

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> GerarConvite(int duplaId)
        {
            var jogadorLogadoId = ObterJogadorIdLogado();
            if (jogadorLogadoId == null) return Forbid();

            var dupla = await _context.Duplas
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.Id == duplaId);
            if (dupla == null) return NotFound();

            var torneio = dupla.Categoria.Torneio;

            // Mesma razão de TrocarParceiro: time não tem parceiro, e o link geraria um
            // convite pra entrar numa linha que é de time.
            if (dupla.EhTime)
            {
                TempData["Erro"] = "Time não tem parceiro — a lista de times se altera em \"Gerenciar times e estrutura\".";
                return RedirectToAction("Details", "Torneios", new { id = torneio.Id });
            }

            bool ehDaDupla = dupla.Jogador1Id == jogadorLogadoId || dupla.Jogador2Id == jogadorLogadoId;
            if (!ehDaDupla && !await UsuarioEhOrganizadorAsync(torneio.Id)) return Forbid();

            if (dupla.Jogador2Id != null)
            {
                TempData["Erro"] = "Essa dupla já está completa.";
                return RedirectToAction("Details", "Torneios", new { id = torneio.Id });
            }

            // A MESMA janela do convite aceito (09/09/2026): gerar o link vale enquanto a dupla
            // não entrou em quadra. Se aqui fechasse antes, o dono ficaria sem como convidar
            // justamente na hora em que mais precisa — com a chave já sorteada e a vaga aberta.
            if (JanelaDoParceiro.MotivoParaNaoDefinir(dupla, torneio,
                    await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id)) is { } foraDaJanela)
            {
                TempData["Erro"] = foraDaJanela;
                return RedirectToAction("Details", "Torneios", new { id = torneio.Id });
            }

            // Gerar de novo TROCA o token: o link antigo para de valer. É o que se espera de
            // "gerar convite" quando o primeiro foi mandado pra pessoa errada.
            dupla.ConviteToken = ConviteDeParceiro.NovoToken();
            dupla.ConviteCriadoEm = DateTime.Now;
            await _context.SaveChangesAsync();

            TempData["ConviteDuplaId"] = dupla.Id;
            TempData["ConviteLink"] = Url.Action(nameof(Convite), "Duplas",
                new { token = dupla.ConviteToken }, Request.Scheme);
            // ⚠️ COM A ÂNCORA (09/11/2026). 🗣️ Deivid: *"vai lá pra cima e nada"*. O link era
            // criado, mas o quadro mora depois do Pix do organizador — que aparece justamente pra
            // quem deve — e caía abaixo da dobra no celular. Ver ConviteCriadoNaTelaTests.
            return RedirectToAction("Details", "Torneios", new { id = torneio.Id }, "conviteCriado");
        }

        // A tela que quem recebeu o link abre. Exige login: é ele quem vai virar parceiro,
        // e a conta dele é que diz quem ele é (o convite não pergunta CPF de ninguém).
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Convite(string? token)
        {
            var dupla = string.IsNullOrWhiteSpace(token) ? null : await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.ConviteToken == token);

            var torneio = dupla?.Categoria.Torneio;

            bool jaComecouAJogar = dupla != null
                && await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id);

            if (!ConviteDeParceiro.Valido(dupla, torneio, token, jaComecouAJogar))
            {
                ViewBag.Erro = ConviteDeParceiro.MotivoDeNaoValer(dupla, torneio, jaComecouAJogar);
                return View("ConviteInvalido");
            }

            var jogadorLogadoId = ObterJogadorIdLogado();

            // Convidar a si mesmo não fecha dupla nenhuma — melhor dizer isso do que
            // deixar aceitar e recusar depois com "o parceiro não pode ser você mesmo".
            ViewBag.SouEuMesmo = jogadorLogadoId == dupla!.Jogador1Id;
            ViewBag.Token = token;

            // O impedimento é mostrado JÁ na tela do convite: descobrir só no clique de
            // aceitar ("você já está nesta categoria") é descobrir tarde.
            if (jogadorLogadoId != null && !(bool)ViewBag.SouEuMesmo)
            {
                var eu = await _context.Jogadores.FindAsync(jogadorLogadoId.Value);
                if (eu != null)
                {
                    // ⚠️ "Você já está inscrito sozinho nesta categoria" NÃO é impedimento
                    // aqui: é exatamente a inscrição que este convite vem substituir, e aceitar
                    // é a resposta à pergunta de juntar. Antes essa checagem devolvia a
                    // pergunta ("marque juntar com a inscrição que já existe") numa tela que
                    // não tem essa caixa — a pessoa lia uma instrução impossível de seguir e
                    // ficava sem parceiro. Agora a tela AVISA que as duas viram uma só, e o
                    // aceite junta.
                    ViewBag.JuntaMinhaInscricaoSolo = InscricaoRepetida.QuePodemSerJuntadas(
                        await InscricaoRepetida.ProcurarAsync(
                            _context, dupla.CategoriaId, new[] { eu.Id }, ignorarDuplaId: dupla.Id)).Count > 0;

                    ViewBag.Impedimento = await MotivoParaNaoSerParceiroAsync(
                        dupla, torneio!, eu, juntarComInscricaoSolo: true);
                }
            }

            return View(dupla);
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> AceitarConvite(string? token)
        {
            var jogadorLogadoId = ObterJogadorIdLogado();
            if (jogadorLogadoId == null) return Forbid();

            var dupla = string.IsNullOrWhiteSpace(token) ? null : await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.ConviteToken == token);

            var torneio = dupla?.Categoria.Torneio;

            // A validade é conferida DE NOVO aqui, não só na tela: entre abrir o convite e
            // clicar em aceitar, outra pessoa pode ter aceitado o mesmo link.
            bool jaComecouAJogar = dupla != null
                && await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id);

            if (!ConviteDeParceiro.Valido(dupla, torneio, token, jaComecouAJogar))
            {
                ViewBag.Erro = ConviteDeParceiro.MotivoDeNaoValer(dupla, torneio, jaComecouAJogar);
                return View("ConviteInvalido");
            }

            if (jogadorLogadoId == dupla!.Jogador1Id)
            {
                TempData["Erro"] = "Você não pode ser parceiro de si mesmo.";
                return RedirectToAction(nameof(Convite), new { token });
            }

            var eu = await _context.Jogadores.FindAsync(jogadorLogadoId.Value);
            if (eu == null) return Forbid();

            // `juntarComInscricaoSolo: true`: quem aceita é o DONO da inscrição sozinha que
            // vai sair — o aceite dele é o consentimento, e a tela do convite já disse que as
            // duas viram uma só. As outras recusas (dupla fechada nesta categoria, sexo da
            // Mista, ranking) continuam valendo.
            var impedimento = await MotivoParaNaoSerParceiroAsync(
                dupla, torneio!, eu, juntarComInscricaoSolo: true);
            if (impedimento != null)
            {
                TempData["Erro"] = impedimento;
                return RedirectToAction(nameof(Convite), new { token });
            }

            var (juntou, fraseDoPagamento) = await FecharDuplaComAsync(dupla, torneio!, eu);

            TempData["Sucesso"] = $"Pronto! Você é parceiro de {dupla.Jogador1.Nome} em {torneio!.Nome}."
                + (juntou > 0 ? " Sua inscrição sozinha nesta categoria saiu — agora é uma só." : "")
                + fraseDoPagamento;

            // Quem chega por aqui veio de um link — muitas vezes o link que o parceiro mandou
            // pelo WhatsApp — e acabou de entrar num torneio. Mesmo motivo da inscrição: o
            // que vem a seguir é o sorteio, e o sorteio é aviso.
            TempData[ConviteDeInstalarApp.ChaveTempData] = ConviteDeInstalarApp.DuplaFechada;
            return RedirectToAction("Details", "Torneios", new { id = torneio.Id });
        }

        // A GRAVAÇÃO de "esta dupla fechou com fulano", num lugar só.
        //
        // ⚠️ Existem DOIS caminhos que fecham uma dupla sozinha: o convite por link (o
        // parceiro aceita) e o chamado do mural (o dono aceita). São portas opostas — em uma
        // decide quem entra, na outra decide quem já está —, mas o que acontece com o BANCO é
        // idêntico: preço recontado com teto, token queimado e os dois lados avisados.
        // Duplicar isso é como um dos caminhos passaria a cobrar diferente do outro sem
        // ninguém perceber. As regras de QUEM pode entrar continuam no
        // MotivoParaNaoSerParceiroAsync; aqui é só o efeito.
        // Devolve QUANTAS inscrições sozinhas do parceiro foram absorvidas (na prática 0 ou 1)
        // e a frase sobre o que já estava pago — as duas coisas vão pra mensagem de sucesso.
        private async Task<(int Juntadas, string FraseDoPagamento)> FecharDuplaComAsync(
            Dupla dupla, Torneio torneio, Jogador novoParceiro)
        {
            var dinheiroAntes = await JuntarInscricoes.DinheiroDeAsync(_context, torneio, dupla);

            // ── A INSCRIÇÃO SOZINHA DO PARCEIRO SAI JUNTO ────────────────────────────────
            //
            // ⚠️ ISTO É O CASO COMUM DO MURAL, não a exceção: os dois lados estão na lista
            // "procurando parceiro" da MESMA categoria, e é justamente por isso que um chamou
            // o outro. Sem isto, fechar a dupla deixava a pessoa inscrita duas vezes na
            // categoria — e o MotivoParaNaoSerParceiroAsync, que existe pra impedir isso,
            // respondia com a pergunta de juntar ("marque juntar com a inscrição que já
            // existe") numa tela que não tem essa caixa: beco sem saída, e o Gabriel não
            // conseguia aceitar ninguém (relato de 19/08/2026).
            //
            // Aqui a resposta à pergunta é o próprio ato: quem chama e quem aceita estão
            // dizendo "esta dupla substitui a inscrição sozinha". As telas avisam ANTES do
            // clique (Views/Duplas/Chamados e Convite) — o que não pode é o servidor apagar
            // algo que ninguém viu escrito em lugar nenhum.
            var juntaveis = InscricaoRepetida.QuePodemSerJuntadas(
                await InscricaoRepetida.ProcurarAsync(
                    _context, dupla.CategoriaId, new[] { novoParceiro.Id }, ignorarDuplaId: dupla.Id));

            var idsAbsorvidos = juntaveis.Select(j => j.DuplaId).Distinct().ToList();

            var absorvidas = idsAbsorvidos.Count == 0
                ? new List<Dupla>()
                : await _context.Duplas
                    .Include(d => d.Jogador1)
                    .Where(d => idsAbsorvidos.Contains(d.Id))
                    .ToListAsync();

            // ⚠️ Perguntado ANTES de gravar: depois, esta própria inscrição já coloca a pessoa
            // "no torneio", e ela ganharia o preço de segunda inscrição por causa de si mesma.
            // E as inscrições ABSORVIDAS ficam de fora pelo mesmo motivo: elas somem neste
            // mesmo SaveChanges — cobrar o preço de segunda por causa delas seria dar desconto
            // por uma inscrição que deixou de existir.
            var repete = await QuemJaEstaNoTorneio.EstaAsync(
                _context, torneio.Id, novoParceiro.Id, idsAbsorvidos);

            dupla.Jogador2Id = novoParceiro.Id;

            // O impedimento da inscrição sozinha do parceiro entra ANTES da conta do valor —
            // a taxa herdada faz parte do que a dupla deve. Regra em Services/JuntarInscricoes.
            var impedimentoAoJuntar = JuntarInscricoes.LevarOImpedimento(dupla, absorvidas, torneio);

            // A dupla estava sozinha e fechou: o valor passa a contar duas pessoas, com TETO
            // — quem se inscreveu antes de 08/08/2026 já pagou pelos dois. A regra mora no
            // PrecoDaInscricao justamente porque mais de um caminho chega até ela.
            if (dupla.ValorInscricao is decimal valorAntes)
            {
                dupla.ValorInscricao = PrecoDaInscricao.AoEntrarOParceiro(
                    torneio, valorAntes, repete, ImpedimentosDa(dupla),
                    JuntarInscricoes.PrecoCombinado(torneio, absorvidas, novoParceiro.Id, ImpedimentosDa));
            }

            // Token usado não volta a valer: sem isto, o mesmo link fecharia a dupla de novo
            // se o parceiro saísse depois.
            dupla.ConviteToken = null;
            dupla.ConviteCriadoEm = null;

            // "A VAGA É A MESMA, NINGUÉM PERDE LUGAR" — a promessa que o texto de juntar faz
            // (ver InscricaoRepetida.PerguntaParaJuntar) vale também pra FILA: se a inscrição
            // que sai tinha vaga confirmada e a que fica está na lista de espera, quem
            // sobrevive é a vaga confirmada. Sem isto, juntar apagaria uma vaga da categoria e
            // ainda deixaria a dupla esperando na fila por ela.
            if (dupla.EmListaDeEspera && absorvidas.Any(d => !d.EmListaDeEspera))
                dupla.EmListaDeEspera = false;

            // A dupla fechou: os OUTROS chamados desta inscrição não têm mais o que responder.
            // Deixá-los de pé daria ao dono uma lista de gente pra "aceitar" numa vaga que não
            // existe mais — e o segundo aceite trocaria o parceiro sem ninguém ter pedido.
            //
            // ⚠️ Os chamados da inscrição ABSORVIDA entram na mesma conta: ela vai ser
            // apagada, e quem chamou POR LÁ está esperando resposta do mesmo jeito. O banco
            // apaga essas linhas em cascata (ver DbPadelContext), mas cascata não avisa
            // ninguém — e é o aviso que importa aqui.
            var idsDasInscricoes = idsAbsorvidos.Append(dupla.Id).ToList();
            var chamadosPendentes = await _context.ChamadosDoMural
                .Where(c => idsDasInscricoes.Contains(c.DuplaId))
                .ToListAsync();

            // ⚠️ QUEM FICOU DE FORA É AVISADO (Felipe, 17/08/2026). Sem isto a pessoa segue
            // esperando uma resposta que nunca vem, e não procura outro parceiro — o silêncio
            // custa a vaga dela. Os ids são lidos ANTES do RemoveRange: depois dele a lista
            // some, e não haveria mais a quem avisar.
            //
            // O nome que vai no aviso é o do DONO de cada inscrição: quem chamou o parceiro
            // que estava sozinho precisa ler o nome DELE ("fulano fechou dupla com outra
            // pessoa"), não o do dono desta aqui, de quem essa pessoa nunca ouviu falar.
            var ficaramDeFora = chamadosPendentes
                .Where(c => c.CandidatoId != novoParceiro.Id && c.CandidatoId != dupla.Jogador1Id)
                .GroupBy(c => c.DuplaId)
                .ToDictionary(g => g.Key, g => g.Select(c => c.CandidatoId).Distinct().ToList());

            if (chamadosPendentes.Count > 0) _context.ChamadosDoMural.RemoveRange(chamadosPendentes);

            // ⚠️ QUEM JÁ PAGOU CONTINUA PAGO (Felipe, 19/08/2026). A linha some, o dinheiro
            // não: sem isto, quem tinha pago a própria inscrição sozinha virava devedor ao
            // fechar dupla — lembrete de pagamento e cobrança de novo na quadra por um
            // dinheiro que já estava na conta. Só a parte dele, desde 26/12/2026: o que falta é do
            // outro. Regra em Services/JuntarInscricoes.
            var tambemAcertaram = new List<int>();
            foreach (var solo in absorvidas)
                tambemAcertaram.AddRange((await JuntarInscricoes.DinheiroDeAsync(_context, torneio, solo)).PorFora);
            await JuntarInscricoes.LevarODinheiroAsync(_context, torneio, dupla, dinheiroAntes, tambemAcertaram);

            // E as cobranças de "pagar depois" apontam pra inscrição que ficou — senão o
            // pagamento que confirmasse DEPOIS do aceite procuraria uma linha apagada.
            await JuntarInscricoes.ReapontarCobrancasDoPagarDepoisAsync(
                _context, torneio.Id, idsAbsorvidos, dupla.Id);

            // As inscrições sozinhas absorvidas saem no MESMO SaveChanges que fecha a dupla:
            // apagar antes deixaria a pessoa sem inscrição nenhuma se a gravação falhasse no
            // meio — a mesma ordem que a inscrição nova (Create) já usa.
            if (absorvidas.Count > 0) _context.Duplas.RemoveRange(absorvidas);

            await _context.SaveChangesAsync();
            var fraseDoPagamento = await JuntarInscricoes.FecharAContaAsync(_context, torneio, dupla, absorvidas);

            await AvisarTrocaDeParceiroAsync(dupla, torneio, null, novoParceiro);
            await AvisarImpedimentoQueNaoEntrouAsync(torneio, dupla, impedimentoAoJuntar);

            foreach (var (duplaId, candidatos) in ficaramDeFora)
            {
                var dono = duplaId == dupla.Id
                    ? dupla.Jogador1?.ComoChamar
                    : absorvidas.FirstOrDefault(d => d.Id == duplaId)?.Jogador1?.ComoChamar;

                await AvisarQueAVagaFoiPreenchidaAsync(torneio, dono ?? "A pessoa", candidatos);
            }

            return (absorvidas.Count, fraseDoPagamento);
        }

        // ── O chamado do mural ("quero jogar com você") ────────────────────────────────
        // A lista de inscritos já mostra quem está SEM PARCEIRO; este POST é a ação em cima
        // dela. O recado vai pro dono da inscrição, que aceita ou recusa na tela de Chamados
        // (logo abaixo). Regras em Services/MuralDeParceiros.
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> ChamarParaDupla(int duplaId)
        {
            var candidatoId = ObterJogadorIdLogado();
            if (candidatoId == null) return Forbid();

            var dupla = await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.Id == duplaId);

            var torneio = dupla?.Categoria.Torneio;

            // O que ESTE candidato já tem nesta categoria. Sem `ignorarDuplaId`: a inscrição que
            // ele está chamando é de OUTRA pessoa, e a régua já recusa a própria logo acima.
            var minhasInscricoes = dupla == null
                ? new List<InscricaoRepetida.Achado>()
                : await InscricaoRepetida.ProcurarAsync(_context, dupla.CategoriaId, new[] { candidatoId.Value });

            if (MuralDeParceiros.MotivoParaNaoChamar(dupla, torneio, candidatoId.Value, minhasInscricoes,
                    dupla != null && await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id))
                is { } motivo)
            {
                TempData["Erro"] = motivo;
                return torneio == null
                    ? RedirectToAction("Index", "Torneios")
                    : RedirectToAction("Details", "Torneios", new { id = torneio.Id });
            }

            // Um chamado por pessoa por inscrição. A checagem aqui é a MENSAGEM amigável;
            // quem segura o clique duplo de verdade é o índice único do banco.
            bool jaChamei = await _context.ChamadosDoMural
                .AnyAsync(c => c.DuplaId == duplaId && c.CandidatoId == candidatoId.Value);
            if (!jaChamei)
            {
                _context.ChamadosDoMural.Add(new ChamadoDoMural
                {
                    DuplaId = duplaId,
                    CandidatoId = candidatoId.Value,
                    CriadoEm = DateTime.Now,
                });

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateException)
                {
                    // Corrida do clique duplo: o índice segurou a segunda linha, e a resposta
                    // certa é a mesma do "já chamou".
                    jaChamei = true;
                }
            }

            var candidato = await _context.Jogadores.FindAsync(candidatoId.Value);
            if (!jaChamei && candidato != null)
            {
                // Recado individual, disparado por um clique humano — não é rajada. Sem
                // e-mail mesmo assim: perder um chamado social não custa conta de ninguém,
                // e a cota do e-mail já queimou duas vezes.
                try
                {
                    // ⚠️ O aviso leva pra tela de DECIDIR, não pro perfil do candidato
                    // (Felipe, 17/08/2026). Antes ele largava a pessoa no perfil e o texto
                    // mandava "mande o convite por link da sua inscrição" — ou seja, o aviso
                    // terminava em tarefa manual: voltar pro torneio, gerar link, mandar por
                    // WhatsApp, esperar o outro abrir. Agora o toque no aviso cai onde tem
                    // Aceitar e Recusar.
                    await _pushService.EnviarParaJogadorAsync(dupla!.Jogador1Id,
                        MuralDeParceiros.TituloDoAviso,
                        MuralDeParceiros.CorpoDoAviso(candidato.ComoChamar, torneio!.Nome),
                        Url.Action("Chamados", "Duplas", new { duplaId }),
                        AlcanceDoAviso.AppSemEmail);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Falha ao avisar o chamado do mural da dupla {DuplaId}.", duplaId);
                }
            }

            TempData["Sucesso"] = jaChamei
                ? $"Você já tinha chamado — o recado está com {dupla!.Jogador1.ComoChamar}."
                : $"Recado enviado! Se {dupla!.Jogador1.ComoChamar} topar, quem fecha a dupla é ele(a) — pelo convite da própria inscrição.";
            return RedirectToAction("Details", "Torneios", new { id = torneio!.Id });
        }

        // ── ACEITAR OU RECUSAR QUEM CHAMOU ─────────────────────────────────────────────
        //
        // É pra cá que o aviso "Alguém quer fechar dupla com você" leva (Felipe, 17/08/2026).
        // Antes ele largava a pessoa no perfil do candidato e pedia pra ela mandar o convite
        // por link — o aviso terminava em tarefa manual, e a dupla dependia de o dono lembrar
        // de voltar, gerar o link e mandar por WhatsApp.
        [HttpGet]
        [Authorize]
        public async Task<IActionResult> Chamados(int duplaId)
        {
            var donoId = ObterJogadorIdLogado();
            if (donoId == null) return Forbid();

            var dupla = await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Jogador2)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.Id == duplaId);

            if (dupla == null) return NotFound();
            // Só o DONO da inscrição decide. Sem isto, qualquer um veria a lista de quem
            // chamou quem — e a rota é o que protege, não a tela.
            if (dupla.Jogador1Id != donoId) return Forbid();

            var chamados = await _context.ChamadosDoMural
                .Include(c => c.Candidato)
                .Where(c => c.DuplaId == duplaId)
                .OrderBy(c => c.CriadoEm)
                .ToListAsync();

            ViewBag.Dupla = dupla;
            ViewBag.Torneio = dupla.Categoria.Torneio;

            // QUEM DESTES ESTÁ INSCRITO SOZINHO NESTA CATEGORIA. Aceitar junta as duas
            // inscrições (a dele sai), e isso precisa estar dito ANTES do clique: apagar a
            // inscrição de alguém é o tipo de efeito que ninguém descobre depois.
            var repetidas = await InscricaoRepetida.ProcurarAsync(
                _context, dupla.CategoriaId, chamados.Select(c => c.CandidatoId), ignorarDuplaId: dupla.Id);

            ViewBag.CandidatosComInscricaoSolo = InscricaoRepetida.QuePodemSerJuntadas(repetidas)
                .Select(a => a.JogadorId).ToHashSet();

            // ⚠️ A MESMA consulta já rodava e METADE do resultado era jogada fora. Quem já FECHOU
            // dupla nesta categoria não pode ser aceito — e sem isto o dono só descobre apertando
            // o botão e levando um erro. Cobre os chamados que já estavam de pé antes da régua
            // nova e os que ainda vão nascer pelo caminho "chamou, e depois fechou dupla".
            ViewBag.CandidatosQueJaFecharam = repetidas
                .Where(a => a.Situacao == InscricaoRepetida.Situacao.ComParceiro)
                .GroupBy(a => a.JogadorId)
                .ToDictionary(g => g.Key, g => g.First().NomeDoParceiro ?? "outra pessoa");

            // Por que não dá pra aceitar (dupla já fechou, a dupla já entrou em quadra): a tela
            // mostra o motivo no lugar do botão, em vez de oferecer o que o servidor vai recusar.
            ViewBag.MotivoParaNaoAceitar = MuralDeParceiros.MotivoParaNaoAceitar(
                dupla, dupla.Categoria.Torneio, donoId.Value,
                await JanelaDoParceiro.JaComecouAJogarAsync(_context, duplaId));

            return View(chamados);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AceitarChamado(int duplaId, int candidatoId)
        {
            var donoId = ObterJogadorIdLogado();
            if (donoId == null) return Forbid();

            var dupla = await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.Id == duplaId);

            var torneio = dupla?.Categoria.Torneio;

            // A MESMA régua da tela, conferida de novo aqui: entre abrir a lista e tocar em
            // aceitar, o torneio pode ter fechado ou a dupla pode ter sido fechada por outro
            // caminho (o convite por link continua existindo).
            if (MuralDeParceiros.MotivoParaNaoAceitar(dupla, torneio, donoId.Value,
                    dupla != null && await JanelaDoParceiro.JaComecouAJogarAsync(_context, dupla.Id)) is { } motivo)
            {
                TempData["Erro"] = motivo;
                return torneio == null
                    ? RedirectToAction("Index", "Torneios")
                    : RedirectToAction("Details", "Torneios", new { id = torneio.Id });
            }

            // O chamado precisa EXISTIR: aceitar sem ele seria uma porta lateral pra colocar
            // qualquer pessoa na própria dupla sem que ela tenha se oferecido.
            var chamado = await _context.ChamadosDoMural
                .FirstOrDefaultAsync(c => c.DuplaId == duplaId && c.CandidatoId == candidatoId);

            if (chamado == null)
            {
                TempData["Erro"] = "Esse chamado não existe mais.";
                return RedirectToAction(nameof(Chamados), new { duplaId });
            }

            var candidato = await _context.Jogadores.FindAsync(candidatoId);
            if (candidato == null)
            {
                TempData["Erro"] = "Não encontrei esse jogador.";
                return RedirectToAction(nameof(Chamados), new { duplaId });
            }

            // As MESMAS regras de quem pode entrar numa dupla que o convite por link usa
            // (categoria, sexo da Mista, anti-sandbagging, Ranking RS, inscrição repetida).
            //
            // `juntarComInscricaoSolo: true`: no mural, quem chamou ESTÁ, quase sempre, na
            // mesma lista de "procurando parceiro" — o chamado dele é a oferta de juntar, e
            // aceitar é a resposta. Sem isto a tela devolvia "marque juntar com a inscrição que
            // já existe" e não tinha caixa nenhuma pra marcar: nada era aceitável ali.
            // A tela mostra o efeito em cada candidato nessa situação (Views/Duplas/Chamados).
            var impedimento = await MotivoParaNaoSerParceiroAsync(
                dupla!, torneio!, candidato, juntarComInscricaoSolo: true);
            if (impedimento != null)
            {
                TempData["Erro"] = impedimento;
                return RedirectToAction(nameof(Chamados), new { duplaId });
            }

            // ⚠️ O CANDIDATO PODE TER TIRADO O PEDIDO NESTE SEGUNDO (botão novo de 21/08/2026).
            // O `RemoveRange` lá dentro inclui a linha que ele acabou de apagar, e o
            // `SaveChanges` que estoura é O MESMO que grava o Jogador2Id, recalcula o valor e
            // leva o pagamento junto. A transação faz rollback e nada corrompe — mas sem este
            // catch o dono levaria um 500 no caminho do dinheiro.
            int juntou;
            string fraseDoPagamento;
            try
            {
                (juntou, fraseDoPagamento) = await FecharDuplaComAsync(dupla!, torneio!, candidato);
            }
            catch (DbUpdateConcurrencyException)
            {
                TempData["Erro"] = "Esse chamado não existe mais — a pessoa retirou o pedido.";
                return RedirectToAction(nameof(Chamados), new { duplaId });
            }

            TempData["Sucesso"] = $"Dupla fechada com {candidato.ComoChamar}!"
                + (juntou > 0 ? " A inscrição sozinha dele(a) saiu — agora é uma só." : "")
                + fraseDoPagamento;
            return RedirectToAction("Details", "Torneios", new { id = torneio!.Id });
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecusarChamado(int duplaId, int candidatoId)
        {
            var donoId = ObterJogadorIdLogado();
            if (donoId == null) return Forbid();

            // Recusar não depende de o torneio estar aberto: limpar a própria lista é sempre
            // permitido ao dono, e é o oposto de uma ação com efeito sobre terceiros.
            var dupla = await _context.Duplas
                .Include(d => d.Jogador1)
                .Include(d => d.Categoria).ThenInclude(c => c.Torneio)
                .FirstOrDefaultAsync(d => d.Id == duplaId);
            if (dupla == null) return NotFound();
            if (dupla.Jogador1Id != donoId) return Forbid();

            var chamado = await _context.ChamadosDoMural
                .FirstOrDefaultAsync(c => c.DuplaId == duplaId && c.CandidatoId == candidatoId);

            if (chamado != null)
            {
                _context.ChamadosDoMural.Remove(chamado);
                await _context.SaveChangesAsync();

                // ⚠️ QUEM CHAMOU É AVISADO (decisão do Felipe, 17/08/2026 — a primeira versão
                // calava, com o argumento de que "avisar só machuca"). O motivo dele é melhor:
                // quem chamou fica ESPERANDO. Sem resposta, a pessoa não sabe se ainda tem
                // chance e não procura outro parceiro — o silêncio custa a vaga dela.
                //
                // Só avisa se o chamado EXISTIA: recusar duas vezes (dois toques, duas abas)
                // não pode mandar dois avisos.
                await AvisarRecusaAsync(dupla, candidatoId);

                TempData["Sucesso"] = "Recusado. Avisamos ele(a) que não deu dessa vez.";
            }
            else
            {
                // ⚠️ A FRASE ESTAVA FORA DO `if` e mentia: dizia "avisamos ele(a)" mesmo quando
                // não havia chamado nenhum pra recusar. Antes isso só acontecia no toque duplo
                // do próprio dono; agora que o candidato pode TIRAR o pedido, a corrida virou
                // rotina — ele desiste enquanto o dono recusa.
                TempData["Erro"] = MuralDeParceiros.PedidoJaNaoEstava;
            }

            return RedirectToAction(nameof(Chamados), new { duplaId });
        }

        // TIRAR O PRÓPRIO PEDIDO (pedido do Felipe, 21/08/2026): "se ele se candidatou para
        // jogar, e se arrependeu, ele pode remover essa solicitação".
        //
        // ⚠️ A AUTORIZAÇÃO É A PRÓPRIA CLÁUSULA `WHERE`: procura por (duplaId, candidatoId=eu).
        // Buscar só por `duplaId` e comparar depois criaria um oráculo de "quem chamou quem" —
        // que é exatamente o dado que a tela de Chamados protege com Forbid.
        //
        // ⚠️ NÃO AVISA O DONO. A régua dos avisos deste arquivo é "avisa quem fica ESPERANDO";
        // tirar o pedido não deixa ninguém esperando, só encolhe a lista dele — e a lista é
        // recalculada a cada abertura da tela.
        //
        // ⚠️ NÃO DEPENDE DE O TORNEIO ESTAR ABERTO, pelo mesmo motivo escrito no Recusar: com a
        // inscrição fechada, limpar o próprio pedido é mais urgente, não menos.
        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TirarChamado(int duplaId, int? torneioId)
        {
            var candidatoId = ObterJogadorIdLogado();
            if (candidatoId == null) return Forbid();

            var chamado = await _context.ChamadosDoMural
                .FirstOrDefaultAsync(c => c.DuplaId == duplaId && c.CandidatoId == candidatoId.Value);

            if (chamado != null)
            {
                _context.ChamadosDoMural.Remove(chamado);
                try
                {
                    await _context.SaveChangesAsync();
                    TempData["Sucesso"] = MuralDeParceiros.PedidoRetirado;
                }
                catch (DbUpdateConcurrencyException)
                {
                    // O dono recusou no mesmo segundo: o delete afeta 0 linhas e o EF joga. Sem
                    // este catch, o candidato leva um 500 num botão de desistir.
                    TempData["Sucesso"] = MuralDeParceiros.PedidoJaNaoEstava;
                }
            }
            else
            {
                TempData["Sucesso"] = MuralDeParceiros.PedidoJaNaoEstava;
            }

            var destino = torneioId ?? await _context.Duplas
                .Where(d => d.Id == duplaId)
                .Select(d => (int?)d.Categoria.TorneioId)
                .FirstOrDefaultAsync();

            return destino == null
                ? RedirectToAction("Index", "Torneios")
                : RedirectToAction("Details", "Torneios", new { id = destino.Value });
        }

        // "Não deu dessa vez", pra quem foi recusado. Mesmo alcance e mesmo cuidado do aviso
        // de vaga preenchida: sem e-mail, e falha aqui não desfaz a recusa (que já está gravada).
        private async Task AvisarRecusaAsync(Dupla dupla, int candidatoId)
        {
            var torneio = dupla.Categoria?.Torneio;
            if (torneio == null) return;

            try
            {
                var url = Url.Action("Details", "Torneios", new { id = torneio.Id });
                var dono = dupla.Jogador1?.ComoChamar ?? "A pessoa";

                await _pushService.EnviarParaJogadorAsync(candidatoId,
                    MuralDeParceiros.TituloDaRecusa,
                    MuralDeParceiros.CorpoDaRecusa(dono, torneio.Nome),
                    url, AlcanceDoAviso.AppSemEmail);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao avisar a recusa do candidato {CandidatoId}.", candidatoId);
            }
        }

        // "A vaga já foi preenchida", pra quem chamou e não foi o escolhido.
        //
        // ⚠️ Texto PRÓPRIO, diferente do da recusa: aqui ninguém recusou ninguém — outra pessoa
        // chegou antes. Dizer "recusou" pra quem só perdeu a corrida é falso e dói à toa.
        //
        // Sem e-mail (AppSemEmail): é recado social, não pede resposta e é rajada em potencial
        // (uma inscrição concorrida avisa vários de uma vez). Mesma régua do resultado de
        // partida — ver AlcanceDoAviso.
        private async Task AvisarQueAVagaFoiPreenchidaAsync(Torneio torneio, string dono, IReadOnlyList<int> candidatos)
        {
            if (candidatos.Count == 0) return;

            try
            {
                var url = Url.Action("Details", "Torneios", new { id = torneio.Id });
                var corpo = MuralDeParceiros.CorpoDaVagaPreenchida(dono, torneio.Nome);

                foreach (var candidatoId in candidatos)
                {
                    await _pushService.EnviarParaJogadorAsync(candidatoId,
                        MuralDeParceiros.TituloDaVagaPreenchida, corpo, url, AlcanceDoAviso.AppSemEmail);
                }
            }
            catch (Exception ex)
            {
                // Aviso é acessório: a dupla já fechou e não pode ser desfeita por causa disso.
                _logger.LogWarning(ex, "Falha ao avisar quem ficou de fora no torneio {TorneioId}.", torneio.Id);
            }
        }

        // Quem saiu precisa saber que saiu; quem entrou, que entrou. Push é acessório:
        // a troca já foi gravada e não pode falhar por causa de notificação.
        private async Task AvisarTrocaDeParceiroAsync(Dupla dupla, Torneio torneio, Jogador? antigo, Jogador novo)
        {
            try
            {
                var url = Url.Action("Details", "Torneios", new { id = torneio.Id });

                if (antigo != null)
                {
                    await _pushService.EnviarParaJogadorAsync(antigo.Id,
                        "Você saiu de uma dupla",
                        $"{dupla.Jogador1.Nome} trocou de parceiro em {torneio.Nome}.", url, alcance: AlcanceDoAviso.AppSemEmail);
                }

                await _pushService.EnviarParaJogadorAsync(novo.Id,
                    "Você entrou numa dupla!",
                    $"{dupla.Jogador1.Nome} te escolheu como parceiro em {torneio.Nome} · {dupla.Categoria.Nome}.", url, alcance: AlcanceDoAviso.AppSemEmail);

                await _pushService.EnviarParaJogadorAsync(dupla.Jogador1Id,
                    "Dupla atualizada",
                    $"Seu parceiro em {torneio.Nome} agora é {novo.Nome}.", url, alcance: AlcanceDoAviso.AppSemEmail);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao notificar troca de parceiro da dupla {DuplaId}.", dupla.Id);
            }
        }

        // Avisa a própria dupla que está dentro. Quem paga recebe o mesmo aviso pelo
        // PagamentoInscricaoService, quando a cobrança confirma.
        // Quando alguém inscreve OUTRA pessoa, o aviso dela precisa dizer quem foi: "inscrição
        // confirmada" sozinho deixa a pessoa achando que ela mesma se inscreveu, e quem só
        // descobre pela chave sorteada já perdeu o prazo de reclamar. É o mesmo push de sempre,
        // com o autor no texto — mandar um segundo aviso só pra isso viraria barulho.
        private async Task NotificarInscricaoConfirmadaAsync(
            Torneio torneio, string categoriaNome, IEnumerable<int> jogadorIds, bool emListaDeEspera,
            int duplaId)
        {
            var url = Url.Action("Details", "Torneios", new { id = torneio.Id });

            var autorId = ObterJogadorIdLogado();
            var autorNome = autorId == null
                ? null
                : (await _context.Jogadores.FindAsync(autorId.Value))?.ComoChamar;

            // ⚠️ O AVISO DE QUEM NÃO CLICOU LEVA PRA TELA DA RECUSA, e não pra do torneio
            // (16/09/2026). A tela do torneio é a página mais longa do site: mandar pra lá quem
            // acabou de descobrir que está num torneio é esconder a saída no meio dela.
            var urlDaRecusa = Url.Action("RecusarInscricao", "Torneios", new { duplaId });

            foreach (var jogadorId in jogadorIds)
            {
                bool inscritoPorOutro = autorId != null && jogadorId != autorId.Value;

                // 🗣️ A frase do aviso é do Felipe, e mora em Services/InscricaoDeOutraPessoa
                // com os testes dela: "Você foi inscrito para um torneio por Maickel".
                var titulo = inscritoPorOutro
                    ? TextoDeQuemFoiInscrito.Titulo(autorNome)
                    : emListaDeEspera ? "Você entrou na lista de espera" : "Inscrição confirmada!";

                var corpo = inscritoPorOutro
                    ? TextoDeQuemFoiInscrito.Corpo(torneio.Nome, categoriaNome, emListaDeEspera)
                    : emListaDeEspera
                        ? $"{torneio.Nome} · {categoriaNome} estava lotado. Se alguém desistir, vocês são chamados."
                        : $"{torneio.Nome} · {categoriaNome}. Boa sorte!";

                try
                {
                    await _pushService.EnviarParaJogadorAsync(jogadorId, titulo, corpo,
                        inscritoPorOutro ? urlDaRecusa : url, alcance: AlcanceDoAviso.AppSemEmail);
                }
                catch (Exception ex)
                {
                    // Push é acessório — a inscrição já foi salva, não pode falhar por isso.
                    _logger.LogWarning(ex, "Falha ao notificar inscrição do jogador {JogadorId}.", jogadorId);
                }
            }
        }

        // Monta a mensagem de bloqueio se algum dos jogadores já comprovou nível (conforme o
        // gatilho do torneio) numa categoria mais forte que a escolhida. null = ninguém impedido.
        private async Task<string?> MotivoBloqueioCategoriaAsync(string categoriaAlvo, Jogador? j1, Jogador? j2, string modo)
        {
            int ordemAlvo = EstatisticasService.OrdemCategoria(categoriaAlvo);
            if (ordemAlvo == 0) return null; // categoria sem tier reconhecido não trava

            var niveis = await _estatisticas.ObterNiveisComprovadosAsync(modo);
            var impedidos = new List<string>();

            foreach (var j in new[] { j1, j2 })
            {
                if (j == null) continue;
                if (niveis.TryGetValue(j.Id, out var nivel) && nivel.Ordem > ordemAlvo)
                {
                    string comoComprovou = EstatisticasService.RotuloComprovacao(nivel.MelhorFase);
                    impedidos.Add($"{j.Nome} ({comoComprovou} na {nivel.Categoria})");
                }
            }

            if (impedidos.Count == 0) return null;

            return $"Não é possível inscrever nesta categoria: {string.Join(" e ", impedidos)}. "
                 + $"Esse nível já comprovado impede jogar uma categoria mais fraca. "
                 + $"Peça ao organizador para liberar a inscrição, se for o caso.";
        }

        // Checa se a categoria ou o torneio (somando todas as categorias) já bateram no
        // limite de duplas confirmadas (fora da lista de espera). Null = sem limite configurado.
        // `ignorarDuplaIds` são as inscrições que saem no mesmo movimento (as sozinhas que a
        // nova inscrição junta): a vaga delas é a mesma que a nova ocupa, e contá-las duas
        // vezes mandaria pra fila quem não tirou vaga de ninguém.
        private async Task<bool> CategoriaOuTorneioEstaCheioAsync(
            Categoria categoria, Torneio torneio, IReadOnlyList<int>? ignorarDuplaIds = null)
        {
            var ignoradas = ignorarDuplaIds?.ToList() ?? new List<int>();

            if (categoria.LimiteDuplas.HasValue)
            {
                int naCategoria = await _context.Duplas.CountAsync(d => d.CategoriaId == categoria.Id
                    && !d.EmListaDeEspera && !ignoradas.Contains(d.Id));
                if (naCategoria >= categoria.LimiteDuplas.Value) return true;
            }

            if (torneio.LimiteDuplasTotal.HasValue)
            {
                int noTorneio = await _context.Duplas.CountAsync(d => d.Categoria.TorneioId == torneio.Id
                    && !d.EmListaDeEspera && !ignoradas.Contains(d.Id));
                if (noTorneio >= torneio.LimiteDuplasTotal.Value) return true;
            }

            return false;
        }

        private int? ObterJogadorIdLogado()
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(claim, out var id) ? id : null;
        }

        // O usuário logado manda neste torneio? (usado para liberar o bloqueio de categoria e
        // pra trocar parceiro de qualquer dupla). Organizador do torneio ou admin do
        // Padelizou — mesma régua do TorneiosController.EhOrganizadorAsync.
        private async Task<bool> UsuarioEhOrganizadorAsync(int torneioId)
        {
            var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(claim, out var jogadorId) || jogadorId <= 0) return false;

            if (await _context.TorneioOrganizadores
                    .AnyAsync(o => o.TorneioId == torneioId && o.JogadorId == jogadorId))
                return true;

            return await _context.Jogadores
                .AnyAsync(j => j.Id == jogadorId && (j.IsAdminRaiz || j.IsAdminGeral));
        }
    }
}
