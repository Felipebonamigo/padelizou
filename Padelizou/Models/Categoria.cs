using System;
using System.Collections.Generic;

namespace Padelizou.Models;

using padelizou.Models;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
[Table("Categoria")]
public partial class Categoria
{
    public int Id { get; set; }

    public int TorneioId { get; set; }

    public string Nome { get; set; } = null!;

    public string Codigo { get; set; } = null!;

    public virtual ICollection<Dupla> Duplas { get; set; } = new List<Dupla>();

    public virtual ICollection<Partida> Partidas { get; set; } = new List<Partida>();
    public virtual ICollection<GrupoTorneio> GruposTorneio { get; set; } = new List<GrupoTorneio>();

    public virtual Torneio Torneio { get; set; } = null!;

    // Vagas máximas nesta categoria. Null = sem limite. Quem se inscrever depois de
    // atingido vai pra lista de espera (Dupla.EmListaDeEspera).
    public int? LimiteDuplas { get; set; }

    // ---- EM QUE CLUBE ESTA CATEGORIA JOGA (21/08/2026) ----
    //
    // Existe pro torneio que acontece em MAIS DE UM CLUBE. É assim que esses torneios se
    // organizam na prática: cada categoria fica inteira num clube, pra ninguém passar o dia
    // indo e voltando. Nulo — o caso de todo torneio de uma sede só — quer dizer "joga em
    // qualquer quadra do torneio", que é exatamente como sempre funcionou.
    //
    // ⚠️ Preenchida, ela é uma trava DURA na grade: a categoria não recebe quadra de outro
    // clube nem quando o horário lota. É o OPOSTO da `QuadraDaCategoria` (a quadra PREFERIDA),
    // que cede a quadra quando aperta — ver o degrau 3 de Services/PreferenciaDeQuadra. As
    // duas não podiam compartilhar mecanismo: preferir a central e não conseguir custa uma
    // quadra pior; "preferir" o clube certo e não conseguir manda o jogador pro outro lado da
    // cidade no meio do torneio.
    //
    // ⚠️ Categoria apontando pra clube SEM QUADRA no torneio não trava nada: a grade trata
    // como "sem sede" e marca em qualquer quadra. É de propósito — o organizador ainda apaga
    // quadra depois do sorteio sem trava nenhuma (TorneiosController.Criacao, ação Editar), e
    // o preço de uma sede que evaporou não pode ser a categoria inteira ficar sem horário.
    // Ver Services/SedesDoTorneio.
    public int? ClubeId { get; set; }
    public virtual Clube? Clube { get; set; }

    // Qual categoria do Ranking RS esta aqui representa (100 a 116 — ver
    // Services/CategoriaDoRankingRs). Null = esta categoria NÃO é validada contra o ranking,
    // e esse é o padrão.
    //
    // Existe como campo, e não como palpite calculado na hora, porque o nome no Padelizou é
    // texto livre: "6ª Categoria" não diz o sexo, e a API do ranking NÃO confere sexo — ela
    // responderia APROVADO pra um homem numa categoria feminina. O palpite do de-para serve
    // de sugestão na tela; quem confirma é o organizador.
    public int? RankingRsCategoriaId { get; set; }

    // ---- Divisão em grupos do TORNEIO AMERICANO ----
    //
    // Escolhida pelo organizador na hora do sorteio, quando ele já sabe quantos se inscreveram
    // (ver Services/DivisaoDoAmericano). 1 = sem divisão, todos num grupo só — que é o padrão
    // e o que os torneios anteriores a 06/08/2026 têm.
    //
    // Com mais de um grupo, `PassamPorGrupo` diz quantos de cada grupo vão pro GRUPO FINAL,
    // que é quem decide o título. Esse número não é fixo: é o menor que faz o grupo final
    // fechar "cada um com cada um" — com 3 grupos, passar 2 daria 6 finalistas, e 6 não fecha.
    public int GruposAmericano { get; set; } = 1;
    public int PassamPorGrupo { get; set; }

    // ---- Categoria de TIMES ----
    // Aqui quem disputa são times, não duplas: o organizador define a estrutura (quantos
    // times, quantos grupos, quantos classificam por grupo) e cadastra os times pelo nome —
    // jogador não se inscreve. Cada time vira uma Dupla com NomeTime preenchido, e daí o
    // motor inteiro (grupos, partidas, classificação, mata-mata, grade de horários) funciona
    // igual ao de duplas. Regras da estrutura em Services/CategoriaDeTimes.
    public bool DeTimes { get; set; }

