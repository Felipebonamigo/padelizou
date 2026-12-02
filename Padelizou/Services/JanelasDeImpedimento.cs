using Padelizou.Models;

namespace Padelizou.Services;

// Traduz os quatro turnos que a dupla marca na inscrição (Dupla.ImpedimentoQuintaNoite etc.)
// em janelas de data/hora reais — as que GradeDeJogos.Encaixar precisa pra NÃO sortear a dupla
// dentro delas.
//
// ⚠️ Até 21/08/2026 isso nunca acontecia: Torneio.TaxaPorImpedimento cobra pela janela ("cada
// um deles tira uma janela da grade", Models/Torneio.cs:59-62), mas nenhum código de sorteio
// lia Dupla.ImpedimentoQuintaNoite/SextaNoite/SabadoManha/SabadoTarde — grep confirma que os
// quatro campos só alimentavam preço e exibição. A dupla pagava pela flexibilidade e podia ser
// escalada exatamente na janela que pagou pra evitar.
public static class JanelasDeImpedimento
{
    // Sábado é o único dia ABERTO do padrão de torneio (GradeDeJogos: sexta só tem turno da
    // noite a partir de HoraInicioDoDia=18h; sábado vai das 8h às 23h/23h50) — manhã e tarde
    // são dois pedaços do MESMO dia, e nem a tela de criação (Create.cshtml) nem o modelo
    // definem a hora de corte entre eles; os rótulos são só "Sábado de manhã" / "Sábado à
    // tarde", sem hora nenhuma.
    //
    // Meio-dia é a convenção adotada aqui. É um valor razoável, não um que o Felipe tenha
    // escolhido — se o corte real for outro (13h é comum em torneio de clube), é só mudar esta
    // constante; o resto do cálculo segue igual.
    public static readonly TimeSpan CorteSabadoManhaTarde = new(12, 0, 0);

    // O corte TARDE/NOITE do sábado (08/09/2026), irmão do de cima e pela mesma razão: o
    // sábado é o único dia aberto do padrão, e nada no modelo diz onde a noite começa.
    //
    // 18h é a convenção adotada aqui, e não é arbitrária: é a `HoraInicioDoDia` padrão do
    // torneio — a hora em que a sexta abre justamente porque é quando a noite começa pra quem
    // trabalha de dia. Se o corte real for outro, é só mudar esta constante.
    //
    // ⚠️ Este corte NÃO é um turno de impedimento: ninguém marca "não posso sábado à noite" na
    // inscrição (o turno da TARDE já vai do meio-dia à virada do dia). Ele existe pra régua
    // POR CATEGORIA de Services/EliminatoriaNoSabado, e mora aqui porque os dois cortes do
    // mesmo sábado precisam ser lidos lado a lado.
    public static readonly TimeSpan CorteSabadoTardeNoite = new(18, 0, 0);

    // ⚠️ A BUSCA DO DIA É PRA FRENTE, MAS CURTA (no máximo os 3 dias que seguem DataInicio) —
    // nunca "a próxima ocorrência daquele dia da semana", que foi o primeiro jeito que isto
    // foi escrito e tinha um bug: num torneio que começa no SÁBADO (sem sexta nenhuma),
    // buscar "a próxima sexta" sem limite achava a sexta da SEMANA SEGUINTE — e geraria uma
    // janela que não corresponde a jogo nenhum do torneio, mas também não é o "sem janela"
    // correto. Limitado aos 3 dias que seguem o início, um torneio de sábado-domingo
    // simplesmente não acha sexta nenhuma: devolve null, não bloqueia nada.
    //
    // Era uma função local de `Da` até 08/09/2026. Virou pública porque a concentração
    // (Services/ConcentracaoDeJogos) e a régua da noite de sábado (Services/EliminatoriaNoSabado)
    // fazem a MESMA pergunta — e uma segunda cópia dessa busca é como um torneio de sábado
    // volta a ganhar janela de sexta.
    public static DateTime? DiaDoTorneio(Torneio torneio, DayOfWeek alvo)
    {
        if (torneio.DataInicio is not DateTime inicio) return null;

        for (int offset = 0; offset < 3; offset++)
        {
            var dia = inicio.Date.AddDays(offset);
            if (dia.DayOfWeek == alvo) return dia;
        }
        return null;
    }

    // As janelas que ESTA dupla não pode jogar, neste torneio. Vazio se ela não marcou
    // impedimento nenhum, ou se o torneio não tem data (sem DataInicio não dá pra achar
    // "a próxima quinta/sexta/sábado" — mesma trava que QuintaEhDiaDoTorneio usa).
    //
    // ⚠️ O "PODE JOGAR" DO ORGANIZADOR ABRE O IMPEDIMENTO (02/12/2026). 🗣️ Felipe, com a ficha do
    // Tiago/Diego ("Não pode: Sexta à noite" + "Pode sex 18:00–19:00"): *"mesmo com o impedimento
    // de sexta ele ainda pode jogar as 18-19 de sexta"*. O pedaço do "pode" é tirado das janelas;
    // e esse "pode" deixa de ser concentração (ConcentracaoDeJogos.Da) — sábado e domingo livres.
    public static IEnumerable<(DateTime Inicio, DateTime Fim)> Da(Torneio torneio, Dupla dupla)
    {
        var abertas = PodeJogarDoOrganizador(dupla);
        foreach (var janela in Brutas(torneio, dupla))
            foreach (var pedaco in Menos(janela, abertas))
                yield return pedaco;
    }

