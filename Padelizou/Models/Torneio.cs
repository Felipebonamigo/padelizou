using System;
using System.Collections.Generic;

namespace Padelizou.Models;

using padelizou.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
[Table("Torneio")]
public partial class Torneio
{
    public int Id { get; set; }

    public string Nome { get; set; } = null!;

    public string Codigo { get; set; } = null!;

    public virtual ICollection<Categoria> Categorias { get; set; } = new List<Categoria>();

    // Quem organiza vive em TorneioOrganizadores (vários por torneio, com NivelAcesso).
    // A entidade Organizador antiga foi removida em 26/07/2026 — tabela estava vazia.
    public DateTime? DataInicio{ get; set; }

    // O turno de quinta só faz sentido quando o torneio COMEÇA na quinta — foi o pedido do
    // Chakra (06/08/2026): quinta a domingo, e as duplas precisavam poder dizer que não
    // jogam na abertura. Num fim de semana comum a opção seria um turno que não existe.
    //
    // Fica junto do "já está ligado" pra que um torneio que teve a data mudada depois não
    // perca em silêncio um impedimento que alguém já marcou e pagou.
    public bool QuintaEhDiaDoTorneio =>
        DataInicio?.DayOfWeek == DayOfWeek.Thursday || PermiteImpedimentoQuintaNoite;

    public bool PermiteImpedimentos { get; set; }
    // Nasce DESLIGADO, ao contrário dos outros três: quinta não é dia de torneio na
    // maioria, e ligada por padrão ela ofereceria um turno que não existe em quase todo
    // fim de semana. Quem começa na quinta liga na criação.
    public bool PermiteImpedimentoQuintaNoite { get; set; }
    public bool PermiteImpedimentoSextaNoite { get; set; } = true;
    public bool PermiteImpedimentoSabadoManha { get; set; } = true;
    public bool PermiteImpedimentoSabadoTarde { get; set; } = true;
    // Valor que UMA PESSOA paga pra se inscrever — sempre por pessoa, nunca por dupla.
    // A inscrição de uma dupla cobra o dobro (ver ValorCobrado); a de um americano, uma vez.
    // É este valor que o jogador vê anunciado: a taxa do Padelizou sai daqui de dentro,
    // não é somada por cima.
    public decimal PrecoInscricao { get; set; }

    // Quanto UMA PESSOA paga da SEGUNDA categoria em diante, no mesmo torneio. Nulo = não há
    // desconto, e toda inscrição dela custa o preço cheio.
    //
    // É como o padel cobra de verdade: quem joga duas categorias paga menos na segunda,
    // porque a segunda não traz um atleta novo — traz mais jogos pro mesmo. Só faz sentido
    // com PermiteMultiplasCategorias ligado; desligado, ninguém entra duas vezes.
    //
    // ⚠️ O desconto é POR PESSOA, não por inscrição: numa dupla em que um repete e o outro
    // não, um lado paga cheio e o outro paga o desconto. Ver Services/PrecoDaInscricao.
    public decimal? PrecoSegundaInscricao { get; set; }

    // Quanto a mais custa CADA impedimento de horário marcado na inscrição. Zero = de graça.
    //
    // Impedimento não é capricho do sistema: cada um deles tira uma janela da grade e obriga
    // o organizador a montar os jogos em volta. Cobrar por isso é o jeito honesto de fazer
    // quem realmente precisa marcar pagar pela flexibilidade que tirou de todo mundo — e de
    // desestimular quem marca "por via das dúvidas".
    public decimal TaxaPorImpedimento { get; set; }

    // Quantas pessoas entram numa inscrição deste formato.
    [NotMapped]
    public int PessoasPorInscricao => Formato == "Americano" ? 1 : 2;

    // O que é efetivamente cobrado de quem se inscreve: o preço por pessoa vezes o número
    // de pessoas, mais a taxa de cada impedimento marcado.
    public decimal ValorCobrado(bool inscricaoDeDupla, int impedimentos = 0) =>
        PrecoInscricao * (inscricaoDeDupla ? 2 : 1)
        + TaxaPorImpedimento * Math.Max(impedimentos, 0);

    // Como o dinheiro da inscrição corre. Escolhido pelo organizador ao criar o torneio, e
    // é ele quem define a taxa — porque a escolha é dele, não do jogador. A forma que o
    // jogador escolhe no checkout não pode mexer na taxa: o split é fixado quando a cobrança
    // nasce, muito antes de alguém pagar.
    //
    // "OnlinePix"   — cobrança travada em Pix. Cai na hora, custo baixo → taxa menor.
    // "OnlineTodas" — Pix ou cartão, à escolha do jogador. Crédito custa caro e só cai em
    //                 32 dias → taxa maior. (Boleto era a terceira opção até 10/08/2026.)
    // "Externo"     — o Padelizou não toca no dinheiro, só organiza. Sem custo de gateway
    //                 nem risco → taxa menor de todas, cobrada do organizador depois.
    //
    // Os três nomes vivem em Services/FormaDePagamentoDoTorneio, que também responde se a
    // forma ainda pode ser TROCADA (dá, enquanto ninguém se inscreveu).
    public string FormaPagamento { get; set; } = Padelizou.Services.FormaDePagamentoDoTorneio.SoPix;

    [NotMapped]
    public bool SomentePix => FormaPagamento == Padelizou.Services.FormaDePagamentoDoTorneio.SoPix;

    // Fixo em "Descontada" desde 27/07/2026: o jogador paga exatamente o valor anunciado e a
    // taxa do Padelizou sai de dentro dele. Já foi uma escolha do organizador ("Somada" somava
    // a taxa por cima), mas obrigá-lo a decidir isso só atrapalhava quem queria anunciar um
    // preço redondo. A coluna continua porque o cálculo do rateio a consome.
    public string ModoComissao { get; set; } = "Descontada";