    // A estrutura prometida pelo organizador. QuantidadeTimes é o alvo (a tela avisa quando
    // faltam times); QuantidadeGrupos manda no sorteio; ClassificadosPorGrupo manda no
    // mata-mata. Nulos nas categorias comuns.
    public int? QuantidadeTimes { get; set; }
    public int? QuantidadeGrupos { get; set; }
    public int? ClassificadosPorGrupo { get; set; }

    // ---- Categoria de CHAVE DIRETA ----
    // Mata-mata puro: sem fase de grupos, quem perde está fora na primeira derrota. Nasceu
    // pro torneio querer uma chave PARALELA às categorias — duplas remontadas misturando
    // gente de 4ª, 5ª e 6ª, disputando um mata-mata à parte no mesmo fim de semana.
    //
    // Duas consequências que o resto do código precisa respeitar:
    //  • o sorteio não cria grupo nenhum aqui (Services/ChaveamentoMataMata.MontarChaveDireta
    //    monta a primeira rodada direto, com bye pra quem sobra do quadro);
    //  • a mesma PESSOA fica inscrita duas vezes no torneio (na categoria dela e aqui), o que
    //    obriga a grade a evitar conflito por jogador — ver Services/GradeDeJogos.Encaixar.
    // Quem cadastra as duplas é o organizador, como na de times: jogador não se inscreve.
    public bool ChaveDireta { get; set; }

    // ---- ELIMINATÓRIA NO SÁBADO À NOITE (08/09/2026) ----
    //
    // 🗣️ Pedido do Felipe: "colocar por categoria, se vai ter jogos de eliminatórias no sábado
    // a noite ainda ou não. por exemplo, a 5a categoria feminina nao pode ter jogo sabado a
    // noite, ai passaria para domingo de manha".
    //
    // TRUE = como sempre foi, e é por isso que é o padrão: toda categoria que já existe no
    // banco continua podendo jogar a noite inteira de sábado. Desligada, a grade não marca
    // eliminatória DESTA categoria das 18h de sábado em diante, e o que sobra cai sozinho na
    // abertura do domingo.
    //
    // ⚠️ SÓ A ELIMINATÓRIA (decisão do Felipe): os jogos de GRUPO continuam entrando no sábado
    // à noite normalmente. A régua e o recorte por fase moram em Services/EliminatoriaNoSabado
    // e em GradeDeJogos.Encaixar.
    public bool EliminatoriaNoSabadoANoite { get; set; } = true;

    // ---- O CHAVEAMENTO DESENHADO À MÃO (10/09/2026) ----
    //
    // 🗣️ *"permita alterar na mao o chaveamento, como funciona a chave de cada um, se o primeiro
    // passar quem enfrenta"* — e, junto: *"cuidado para nao mexer nada no que ja tem do ER hoje,
    // isso é para os próximos torneios"*.
    //
    // ⚠️ NULL É O COMPORTAMENTO DE HOJE, e é isso que cumpre a segunda frase: toda categoria que
    // já existe no banco nasce e continua null, e nenhum caminho de código novo passa por ela.
    // Preenchido, é o cruzamento da PRIMEIRA eliminatória por colocação ("1A×2C|1B×2D;bye:1E").
    // Da segunda fase em diante o quadro é geometria, não escolha — ver Services/
    // CruzamentoDoMataMata, que também lê, valida e avisa.
    [StringLength(2000)]
    public string? CruzamentoDoMataMata { get; set; }

    // ---- TRANSBORDO PRA SEDE EXTRA (08/09/2026) ----
    //
    // 🗣️ Pedido do Felipe: o torneio que cresceu aluga um local externo, e "vai ter q por [...]
    // quais categorias" jogam lá.
    //
    // ⚠️ NÃO É O `ClubeId` ACIMA, e a diferença é o assunto: `ClubeId` PRENDE a categoria
    // inteira num clube (o jeito do Dez E Batata — ninguém passa o dia indo e voltando). Esta
    // aqui é MOLE e é o jeito do Er: a sede principal enche, e o que não coube vai pro externo.
    // Categoria com `ClubeId` preenchido já está presa e não olha pra este campo.
    //
    // ⚠️ NASCE `true` — E ISSO NÃO É DESCUIDO. Antes desta coluna, categoria sem clube fixo
    // podia ser marcada em QUALQUER quadra do torneio. Nascer `false` prenderia, em silêncio,
    // todas as categorias soltas de todo torneio de duas sedes que já está no banco. O que é
    // NOVO pra todo mundo é só a preferência: a grade enche a sede principal primeiro (ver
    // Services/GradeDeJogos.Encaixar), que é o que se quer quando a outra é alugada por hora.
    public bool PodeJogarNaSedeExtra { get; set; } = true;

