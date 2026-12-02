using Padelizou.Models;

namespace Padelizou.Services;

// O turno em que o organizador CONCENTRA os jogos de grupo de uma dupla.
//
// Não é o `TurnoDoImpedimento` com outro nome: lá `SextaNoite` quer dizer "NÃO pode na sexta",
// aqui quer dizer "SÓ na sexta". São escolhas opostas, e um enum só faria o mesmo valor
// significar as duas coisas dependendo de onde estivesse gravado.
//
// `QuintaNoite` entrou em 09/11/2026 (🗣️ Felipe: *"esse torneio começa na quinta à noite"*) —
// no FIM, e não na ordem do calendário: a coluna é `int` (Dupla.ConcentrarJogosEm), e inserir no
// meio trocaria o turno de toda dupla já gravada. A ordem da TELA mora em TurnosDoTorneio.
public enum TurnoDeConcentracao
{
    Nenhuma,
    SextaNoite,
    SabadoManha,
    SabadoTarde,
    QuintaNoite,
}

// "COLOCAR OS 2 JOGOS NA SEXTA" — o favor que o organizador (e o adm do sistema) concede.
//
// 🗣️ Pedido do Felipe, 08/09/2026: "permita também criar uma opção, lá nos impedimentos, de
// 'colocar os 2 jogos na sexta', colocar os 2 jogos no sábado a tarde, os 2 jogos no sábado de
// manha, apenas para os organizadores e adm do sistema, para que nós possamos auxiliar
// algumas pessoas".
//
// ⚠️ É O AVESSO DO IMPEDIMENTO, e é por isso que não coube nos quatro booleanos que já existem:
// o impedimento diz "não posso em X" e Services/ImpedimentoUnico garante no máximo UM ligado;
// a concentração diz "só posso em X", que é o complemento — precisaria de três ligados de uma
// vez, quebrando essa invariante e fazendo o preço contar três taxas por um favor que é de
// graça. Daí a coluna própria (`Dupla.ConcentrarJogosEm`).
//
// ⚠️ VALE SÓ NA FASE DE GRUPOS, decisão do Felipe: "os 2 jogos" são os 2 do grupo. A
// eliminatória sai DEPOIS dos grupos por definição, e prendê-la ao mesmo turno seria pedir o
// impossível. Quem aplica esse recorte é GradeDeJogos.Encaixar (parâmetro
// `janelasSoNosGruposPorDupla`) — este serviço só produz as janelas.
//
// 💰 NÃO CUSTA NADA (decisão do Felipe, 08/09/2026): é favor do organizador, não flexibilidade
// comprada. Quem tinha impedimento pago e vira concentração tem o valor ABAIXADO, igual a
// tirar o impedimento — ver AlteracaoDeImpedimento.QuantoMudaOValorAoConcentrar.
public static class ConcentracaoDeJogos
{
    // Quanto tempo antes e depois do início do torneio a proibição se estende. O bloqueio é o
    // COMPLEMENTO do turno escolhido, e complemento precisa de borda: sem ela a janela iria a
    // DateTime.MinValue/MaxValue e qualquer aritmética em cima estouraria.
    //
    // 30 dias é folga absurda de propósito — nenhum torneio dura isso, então na prática é
    // "sempre", e um "Refazer grade" que empurre jogo pro quarto dia continua coberto.
    private static readonly TimeSpan Horizonte = TimeSpan.FromDays(30);

    public static string Rotulo(TurnoDeConcentracao turno) => turno switch
    {
        TurnoDeConcentracao.QuintaNoite => "Os 2 jogos na quinta à noite",
        TurnoDeConcentracao.SextaNoite => "Os 2 jogos na sexta à noite",
        TurnoDeConcentracao.SabadoManha => "Os 2 jogos no sábado de manhã",
        TurnoDeConcentracao.SabadoTarde => "Os 2 jogos no sábado à tarde",
        _ => "Sem concentração",
    };