    // GESTÃO PADELIZOU (Felipe, 23/12/2026): o Padelizou opera o torneio inteiro — montagem,
    // cobrança, chaves, grade, marcadores e o dia de jogo — e o clube só cede quadra, bola e
    // premiação. O torneio continua na conta do CLUBE (a parte dele cai na carteira dele pelo
    // split; o dinheiro inteiro nunca passa pela conta do Padelizou, que estouraria o MEI), e
    // a taxa vira `TaxasExibicao.ComissaoPercentualGestao` em qualquer forma. Só o admin raiz
    // liga (AdminController.AlternarGestaoPadelizou). Ver Services/GestaoDoPadelizou.
    public bool GestaoPadelizou { get; set; }

    [NotMapped]
    public bool CobraPeloSite => Padelizou.Services.FormaDePagamentoDoTorneio.EhPeloSite(FormaPagamento);

    // Pagar é condição pra se inscrever, ou dá pra garantir a vaga e acertar depois?
    // true (padrão) mantém o comportamento que já existia: sem pagar, sem inscrição.
    public bool PagamentoObrigatorioNaInscricao { get; set; } = true;

    // Data limite pra quitar quando o pagamento não é obrigatório na hora. Nulo = sem prazo.
    public DateTime? PrazoPagamento { get; set; }

    // O organizador quer ser PERGUNTADO, no fechamento, sobre quem não pagou.
    //
    // ⚠️ O nome ficou da promessa antiga ("quem não pagar perde a vaga") e o sistema NUNCA a
    // cumpriu: até 10/08/2026 esta coluna existia só aqui e na tela de criação, sem uma linha
    // que a lesse. Agora ela dispara a PERGUNTA — quem remove é o organizador, no botão. Ver
    // Services/DecisaoSobreQuemNaoPagou. Padrão false: tirar alguém de um torneio é grave
    // demais pra ser comportamento implícito.
    public bool ExcluirSeNaoPagar { get; set; }

    // Quando a pergunta sobre quem não pagou já foi feita a este organizador. Nulo = ainda não.
    //
    // ⚠️ É o que garante UMA pergunta só: o varredor passa de hora em hora, e sem esta marca o
    // organizador levaria o mesmo aviso doze vezes no primeiro dia — mesma lição do
    // `Dupla.UltimoLembreteDePagamento`.
    public DateTime? PerguntaDeNaoPagosEm { get; set; }

    public string? LocalTorneio { get; set; }
    public string? ImagemCapa { get; set; }
    public int QuantidadeQuadras { get; set; }
    public string Status { get; set; } = "Inscrições Abertas";
    // "Padrao" (duplas fixas, grupos + mata-mata), "Americano" (inscrição individual,
    // parceiro troca a cada rodada) ou "AmericanoDuplas" (duplas fixas, todos contra todos,
    // vence quem somar mais games).
    public string Formato { get; set; } = "Padrao";
    public bool FormatoUnico { get; set; }
    public int SetsFaseGrupos { get; set; }
    public int GamesFaseGrupos { get; set; }
    public int SetsFaseMataMata { get; set; }
    public int GamesFaseMataMata { get; set; }
    public int SetsFaseFinal { get; set; }
    public int GamesFaseFinal { get; set; }

    // A FINAL SOZINHA, quando ela não joga a mesma regra das semifinais (Felipe, 12/09/2026).
    //
    // 🗣️ *"aqui a final tem q ser separada da semi ou tem algum modo que a final é separada?"* —
    // não tinha. As três colunas `...FaseFinal` acima regem SEMIFINAL E FINAL juntas, e é isso
    // que continua valendo por padrão: quem escreve "as semis e a final são mais longas" está
    // descrevendo as duas. Estas três são o DESVIO, pra decisão em 3 sets ou com super
    // tie-break enquanto as semis seguem curtas.
    //
    // ⚠️ QUEM É O INTERRUPTOR É O `GamesSoDaFinal`: zero = "não configurado", e aí a final
    // segue as semis — a mesma leitura que o `FormatoDaPartida.Valido` já faz das colunas
    // antigas, e o que está gravado em todo torneio que existia antes disto (a migration não
    // faz backfill nenhum, e é de propósito). Sets e tie-break daqui só são lidos quando ele é
    // positivo, senão uma linha meio configurada de uma edição anterior mudaria a final de um
    // torneio que voltou pro modo simples.
    //
    // ⚠️ E NÃO EXISTE UM `bool FinalSeparada` de propósito: um interruptor separado poderia
    // discordar do número gravado (ligado com zero games), e aí passariam a existir duas
    // verdades sobre o mesmo jogo. A caixa da tela é derivada daqui, não persistida.
    public int SetsSoDaFinal { get; set; }
    public int GamesSoDaFinal { get; set; }
    public int PontosTieBreakSoDaFinal { get; set; }

    // COMO os games da partida são contados (Felipe, 08/08/2026). Os números acima dizem
    // QUANTOS; este diz o que esse número significa:
    //
    //   "Ate"  — o de sempre: quem chegar primeiro em X vence. 9 games = "até 9".
    //   "Soma" — jogam-se X games no TOTAL e pronto: numa soma de 7 o placar fecha em 7
    //            (4x3, 5x2, 7x0...), e vence quem tiver mais. É como roda a maioria dos
    //            rodízios, onde a rodada tem tamanho fixo pra grade não escorregar.
    //
    // Nasce "Ate" de propósito: é o que TODO torneio existente sempre fez, e a migração
    // grava esse valor nas linhas antigas. Ver Services/FormatoDaPartida, que é quem
    // traduz isto em teto de placar e em "já dá pra encerrar?".
    public string ContagemDeGames { get; set; } = Padelizou.Services.ContagemDeGamesDoTorneio.Ate;