    // Os "pode jogar entre" que CRUZAM um impedimento da dupla: são exceção a ele, não
    // concentração. O "pode" solto continua sendo concentração (19/11/2026).
    public static bool PodeAbreImpedimento(Torneio torneio, Dupla dupla, (DateTime Inicio, DateTime Fim) pode) =>
        Brutas(torneio, dupla).Any(j => j.Inicio < pode.Fim && pode.Inicio < j.Fim);

    private static List<(DateTime Inicio, DateTime Fim)> PodeJogarDoOrganizador(Dupla dupla) =>
        dupla.HorariosDoOrganizador.Where(h => h.PodeJogar && h.Fim > h.Inicio)
            .Select(h => (h.Inicio, h.Fim)).OrderBy(h => h.Inicio).ToList();

    private static IEnumerable<(DateTime Inicio, DateTime Fim)> Menos(
        (DateTime Inicio, DateTime Fim) janela, List<(DateTime Inicio, DateTime Fim)> buracos)
    {
        var cursor = janela.Inicio;
        foreach (var b in buracos)
        {
            if (b.Fim <= cursor || b.Inicio >= janela.Fim) continue;
            if (b.Inicio > cursor) yield return (cursor, b.Inicio);
            if (b.Fim > cursor) cursor = b.Fim;
        }
        if (cursor < janela.Fim) yield return (cursor, janela.Fim);
    }

    private static IEnumerable<(DateTime Inicio, DateTime Fim)> Brutas(Torneio torneio, Dupla dupla)
    {
        if (torneio.DataInicio is null) yield break;

        // Quinta e sexta bloqueiam o dia INTEIRO: nos dois só existe o turno da noite (não há
        // sessão de tarde antes de HoraInicioDoDia), então "à noite" e "o dia inteiro" coincidem.
        DateTime? DiaDoTorneio(DayOfWeek alvo) => JanelasDeImpedimento.DiaDoTorneio(torneio, alvo);

        if (dupla.ImpedimentoQuintaNoite && torneio.QuintaEhDiaDoTorneio
            && DiaDoTorneio(DayOfWeek.Thursday) is DateTime quinta)
        {
            yield return (quinta, quinta.AddDays(1));
        }

        if (dupla.ImpedimentoSextaNoite && DiaDoTorneio(DayOfWeek.Friday) is DateTime sexta)
        {
            yield return (sexta, sexta.AddDays(1));
        }

        if ((dupla.ImpedimentoSabadoManha || dupla.ImpedimentoSabadoTarde)
            && DiaDoTorneio(DayOfWeek.Saturday) is DateTime sabado)
        {
            var corte = sabado.Add(CorteSabadoManhaTarde);

            if (dupla.ImpedimentoSabadoManha) yield return (sabado, corte);
            if (dupla.ImpedimentoSabadoTarde) yield return (corte, sabado.AddDays(1));
        }

        // O "não pode jogar" que o ORGANIZADOR combinou com a dupla (19/11/2026, Models/HorarioDaDupla):
        // quantos ele quiser, em qualquer dia e hora, e vale em toda fase como o impedimento pago.
        foreach (var horario in dupla.HorariosDoOrganizador.Where(h => !h.PodeJogar && h.Fim > h.Inicio))
            yield return (horario.Inicio, horario.Fim);
    }

    // Mesmo padrão de RoboDoChaveamento.OcupantesPorDupla: um mapa pronto pra passar direto
    // pra GradeDeJogos.Encaixar. Dupla sem impedimento nenhum fica de fora do mapa (array
    // vazio é descartado) — não sobra entrada inútil pra Encaixar checar à toa.
    public static Dictionary<int, (DateTime Inicio, DateTime Fim)[]> PorDupla(
        Torneio torneio, IEnumerable<Dupla> duplas)
    {
        var mapa = new Dictionary<int, (DateTime, DateTime)[]>();
        foreach (var dupla in duplas)
        {
            var janelas = Da(torneio, dupla).ToArray();
            if (janelas.Length > 0) mapa[dupla.Id] = janelas;
        }
        return mapa;
    }

    public static Dictionary<int, (DateTime Inicio, DateTime Fim)[]> PorDupla(Torneio torneio) =>
        PorDupla(torneio, torneio.Categorias.SelectMany(c => c.Duplas));
}