    // O MESMO turno, dito curto. O seletor do painel já vem embaixo do rótulo "Pôr os 2 jogos
    // em", então repetir "Os 2 jogos" dentro de cada opção é ler a mesma frase duas vezes. Mora
    // aqui, ao lado do `Rotulo`, pra que os dois textos do mesmo turno nasçam juntos.
    public static string RotuloCurto(TurnoDeConcentracao turno) => turno switch
    {
        TurnoDeConcentracao.QuintaNoite => "Quinta à noite",
        TurnoDeConcentracao.SextaNoite => "Sexta à noite",
        TurnoDeConcentracao.SabadoManha => "Sábado de manhã",
        TurnoDeConcentracao.SabadoTarde => "Sábado à tarde",
        _ => "Onde couber",
    };

    // A janela EM QUE A DUPLA PODE JOGAR — o turno escolhido, no calendário deste torneio.
    // Null quando o turno não existe no torneio (pedir "só sexta" num torneio de sábado a
    // domingo), e é essa nulidade que impede o caso catastrófico logo abaixo.
    //
    // As formas são as MESMAS de JanelasDeImpedimento: sexta é o dia inteiro (nela só existe o
    // turno da noite), e o sábado se parte no corte do meio-dia.
    public static (DateTime Inicio, DateTime Fim)? JanelaDoTurno(Torneio torneio, TurnoDeConcentracao turno)
    {
        // Quinta e sexta são o dia inteiro: nelas só existe o turno da noite.
        if (turno is TurnoDeConcentracao.QuintaNoite or TurnoDeConcentracao.SextaNoite)
        {
            var dia = turno == TurnoDeConcentracao.QuintaNoite ? DayOfWeek.Thursday : DayOfWeek.Friday;
            return JanelasDeImpedimento.DiaDoTorneio(torneio, dia) is DateTime noite
                ? (noite, noite.AddDays(1))
                : null;
        }

        if (JanelasDeImpedimento.DiaDoTorneio(torneio, DayOfWeek.Saturday) is not DateTime sabado) return null;

        var corte = sabado.Add(JanelasDeImpedimento.CorteSabadoManhaTarde);

        return turno switch
        {
            TurnoDeConcentracao.SabadoManha => (sabado, corte),
            TurnoDeConcentracao.SabadoTarde => (corte, sabado.AddDays(1)),
            _ => null,
        };
    }

    // As janelas em que a dupla NÃO pode jogar a fase de grupos: tudo MENOS o turno escolhido.
    //
    // ⚠️ TURNO QUE O TORNEIO NÃO TEM NÃO BLOQUEIA NADA. É a trava mais importante daqui:
    // "só na sexta" num torneio que começa no sábado não pode virar "proibido em toda parte" —
    // isso deixaria a dupla sem horário possível, o oposto exato do favor que se pediu.
    public static IEnumerable<(DateTime Inicio, DateTime Fim)> Da(Torneio torneio, Dupla dupla)
    {
        if (torneio.DataInicio is not DateTime inicio) yield break;

        // ONDE A DUPLA PODE JOGAR: o turno do "Pôr os 2 jogos em" e os "pode jogar entre" que o
        // organizador combinou (19/11/2026, Models/HorarioDaDupla) — a UNIÃO dos dois. O que sai
        // daqui é o complemento, que é o que a grade lê.
        var podeJogar = new List<(DateTime Inicio, DateTime Fim)>();
        if (JanelaDoTurnoDaDupla(torneio, dupla) is { } doTurno) podeJogar.Add(doTurno);
        // ⚠️ O "pode" que cruza um impedimento da dupla é EXCEÇÃO ao impedimento, e não
        // concentração (02/12/2026, JanelasDeImpedimento.Da): *"nao quer dizer que ele nao pode
        // jogar sabado e domingo"*.
        podeJogar.AddRange(dupla.HorariosDoOrganizador
            .Where(h => h.PodeJogar && h.Fim > h.Inicio)
            .Select(h => (h.Inicio, h.Fim))
            .Where(h => !JanelasDeImpedimento.PodeAbreImpedimento(torneio, dupla, h)));
        // E as faixas da CATEGORIA (01/12/2026, Categoria.HorariosPreferidos): *"tentar colocar esses
        // jogos entre os horários"* vale pra toda dupla dela, pela mesma porta e com a mesma folga.
        podeJogar.AddRange(HorariosPreferidosDaCategoria.Ler(dupla.Categoria?.HorariosPreferidos));
        if (podeJogar.Count == 0) yield break;

        var cursor = inicio.Date - Horizonte;
        var depois = inicio.Date + Horizonte;

        // Janela vazia não é devolvida: o pedaço entre duas janelas coladas tem largura zero e
        // não proíbe nada. Devolvê-lo só encheria o mapa de entradas que o Encaixar checaria à toa.
        foreach (var janela in podeJogar.OrderBy(j => j.Inicio))
        {
            if (janela.Inicio > cursor) yield return (cursor, janela.Inicio);
            if (janela.Fim > cursor) cursor = janela.Fim;
        }
        if (cursor < depois) yield return (cursor, depois);
    }