    // ATÉ QUANTOS PONTOS VAI O TIE-BREAK, por fase (Felipe, 12/09/2026).
    //
    // 🗣️ *"no placar ao vivo, ao ficar 8x8, deveria aparecer uma contagem de tie break, que pode
    // ir até 7 ou até 10, depende do torneio"*. Zero = DESLIGADO, e é o que a migration grava em
    // todo torneio que já existe: o 8x8 segue se resolvendo no 9º game marcado na mão, sem que
    // nada mude pra quem está em quadra hoje.
    //
    // É POR FASE, como Sets e Games já são (e ao contrário do `ContagemDeGames`, que é do
    // torneio inteiro): o super tie-break de 10 pontos é justamente o que costuma aparecer só na
    // decisão. Quem traduz fase → número é o `FormatoDaPartida`, como sempre.
    //
    // ⚠️ SÓ VALE EM FASE DE NÚMERO ÍMPAR DE GAMES. Num jogo até 6 o 5x5 continua indo pro 7º
    // game (o "vencer por dois" que já está em quadra), então um 10 gravado aqui fica INERTE —
    // e as telas avisam. Ver Services/TieBreakDoJogo.PodeAcontecer.
    // TIE-BREAK NO EMPATE DA PENÚLTIMA (25/11/2026) — 🗣️ organizador do Treta: "um set até 6.
    // Tie em 5:5". Ligado, o limite PAR deixa de estender: no até 6 o 5x5 abre o tie-break e
    // fecha 6x5 — o mesmo do até 9, que fecha 9x8. Desligado (todo torneio que já existia) é a
    // regra de sempre: 5x5 vai pro 7º game, 6x6 abre o tie-break e fecha 7x6. Quem lê é
    // FormatoDaPartida (o `Formato` carrega) e a Mesa offline (config `tieNaPenultima`).
    public bool TieBreakNaPenultima { get; set; }

    public int PontosTieBreakGrupos { get; set; }
    public int PontosTieBreakMataMata { get; set; }
    public int PontosTieBreakFinal { get; set; }
    // O clube PRINCIPAL do torneio — o que o organizador escolheu na criação, o que aparece no
    // cartaz e o que responde por toda quadra que não disse outro (ver `Quadra.ClubeId`).
    // Continua obrigatório e continua sendo um só: torneio de duas sedes tem uma sede-sede.
    public int ClubeId { get; set; }
    // Propriedade de navegação: só tem valor em consulta que fez Include. `null!` é o combinado
    // do EF pra isso — quem usa sem Include recebe nulo, e é assim mesmo.
    public Clube Clube { get; set; } = null!;
    public int TempoPrevistoPartidaMinutos { get; set; } = 50; // Padrão de 50 minutos

    // A DURAÇÃO POR FASE (19/11/2026). 🗣️ Rafael (Wallau): *"coloquei finais de 2 sets de 6 [...]
    // não consigo mudar o horário só das finais"*; Felipe: *"por fases [...] e ter a opção de
    // deixar todos iguais"*. O campo acima vira a duração dos GRUPOS (e o tamanho da vaga da
    // grade); estes três são o desvio de cada fase eliminatória.
    //
    // ⚠️ ZERO = "IGUAL AOS GRUPOS", e é o que todo torneio anterior tem (sem backfill). Mesma
    // leitura do `GamesSoDaFinal`: não existe bool "todas iguais" — a caixa da tela é derivada
    // daqui. Quem lê é sempre Services/DuracaoDaPartida, nunca a coluna crua.
    public int TempoMataMataMinutos { get; set; }   // Primeira rodada, oitavas e quartas
    public int TempoSemifinalMinutos { get; set; }
    public int TempoFinalMinutos { get; set; }

    // QUANTO TEMPO PRA ATRAVESSAR A CIDADE (21/08/2026), no torneio de mais de um clube.
    //
    // Um jogador pode disputar duas categorias, e num torneio de duas sedes essas categorias
    // podem estar em clubes diferentes. Sem esta folga, a grade marcaria o jogo dele no clube B
    // pra logo depois do jogo dele no clube A: no papel cabe, na vida não.
    //
    // ⚠️ É folga MOLE, e isso é decisão do Felipe: a prioridade declarada do torneio é
    // "nenhuma quadra fica sem jogo até o final". Quando respeitar a folga significaria deixar
    // uma quadra vaga, a grade marca assim mesmo e o organizador acerta na mão — ver
    // Services/GradeDeJogos.Encaixar. Vale só entre CLUBES: dois jogos seguidos no mesmo clube
    // continuam separados apenas pela duração da partida, como sempre.
    //
    // 30 minutos porque é o que separa dois clubes da mesma cidade; quem tem sede longe
    // aumenta na tela. Zero desliga a regra. A migration precisa escrever `defaultValue: 30`
    // à mão — coluna int nova nasce 0 no banco, e o padrão em C# só vale pra objeto novo.
    public int MinutosParaTrocarDeClube { get; set; } = 30;

    // ---- "QUE A DUPLA JOGUE APENAS UM LÁ" (08/09/2026) ----
    //
    // 🗣️ Felipe: "o Er também me falou, que eles não querem q a dupla jogue os 2 jogos la, que
    // jogue apenas um, para que ele possa jogar no clube dele também".
    //
    // ⚠️ REGRA MOLE, do mesmo tipo de `MinutosParaTrocarDeClube` e pelo mesmo motivo: a
    // prioridade declarada do torneio é "nenhuma quadra fica sem jogo até o final", e no local
    // ALUGADO POR HORA ela vale ainda mais — a hora vazia já foi paga. Então a grade PREFERE
    // não repetir a dupla no externo, mas cede quando não há outro jogo pra pôr na vaga.
    //
    // FALSE = como sempre foi. Quem aplica é Services/GradeDeJogos.Encaixar, via
    // Services/SedesDoTorneio.
    public bool EvitarDoisJogosNaSedeExtra { get; set; }