    // ---- TRETA: A CHAVE DTN E A FINALÍSSIMA (25/11/2026) ----
    //
    // 🗣️ Felipe, com o PDF do Treta Padel: um mata-mata INVERTIDO pros últimos de cada grupo,
    // em que quem PERDE avança e quem perde a final leva o Troféu DTN; e a Finalíssima, que
    // junta os perdedores de dois DTNs com os parceiros trocados. Design em TRETA.md.
    //
    // ⚠️ O DTN É UMA CATEGORIA À PARTE, e não uma segunda chave dentro desta: o motor inteiro
    // é chaveado por (CategoriaId, Fase) — avanço, índice único, desenho, coroação. É o caminho
    // do `ChaveDireta` (duplas remontadas numa categoria paralela).
    //
    // NULL = categoria normal (todas as que já existiam). Valores em Services/ChaveDtn.
    [StringLength(20)]
    public string? PapelDaChave { get; set; }

    // A DTN aponta pro módulo de onde vieram as duplas.
    public int? CategoriaDeOrigemId { get; set; }
    public virtual Categoria? CategoriaDeOrigem { get; set; }

    // No MÓDULO: quantos dos últimos de cada grupo vão pro DTN. 0 = sem DTN (o de sempre).
    // Os `ClassificadosPorGrupo` do topo seguem pro Principal; o meio é eliminado.
    public int DuplasNoDtnPorGrupo { get; set; }

    // No MÓDULO: o outro módulo cujo perdedor do DTN enfrenta o nosso na Finalíssima (com os
    // parceiros trocados). NULL = sem Finalíssima: o troféu sai da própria final DTN.
    // Basta marcar de um lado — quem lê é Services/ChaveDtn, que olha os dois sentidos.
    //
    // ⚠️ DTN e Finalíssima NASCEM SÓ QUANDO O ROBÔ PRECISA (grupos fechados, finais DTN
    // fechadas). Por isso não existem durante as inscrições e nunca aparecem como opção.
    public int? ParDaFinalissimaId { get; set; }
    public virtual Categoria? ParDaFinalissima { get; set; }

    // Na categoria do jogo decisivo (a DTN sem Finalíssima, ou a Finalíssima): o atleta que a
    // dupla vencedora escolheu, em consenso, entre os dois perdedores.
    public int? TrofeuDtnJogadorId { get; set; }
    public virtual Jogador? TrofeuDtnJogador { get; set; }

    // ---- CATEGORIA COM REGRA PRÓPRIA (01/12/2026) ----
    // 🗣️ Felipe: "Professor e Aluno" / "Professor e Presidente" — *"como se fosse um torneio à parte
    // [...] o número de games e sets será específico para essa categoria"*. Três blocos, como o
    // torneio: GRUPOS, MATA-MATA (até a semifinal) e FINAL. O GAMES é o interruptor de cada bloco
    // (o molde de Torneio.GamesSoDaFinal e Partida.GamesDoJogo): nulo = segue o torneio. Quem traduz
    // é Services/FormatoDaPartida — o único lugar que diz quantos games vale um jogo.
    public int? SetsGruposProprio { get; set; }
    public int? GamesGruposProprio { get; set; }
    public int? PontosTieBreakGruposProprio { get; set; }
    public int? SetsMataMataProprio { get; set; }
    public int? GamesMataMataProprio { get; set; }
    public int? PontosTieBreakMataMataProprio { get; set; }
    public int? SetsFinalProprio { get; set; }
    public int? GamesFinalProprio { get; set; }
    public int? PontosTieBreakFinalProprio { get; set; }

    // A categoria "de zoeira" fora do ranking num torneio que conta. A régua do torneio é
    // Torneio.ForaDoRanking; esta é a da categoria, lida nos mesmos lugares
    // (EstatisticasService.CategoriaContaNoRanking e DuplaContaNoRanking).
    public bool ForaDoRanking { get; set; }

    // TODOS CONTRA TODOS (PR 2 da regra própria): o sorteio monta UM grupo com todas as duplas e
    // não há mata-mata — campeão é quem tem mais vitórias, e no empate o saldo de games (a régua
    // de ClassificacaoDeGrupos). Falso = o chaveamento de sempre (grupos e mata-mata).
    public bool TodosContraTodos { get; set; }

    // 🗣️ Felipe: *"tentar colocar esses jogos entre os horários"* (PR 3). As faixas em que a
    // categoria PREFERE jogar, como o "pode jogar entre" das duplas: cede no aperto, nunca deixa
    // jogo sem horário. Texto `yyyy-MM-ddTHH:mm/yyyy-MM-ddTHH:mm;...` na própria categoria pelo
    // mesmo motivo de Torneio.HorariosPorDia: tabela filha pediria um Include em cada leitura.
    [System.ComponentModel.DataAnnotations.StringLength(1000)]
    public string? HorariosPreferidos { get; set; }
}