    // AS DUAS SE CONTRADIZEM? "Não posso sábado de manhã" + "os 2 jogos no sábado de manhã" não
    // deixa horário nenhum de pé.
    //
    // ⚠️ A GRADE CEDE NESSE CASO (jogo sem hora é pior que jogo fora do turno), e cede CALADA —
    // por isso a pergunta existe: quem avisa é a TELA. Sem ela o organizador acha que mandou e
    // não mandou, e só descobre no dia do jogo.
    //
    // Conflito é o turno PROIBIDO cobrir o turno ESCOLHIDO. Compara janela com janela, e não
    // enum com enum, porque as duas formas não se correspondem uma a uma: o impedimento de
    // sexta bloqueia a sexta INTEIRA, e o de sábado se parte no meio-dia.
    public static bool Conflita(Torneio torneio, Dupla dupla)
    {
        if (JanelaDoTurnoDaDupla(torneio, dupla) is not { } podeJogar) return false;

        return JanelasDeImpedimento.Da(torneio, dupla)
            .Any(proibida => proibida.Inicio < podeJogar.Fim && podeJogar.Inicio < proibida.Fim);
    }

    // A janela em que ESTA dupla pode jogar, ou null quando ela não tem concentração (ou o turno
    // não existe no calendário do torneio).
    public static (DateTime Inicio, DateTime Fim)? JanelaDoTurnoDaDupla(Torneio torneio, Dupla dupla) =>
        dupla.ConcentrarJogosEm is TurnoDeConcentracao turno && turno != TurnoDeConcentracao.Nenhuma
            ? JanelaDoTurno(torneio, turno)
            : null;

    // A recusa do lado do organizador. É a MESMA régua do impedimento — sem checagem de dono (ele
    // mexe no de outra pessoa, de propósito) e janela até o sorteio —, e por isso é delegada em
    // vez de copiada: duas cópias divergem, e aí a tela aceita o que o servidor recusa.
    //
    // ⚠️ `novo` entra pela MESMA razão que entrou do lado do impedimento (07/10/2026): o turno
    // precisa existir no calendário deste torneio. "Os 2 jogos na sexta" num torneio que começa
    // no sábado é gravado, avisa os dois jogadores e `JanelaDoTurno` devolve null — o favor
    // nunca acontece, e o silêncio é o pior pedaço. Ver Services/TurnosDoTorneio.
    public static string? MotivoParaOrganizadorNaoConcentrar(Dupla? dupla, Torneio? torneio, bool jaSorteou,
        TurnoDeConcentracao? novo = null)
    {
        if (AlteracaoDeImpedimento.MotivoParaOrganizadorNaoAlterar(dupla, torneio, jaSorteou) is { } motivo)
            return motivo;

        if (torneio != null && novo is { } pedido && pedido != TurnoDeConcentracao.Nenhuma
            && torneio.DataInicio != null && JanelaDoTurno(torneio, pedido) == null)
        {
            return $"Este torneio não tem \"{Rotulo(pedido)}\" — ele começa em {torneio.DataInicio:dd/MM}.";
        }

        return null;
    }