    // Torneio SEM QUADRA MARCADA: os jogos têm hora, mas vão pra quadra conforme ela vaga,
    // chamados pela Mesa de Controle. É como roda a maioria dos internos de clube.
    //
    // ⚠️ O NOME DA COLUNA ENVELHECEU, e é de propósito que ele não foi trocado: renomear coluna
    // usada por seis telas e por três controllers custaria migration e risco por estética. O que
    // ela quer dizer hoje está aqui e em Services/OrdemDeLiberacao.
    //
    // ⚠️ ATÉ 09/09/2026 ELA TIRAVA A HORA TAMBÉM, e o motivo escrito era "ninguém prevê quanto
    // dura um jogo de 4 games com desempate; uma grade que atrasa 40 min cedo passa o dia
    // mentindo". O Felipe corrigiu o ALVO dessa preocupação, olhando o torneio do Er de 63
    // duplas: *"mesmo que seja por ordem, tem q ter o horário dos jogos; o que realmente muda é
    // a quadra — o horário é pré-definido, para as pessoas se organizarem"*.
    //
    // Ou seja: o que atrasa e não se cumpre é QUAL quadra vaga primeiro. A HORA sai da mesma
    // conta de sempre e responde a pergunta que o jogador de fato faz — "chego às 8h ou às
    // 15h?". Escondê-la não tornava o dia mais previsível; deixava 63 duplas sem saber quando
    // aparecer.
    //
    // Ligado, o sorteio calcula a grade igual e apaga só a QUADRA (`Partida.NomeQuadra` nulo).
    // Os avisos que dependem de relógio continuam de fora — a Mesa é que chama.
    public bool SemHorarioPrevisto { get; set; }

    // Quem pode marcar o placar e iniciar jogo neste torneio — escolha do organizador,
    // editável a qualquer momento (inclusive no meio do torneio: abrir pros jogadores
    // quando a mesa aperta é justamente o caso de uso). Valores e régua em
    // Services/QuemMarcaOPlacar. O padrão é o comportamento de sempre: só a organização.
    // W.O., reabrir e trocar quadra NUNCA abrem por aqui, em nenhum modo.
    public string QuemMarcaPlacar { get; set; } = Padelizou.Services.QuemMarcaOPlacar.Organizacao;

    // Janela de jogos. DataInicio guarda só a data — sem a hora de abertura a grade
    // começava à meia-noite.
    //
    // São DUAS aberturas porque o torneio de fim de semana tem duas: sexta começa à noite
    // (todo mundo trabalha de dia) e sábado/domingo começam cedo. Uma hora só obrigaria a
    // escolher entre marcar jogo às 8h de uma sexta útil ou desperdiçar a manhã de sábado.
    public TimeSpan HoraInicioDoDia { get; set; } = new(18, 0, 0);
    public TimeSpan HoraInicioDiasSeguintes { get; set; } = new(8, 0, 0);

    // Hora limite pra um jogo COMEÇAR — não pra terminar. O jogo das 23h50 varando a
    // madrugada é o normal do torneio, e ninguém quer somar 23h50 + 50 min pra preencher
    // um campo.
    public TimeSpan HoraFimDoDia { get; set; } = new(23, 50, 0);

    // HORÁRIO PRÓPRIO POR DIA (11/11/2026). 🗣️ Felipe: *"tem que permitir separar por dia, que
    // horas começa e que horas termina"*. Texto "yyyy-MM-dd=HH:mm-HH:mm;..." (abre e último jogo
    // começa até). Nulo, ou dia ausente, = os três campos acima. Quem lê é Services/HorarioDoDia
    // — e o motor inteiro pergunta só a ele.
    //
    // ⚠️ TEXTO NO PRÓPRIO TORNEIO, e não tabela filha: a grade lê o torneio em dezenas de lugares,
    // e uma tabela exigiria um `Include` em cada um — o `Include` esquecido seria o dia que o
    // sorteio ignora calado. Assim a faixa vem junto com o torneio, sempre.
    [StringLength(1000)]
    public string? HorariosPorDia { get; set; }

    // Americano: se der empate em games na liderança, jogam uma partida final pra decidir.
    // No individual, os empatados escolhem um parceiro cada e sai um jogo só (montado pelo
    // organizador); no Americano de Duplas as duas duplas empatadas jogam entre si, e o robô
    // cria o jogo sozinho. Fica desligado por padrão — tem torneio que resolve empate no
    // critério, sem quadra extra.
    public bool DesempateAmericano { get; set; }

    // Este Americano vale ponto no Ranking Americano? Nasce DESLIGADO e é contratado pelo
    // organizador na criação: R$ 5 por pessoa inscrita (ver Services/PontosDoAmericano).
    //
    // O Americano NÃO pontua no ranking oficial em hipótese nenhuma — isso é formato, não
    // escolha (ver EstatisticasService.ContaNoRanking). O que se contrata aqui é a entrada no
    // ranking PRÓPRIO dele, que é outra tabela e outra tela.
    //
    // Por que pago: ponto de graça é ponto que se fabrica. Quatro amigos, placares inventados,
    // ranking novo toda semana. O preço por pessoa faz a conta não fechar pra quem quer
    // fabricar e não pesar pra quem faz o rodízio de verdade.
    public bool PontuaNoRankingAmericano { get; set; }

    // ---- Aprovação do torneio (decisão do Felipe, 07/08/2026) ----
    // Quando o admin liberou este torneio pra APARECER. Nulo = criado e ainda esperando.
    //
    // ⚠️ Esperar aprovação NÃO trava nada pro organizador: ele monta o torneio, abre a página,
    // recebe inscrição e compartilha o link no mesmo minuto em que criou. O que não acontece
    // antes do OK é a VITRINE — listagem pública, Home e o aviso pra base inteira. Segurar a
    // criação faria ele esperar com a quadra reservada; segurar a vitrine não custa nada a ele
    // e é exatamente o que impede alguém de lotar o sistema de torneio inventado.
    //
    // ⚠️ O aviso "novo torneio aberto" saiu da criação e passou pra cá. Avisar na criação
    // entregaria à base justamente o torneio que ainda não foi olhado por ninguém.
    public DateTime? AprovadoEm { get; set; }

    public int? AprovadoPorId { get; set; }

    // Quando o "Novo torneio aberto" foi disparado pra base. Nulo = ainda não saiu.
    //
    // ⚠️ Nasceu em 18/08/2026 porque o aviso passou a ter DOIS gatilhos: a aprovação do admin e
    // a PUBLICAÇÃO de um torneio que estava oculto (ver Services/AvisoDeTorneioNovo). Com um
    // gatilho só, "já avisei?" era a mesma pergunta que "já aprovei?"; com dois, esconder e
    // publicar de novo mandaria o anúncio à base inteira a cada volta. É a mesma lição do
    // `AvisoDeMvpEnviadoEm` e do `PerguntaDeNaoPagosEm`: prazo se lê do relógio, mas ENVIO se
    // carimba.
    //
    // ⚠️ A migração carimba os torneios JÁ APROVADOS E VISÍVEIS com a data de aprovação deles:
    // pra esses o aviso já saiu de verdade, e deixá-los nulos faria a primeira publicação de
    // cada um reanunciar torneio velho pra todo mundo. Os aprovados e OCULTOS ficam nulos de
    // propósito — são justamente os que ainda esperam o anúncio.
    public DateTime? AvisoDeTorneioNovoEm { get; set; }

    // Quando a rajada "as chaves saíram" foi disparada pros jogadores. Nulo = nunca saiu.
    //
    // ⚠️ NASCEU EM 10/09/2026 COM O "RECOLHER AS CHAVES" (Felipe: "permita recolocar o torneio em
    // fase fechada"). Com a aprovação sendo de mão única, "já avisei?" era a mesma pergunta que
    // "já aprovei?" — o Status respondia as duas. Podendo voltar pra aprovação, elas se separam:
    // sem carimbo, cada ciclo recolher→aprovar mandaria um push novo pra base inteira do torneio.
    // É a MESMA lição do `AvisoDeTorneioNovoEm`, que existe pelo mesmo motivo no anúncio à base.
    //
    // ⚠️ NÃO dá pra derivar isso do `AvisoDoJogador` (a caixa de entrada), e foi conferido antes
    // de virar coluna: ele é gravado dentro de um `try/catch` que engole a falha, a entrega é por
    // fila (tem atraso), a URL `/Torneios/Jogos/{id}` é compartilhada por 4 avisos diferentes e o
    // título depende do NOME do torneio, que pode ser trocado. Um default que errasse pro lado
    // "marcada" mandaria justamente a segunda rajada que isto existe pra evitar.
    //
    // ⚠️ O `RecolherChaves` NÃO limpa este campo, de propósito — é exatamente o que ele lembra.
    //
    // ⚠️ A migração carimba os torneios que JÁ PASSARAM da aprovação (qualquer status fora de
    // "Inscrições Abertas", "Chaves em Sorteio" e "Chaves em Aprovação"): pra esses a rajada saiu
    // de verdade, e deixá-los nulos faria o primeiro recolher→aprovar de cada um reavisar todo
    // mundo. Mesma decisão, e mesmo motivo, da migração do `AvisoDeTorneioNovoEm`.
    public DateTime? ChavesAvisadasEm { get; set; }

    // Quando o acerto dos R$ 5 por pessoa foi confirmado. Nulo = contratado mas ainda não pago.
    //
    // ⚠️ O ponto só entra no ranking depois disto. Contratar é intenção; o que vale é o
    // dinheiro ter entrado — senão bastaria marcar a caixinha pra pontuar de graça, que é
    // exatamente o buraco que o preço existe pra fechar.
    //
    // Confirmação MANUAL pelo extrato, no painel admin — mesmo caminho da taxa do "por fora" e
    // do acerto com o Ranking RS. Aqui não passa gateway: é acerto direto com o organizador.
    public DateTime? RankingAmericanoPagoEm { get; set; }

    // Até quando o organizador tem a quadra. Opcional: sem isso o sistema ainda diz quando
    // o torneio termina, só não tem contra o que comparar pra avisar que não cabe.
    public DateTime? DataFim { get; set; }

    // Quando o primeiro jogo entra na quadra.
    [NotMapped]
    // A abertura DESTE dia, que pode ter faixa própria (Services/HorarioDoDia).
    public DateTime AberturaDaGrade
    {
        get
        {
            var primeiroDia = (DataInicio ?? DateTime.Today).Date;
            return primeiroDia.Add(Padelizou.Services.HorarioDoDia.Do(this).Abre(primeiroDia));
        }
    }
    public int TamanhoGrupo { get; set; } = 3;

    // ⚠️ NINGUÉM LÊ ISTO DESDE 11/09/2026 — quem manda em quantos passam de cada grupo é
    // `Categoria.ClassificadosPorGrupo`, pela régua única `ClassificacaoDeGrupos.VagasPorGrupo`.
    // A coluna fica porque dropar pede migration, e a `DuplicacaoDeTorneio` ainda a copia.
    //
    // 🕳️ Era a tela `/Torneios/Classificacao` que lia daqui, e ela discordava do chaveamento:
    // este campo nasce 2 e NENHUMA tela o edita, então numa categoria de TIMES com 4 passando a
    // tela pintava 2 linhas de verde. Se um dia isto virar o PADRÃO do torneio, o lugar é dentro
    // da régua — e atenção: mudar lá muda a CHAVE de todo torneio cuja coluna não seja 2.
    public int ClassificadosPorGrupo { get; set; } = 2;

    // OBSOLETO — mantido só para não dropar a coluna em produção (evita janela de erro
    // com o app antigo rodando). A regra agora é controlada por RestricaoCategoria.
    public bool BloquearCategoriaInferior { get; set; }

    // DORMENTE desde 06/08/2026 — decisão do Felipe: quem nivela é o Ranking RS
    // (ValidarPeloRankingRs, logo abaixo), que enxerga o estado inteiro em vez de só quem já
    // jogou aqui. A opção saiu das telas de criar/editar torneio e a migração
    // 20260806190821_TravaDeCategoriaSoPeloRankingRs zerou as linhas existentes em "Livre".
    //
    // O motor NÃO foi apagado: DuplasController.MotivoBloqueioCategoriaAsync e os testes que o
    // cobrem continuam de pé, e nada aqui deixou de funcionar — só ninguém mais liga. Voltar a
    // oferecer é devolver o <select> nas duas views. Ver RANKING.md.
    //
    // Valores: "Livre" (sem restrição) | "SaiuChave" (Quartas+) | "Semifinal" | "Final".
    public string RestricaoCategoria { get; set; } = "Livre";