    // ⚠️ ATÉ QUANDO A GRADE PRECISA IR pra que a concentração aconteça de verdade. Null quando
    // ninguém está concentrado — e aí nada muda pra torneio nenhum.
    //
    // Por que isto existe: o impedimento tira UMA janela de muitas, então sempre sobra grade
    // adiante. A concentração faz o CONTRÁRIO — tira todas menos uma. Se a lista de vagas
    // acabar antes do turno escolhido, o `Encaixar` cai no último recurso ("jogo sem horário é
    // pior que jogo fora do turno") e marca a dupla onde der: o favor não acontece, e ninguém
    // fica sabendo.
    //
    // E a lista acaba mesmo: ela é `jogos + margem` (Services/VagasDaGrade), o que num fim de
    // semana mal passa da manhã de sábado — a sexta abre às 18h e come as primeiras rodadas.
    // "Os 2 jogos no sábado à TARDE", uma das três opções que o Felipe pediu, era a que mais
    // tinha chance de sair calada. Ver VagasAlcancamAConcentracaoTests.
    public static DateTime? AteQuandoAGradePrecisaIr(Torneio torneio, IEnumerable<Dupla> duplas)
    {
        DateTime? maisTarde = null;

        foreach (var dupla in duplas)
        {
            // O "pode jogar entre" do organizador também diz até onde a grade precisa ir.
            foreach (var h in dupla.HorariosDoOrganizador.Where(h => h.PodeJogar && h.Fim > h.Inicio
                         && !JanelasDeImpedimento.PodeAbreImpedimento(torneio, dupla, (h.Inicio, h.Fim))))
                if (maisTarde == null || h.Fim > maisTarde) maisTarde = h.Fim;
            foreach (var (_, fim) in HorariosPreferidosDaCategoria.Ler(dupla.Categoria?.HorariosPreferidos))
                if (maisTarde == null || fim > maisTarde) maisTarde = fim;

            if (dupla.ConcentrarJogosEm is not TurnoDeConcentracao turno
                || turno == TurnoDeConcentracao.Nenhuma) continue;

            if (JanelaDoTurno(torneio, turno) is not { } podeJogar) continue;

            if (maisTarde == null || podeJogar.Fim > maisTarde) maisTarde = podeJogar.Fim;
        }

        return maisTarde;
    }

    // Mesmo padrão de JanelasDeImpedimento.PorDupla: dupla sem concentração fica FORA do mapa.
    public static Dictionary<int, (DateTime Inicio, DateTime Fim)[]> PorDupla(
        Torneio torneio, IEnumerable<Dupla> duplas)
    {
        var mapa = new Dictionary<int, (DateTime Inicio, DateTime Fim)[]>();
        foreach (var dupla in duplas)
        {
            var janelas = Da(torneio, dupla).ToArray();
            if (janelas.Length > 0) mapa[dupla.Id] = janelas;
        }
        return mapa;
    }

    public static Dictionary<int, (DateTime Inicio, DateTime Fim)[]> PorDupla(Torneio torneio) =>
        PorDupla(torneio, torneio.Categorias.SelectMany(c => c.Duplas));

    // AS DUAS COISAS QUE ANDAM JUNTAS, num pacote só — as janelas proibidas E até onde a grade
    // precisa ir pra que elas deixem algo de pé.
    //
    // ⚠️ Não são dois parâmetros soltos de propósito: passar o mapa e esquecer o alcance é um
    // erro que COMPILA e que não quebra teste nenhum dos pedaços — só faz o favor sair calado
    // no torneio de verdade. Juntos, não há como passar um sem o outro.
    public sealed record Concentracoes(
        IReadOnlyDictionary<int, (DateTime Inicio, DateTime Fim)[]> Janelas,
        DateTime? AteQuando)
    {
        public static readonly Concentracoes Nenhuma =
            new(new Dictionary<int, (DateTime Inicio, DateTime Fim)[]>(), null);
    }

    public static Concentracoes De(Torneio torneio, IEnumerable<Dupla> duplas)
    {
        var lista = duplas as IReadOnlyCollection<Dupla> ?? duplas.ToList();
        return new Concentracoes(PorDupla(torneio, lista), AteQuandoAGradePrecisaIr(torneio, lista));
    }

    public static Concentracoes De(Torneio torneio) =>
        De(torneio, torneio.Categorias.SelectMany(c => c.Duplas).ToList());
}