    // Valida as inscrições contra o Ranking RS (mundodoatleta.com.br)? Nasce DESLIGADO e é
    // escolha do organizador, torneio a torneio — o ranking é do Rio Grande do Sul, e um
    // torneio de outro estado não tem por que ser julgado por ele.
    //
    // Diferente do RestricaoCategoria acima, que olha só o histórico DENTRO do Padelizou:
    // aqui a pergunta vai pra fora, e a resposta chega por nome. As duas regras convivem —
    // quem passa numa ainda pode ser barrado pela outra.
    public bool ValidarPeloRankingRs { get; set; }

    // Vagas máximas somando TODAS as categorias do torneio. Null = sem limite.
    // Quem se inscrever depois de atingido vai pra lista de espera (Dupla/InscricaoAmericana.EmListaDeEspera).
    public int? LimiteDuplasTotal { get; set; }

    // Torneio restrito: só quem tiver a ChaveAcesso consegue se inscrever (Dupla ou
    // InscricaoAmericana). Chave gerada automaticamente na criação quando Restrito = true.
    public bool Restrito { get; set; }

    // FORA DO RANKING (25/11/2026) — 🗣️ organizador do Treta: os jogos "não" contam.
    // Torneio-festa: aberto pra quem quiser (não é o `Restrito`, que pede chave), mas sem ponto,
    // título de ranking nem Padelímetro. Perfil e histórico continuam mostrando — aconteceu.
    // Quem lê é EstatisticasService.ContaNoRanking, em todas as suas escritas.
    public bool ForaDoRanking { get; set; }
    public string? ChaveAcesso { get; set; }

    // ---- TORNEIO DE UM TIME SÓ (Felipe, 16/09/2026) ----
    //
    // 🗣️ *"permitir criar o torneio restrito para um time, apenas quem estiver em um determinado
    // time, poderia jogar"*. Nulo = como sempre foi, qualquer um se inscreve.
    //
    // Ligado, quem se inscreve precisa JÁ TER perfil aqui com esta camisa (`Jogador.TimeId`) —
    // e isso vale pros DOIS da dupla. CPF que o sistema não conhece é barrado por consequência:
    // jogador que nasce na inscrição nasce sem time, e não há como ele estar num. Quem escreve
    // a régua e a frase da recusa é Services/TimeExclusivoDoTorneio, um lugar só.
    //
    // ⚠️ NÃO se confunde com `Restrito`, e os dois podem estar ligados juntos: aquele pede uma
    // CHAVE (quem tem o papelzinho entra, seja quem for); este pede a CAMISA (nenhuma chave
    // abre pra quem não é do time).
    //
    // ⚠️ A trava vale só na PORTA (decisão do Felipe): quem sai do time depois de inscrito
    // fica. Tirar alguém que já pagou é grave demais pra acontecer sozinho — é a mesma leitura
    // do `ExcluirSeNaoPagar`, que só PERGUNTA.
    //
    // ⚠️ E ele é EVENTO FECHADO pro ranking, igual ao `Restrito` — ver
    // EstatisticasService.ContaNoRanking. Um interno de time mede quem está no time, não padel
    // jogado contra o mundo.
    public int? TimeExclusivoId { get; set; }
    public Time? TimeExclusivo { get; set; }

    // O torneio ainda NÃO FOI DIVULGADO: só quem cuida dele (e quem já está inscrito) enxerga
    // qualquer coisa. Ele some da listagem, da Home, das páginas de cidade e do Google — e a
    // página dele responde 404 pra qualquer outra pessoa, mesmo com o link na mão.
    //
    // É o estado de quem monta o torneio dias antes do anúncio (Felipe, 18/08/2026: "ainda
    // vamos divulgar, e só aí permitir que o pessoal veja"). Publicar é um botão.
    //
    // ⚠️ MUDOU DE SIGNIFICADO em 18/08/2026: antes era só "some da listagem", e o link direto
    // abria normalmente. Quem decide quem entra é Services/VisibilidadeDoTorneio — é lá que
    // está escrito o porquê de cada escape, inclusive o do inscrito.
    //
    // ⚠️ NÃO se confunde com `Restrito`: aquele tranca a INSCRIÇÃO (exige chave) num torneio
    // que todo mundo vê; este esconde o TORNEIO INTEIRO. Eram amarrados um ao outro até
    // 18/08/2026 (só dava pra ocultar o restrito), o que deixava sem resposta justamente o
    // caso comum — o torneio aberto que ainda não foi anunciado.
    public bool Oculto { get; set; }

    // O mesmo jogador pode entrar em mais de uma categoria deste torneio?
    // Default true = comportamento que sempre existiu (não havia trava nenhuma).
    // Desligar é útil pra evitar choque de horário: o jogador fica preso a uma categoria só.
    public bool PermiteMultiplasCategorias { get; set; } = true;

    // ---- A condição do "por fora" (5%) ----
    // No Externo o dinheiro não passa pelo sistema, então a taxa depende de o organizador
    // pagar — e a moeda de troca é a chave: sortear grupos/rodadas só depois de quitar (ou
    // de o Padelizou registrar uma negociação). Regras em Services/TaxaDoTorneioExterno.
    public DateTime? TaxaExternoPagaEm { get; set; }
    public DateTime? TaxaExternoNegociadaEm { get; set; }

    // Registro de COMO foi negociado ("isento — primeiro torneio", "acertado em 3x"...),
    // preenchido pelo admin que registrou. É o que evita a pergunta "quem liberou isso?".
    public string? TaxaExternoNegociadaObs { get; set; }

    // Quando o ORGANIZADOR pegou fiado: sorteou as chaves com a taxa em aberto, prometendo
    // pagar depois. Nulo = nunca adiou.
    //
    // ⚠️ COLUNA PRÓPRIA, e não mais um uso do TaxaExternoNegociadaEm — as duas liberam a chave
    // e querem dizer coisas opostas. Negociada é o PADELIZOU abrindo mão da cobrança (só o
    // raiz assina, ver RegistrarNegociacaoTaxa); adiada é o ORGANIZADOR devendo. Numa coluna
    // só, "eu perdoei" e "ele me deve" viram a mesma linha, e a lista de cobrança do
    // /Admin/Financeiro deixa de saber de quem cobrar.
    //
    // ⚠️ Quem QUITA continua sendo o TaxaExternoPagaEm. Esta data não some quando a taxa é
    // paga: ela é o "desde quando" da dívida, e serve pra saber quanto tempo o fiado durou.
    public DateTime? TaxaExternoAdiadaEm { get; set; }

    // ---- Como o inscrito paga quando é "por fora" ----
    // A chave Pix do ORGANIZADOR, pra quem se inscreve pagar direto. O Padelizou não toca
    // nesse dinheiro nem confere se entrou: aqui a chave é só um recado, exibido junto com o
    // valor. Sem ela, "combinado com o organizador" deixava o jogador sem saber pra onde
    // mandar — e o organizador respondendo a mesma pergunta no WhatsApp trinta vezes.
    //
    // Guardada como texto porque chave Pix é qualquer coisa: CPF, celular, e-mail ou
    // aleatória. Validar formato aqui só criaria recusa em chave válida que o sistema não
    // reconhece.
    public string? ChavePixOrganizador { get; set; }

    // Recado livre do organizador pra quem se inscreve ("levem bola", "estacionamento pelos
    // fundos", "confirma no grupo do zap"). Aparece na tela de inscrição e no comprovante.
    public string? RecadoAosInscritos { get; set; }

    // ---- Camiseta de brinde (04/11/2026) ----
    // 🗣️ Mila (ER Padel): *"esqueci que esse vai ter camiseta — como altero ali?"*. O organizador
    // liga o brinde, diz quais tamanhos tem e até quando aceita; cada inscrito escolhe o dele
    // (opcional) em `CamisetaDoAtleta`. As regras moram em Services/CamisetaDeBrinde.
    public bool OfereceCamiseta { get; set; }

    // Os códigos oferecidos, em CSV na ordem da tabela ("P,M,G,BLM"). Nulo com o brinde
    // desligado. Texto, e não tabela: é uma lista curta e fechada (CamisetaDeBrinde.Tamanhos),
    // e uma tabela de 12 linhas por torneio só pra isso seria cerimônia.
    [StringLength(80)]
    public string? TamanhosDeCamiseta { get; set; }

    // Último DIA em que o inscrito escolhe ou troca (vale o dia inteiro). Nulo = sem prazo.
    // 🗣️ Felipe: *"tem uma data limite às vezes para receber a camisa de brinde"*.
    public DateTime? CamisetaEscolhaAte { get; set; }

    // Convite do grupo do torneio no WhatsApp ("https://chat.whatsapp.com/..."). Nulo = este
    // torneio não tem grupo, e aí não há botão nenhum.
    //
    // ⚠️ Ao contrário do recado acima, que é público, este campo NÃO sai pra qualquer um que
    // abra a página: convite de grupo é chave de porta, e só quem está inscrito (ou organiza)
    // recebe o link. Quem responde "esta pessoa pode ver?" é
    // Services/GrupoDoTorneioNoWhatsApp — nenhuma tela lê esta propriedade direto num href.
    public string? LinkGrupoWhatsApp { get; set; }

    // Onde as fotos do torneio foram parar: álbum do Google Fotos, pasta do Drive, perfil do
    // Instagram do fotógrafo. Nulo = ninguém publicou (ainda), e aí não há botão nenhum.
    //
    // Guarda o ENDEREÇO, não a imagem — o Padelizou não hospeda foto de torneio, e isso é
    // decisão, não pendência. Ver Services/FotosDoTorneio.
    //
    // ⚠️ Ao contrário do link do grupo acima, este é PÚBLICO: álbum de torneio é divulgação, e
    // quem não jogou ver as fotos é o ponto. Mas ele vira `href` na nossa página, então quem
    // decide se o endereço serve continua sendo o serviço, nunca a view.
    public string? LinkDasFotos { get; set; }

    // O @ DO INSTAGRAM DE QUEM ORGANIZA (14/09/2026) — a assinatura da arte do jogo pro story.
    //
    // Nulo = a arte sai sem essa linha, e não com um "@" solto. Guarda o @ SEM o arroba na
    // frente, normalizado por `Services/ArrobaDoInstagram` — que também é quem recusa o que não
    // é @ de verdade, porque este valor é IMPRESSO numa imagem que vai pro Instagram.
    //
    // ⚠️ É do TORNEIO, e não do clube nem do organizador: o mesmo clube sedia etapa de circuito
    // que divulga no @ do circuito e torneio interno que divulga no @ do clube. Guardar no
    // Clube faria a etapa herdar o @ errado; guardar no Jogador poria o @ PESSOAL de quem
    // organiza onde o print tem o do evento. (Viaja na duplicação — ver DuplicacaoDeTorneio.)
    [StringLength(40)]
    public string? InstagramDoOrganizador { get; set; }

    // ---- O que o inscrito quer saber e ninguém respondia ----
    // Duas datas PREVISTAS, não automáticas: quando as inscrições devem fechar e quando o
    // chaveamento deve sair. O sistema não age por elas (quem encerra e quem sorteia continua
    // sendo o organizador, no botão) — são promessa publicada, pra parar a pergunta "quando
    // sai a chave?" e pra o próprio organizador se cobrar do prazo que deu.
    public DateTime? PrevisaoEncerramentoInscricoes { get; set; }
    public DateTime? PrevisaoChaveamento { get; set; }

    // Usar a lista de chamada no dia? Nem todo torneio quer: num interno de 8 duplas o
    // organizador conhece todo mundo de vista, e a tela vira mais um botão pra ignorar.
    //
    // Nasce DESLIGADO: é o caso comum, e ligado por padrão o organizador ganhava uma tela que
    // não pediu — pior, uma tela que os inscritos veem e cobram. Quem já tinha torneio no ar
    // não perde nada: a migração CheckInOpcional gravou `true` em todos eles. Desligado, o
    // botão some e a rota recusa junto — sem isso o link antigo (ou o histórico do navegador)
    // continuaria abrindo uma tela que o organizador decidiu não usar.
    public bool UsaCheckIn { get; set; }

    // Este torneio elege um MVP? Quem jogou vota no melhor entre os campeões, na semana
    // seguinte ao fim (ver Services/MvpDoTorneio).
    //
    // ⚠️ NASCE LIGADO — ao contrário do UsaCheckIn logo acima, e a diferença é o que cada um
    // custa a quem não quer. O check-in ligado dá ao organizador uma TELA a mais pra operar no
    // dia, e os inscritos cobram por ela; a votação do MVP não pede nada dele: ela abre sozinha
    // depois que o torneio acabou, e quem trabalha são os jogadores. O interruptor existe pro
    // organizador que não quer a disputa (interno de confraternização, torneio de escolinha),
    // não porque a maioria fosse querer desligar.
    //
    // ⚠️ Ligado por padrão também no que JÁ EXISTE: a migração grava `true` nas linhas antigas
    // (ver a nota do defaultValue lá). Sem isso, todo torneio de produção nasceria com a
    // votação desligada e o recurso estrearia invisível — o mesmo cuidado que a migração
    // `CheckInOpcional` teve, só que no sentido contrário.
    public bool UsaVotacaoDeMvp { get; set; } = true;

    // ONDE O PALPITÔMETRO VALE neste torneio (Felipe, 14/09/2026). Quatro valores, em
    // Services/AlcanceDoPalpitometro: "Nenhuma", "Todas", "Masculina", "Feminina".
    //
    // 🗣️ *"coloque la para o organizador decidir se vai habilitar o palpitometro ou nao, se vai
    // ser apenas da masculina/feminina ou em ambos"*.
    //
    // ⚠️ NASCE EM `Todas` — 🗣️ *"deixe nascendo como permitido e nas tanto feminino como
    // masculino"* —, que é exatamente o que o sistema sempre fez. O interruptor existe pro
    // organizador que não quer a brincadeira, ou que só a quer de um lado do torneio.
    //
    // ⚠️ UMA COLUNA, E NÃO UM `bool` MAIS UM ALCANCE: as duas perguntas do pedido cabem num
    // valor só, e dois campos separados poderiam discordar (desligado com "Feminina" ao lado).
    // Mesma decisão, e mesmo motivo, do `GamesSoDaFinal` logo acima.
    //
    // ⚠️ Ligado também no que JÁ EXISTE: a migration grava "Todas" nas linhas antigas. O EF
    // escreveria string vazia (ele olha o tipo, não o inicializador) — ver a nota lá.
    public string PalpitometroEm { get; set; } = Padelizou.Services.AlcanceDoPalpitometro.Todas;

    // "OCULTAR QUEM VOTOU" (21/11/2026). 🗣️ Felipe: *"para a organização do torneio, criar a opção de
    // ocultar o nome de quem votou no palpitômetro"*. Ligada, o "ver quem votou" de cada jogo some
    // pra quem não organiza — e o servidor recusa a lista (PartidasController.VerVotos). O
    // organizador continua vendo; a aba Palpiteiros, a barra e o total de votos não mudam (decisões
    // dele). Nasce desligada: é o comportamento de todo torneio até hoje.
    public bool OcultarQuemPalpitou { get; set; }

    // Quando o "vote no MVP" foi disparado pra quem jogou. Nulo = ainda não saiu.
    //
    // ⚠️ É esta coluna — e não o relógio — que garante UM aviso só. O varredor passa a cada
    // poucos minutos, e sem a marca cada passada mandaria o mesmo push pras 90 a 220 pessoas de
    // um torneio grande. É a mesma lição do `PerguntaDeNaoPagosEm` e do
    // `Dupla.UltimoLembreteDePagamento`: prazo se lê do relógio, mas ENVIO se carimba.
    //
    // ⚠️ Ela é gravada mesmo quando não há ninguém pra avisar (torneio sem campeão, sem
    // eleitor), senão a varredura voltaria àquele torneio pra sempre só pra descobrir de novo
    // que não há o que mandar.
    public DateTime? AvisoDeMvpEnviadoEm { get; set; }

    // Quando saiu o LEMBRETE de "ainda falta o seu voto no MVP" (13/10/2026). Nulo = não saiu.
    // 🗣️ Felipe: *"temos que relembrar também quem ainda não votou, por que é apenas permitido 24h
    // após o último jogo"*. Mesma lição do `AvisoDeMvpEnviadoEm`: o prazo se lê do relógio, mas o
    // ENVIO se marca na coluna — sem ela, cada passada do varredor repetiria o lembrete.
    public DateTime? LembreteDeMvpEnviadoEm { get; set; }

    // ---- Cancelamento (Services/CancelamentoDoTorneio) ----
    // O torneio não vai acontecer. Vive no Status ("Cancelado"), e estes dois campos guardam
    // o PORQUÊ e o QUANDO — sem eles o organizador cancela hoje e daqui a duas semanas não
    // lembra se aquele torneio caiu por chuva ou por falta de gente, e o inscrito que abre a
    // página vê um "Cancelado" seco.
    public string? MotivoCancelamento { get; set; }
    public DateTime? CanceladoEm { get; set; }

    // ---- Série de edições (Services/DuplicacaoDeTorneio) ----
    // De qual torneio esta edição foi DUPLICADA. Nulo = não nasceu de duplicação (o caso de
    // todo torneio criado pelo formulário). Aponta sempre pra RAIZ da série: duplicar uma
    // edição que já era duplicata herda a origem dela, então "todas as edições" é uma
    // pergunta de uma consulta só, sem subir corrente.
    //
    // É por este campo que o ranking oferece o filtro "todas as edições" — o ranking do
    // circuito de quem organiza o mesmo torneio todo mês.
    public int? TorneioOrigemId { get; set; }
}
