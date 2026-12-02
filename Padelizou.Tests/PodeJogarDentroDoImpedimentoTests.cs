using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// "PODE JOGAR" DENTRO DE UM IMPEDIMENTO É EXCEÇÃO AO IMPEDIMENTO — NÃO PRENDE OS OUTROS DIAS.
//
// 🗣️ Felipe, 02/12/2026, com a ficha do Tiago Bonomi / Diego Estrázulas na 3ª Etapa EPT
// ("Não pode: Sexta à noite" + "Pode sex 04/12 18:00–19:00"): *"quer dizer q mesmo com o
// impedimento de sexta ele ainda pode jogar as 18-19 de sexta, e nao quer dizer que ele nao
// pode jogar sabado e domingo"*. Até aqui o "pode" virava concentração (fora dele, proibido nos
// grupos — sábado e domingo inclusive) e o impedimento proibia a sexta inteira: as duas regras
// se anulavam e a grade cedia calada.
//
// A régua: o "pode" que CRUZA um impedimento da própria dupla abre aquele pedaço do impedimento
// e não vira concentração. O "pode" solto (sem impedimento por baixo) continua sendo o de 19/11
// — "tente encaixar aqui" (HorariosDaDuplaTests).
public class PodeJogarDentroDoImpedimentoTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4);

    private static Torneio Torneio() => new()
    {
        Nome = "Er", Codigo = "ER", DataInicio = Sexta, DataFim = Sexta.AddDays(2), QuantidadeQuadras = 2,
        TempoPrevistoPartidaMinutos = 50, HoraInicioDoDia = new TimeSpan(18, 0, 0),
        HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0), HoraFimDoDia = new TimeSpan(23, 0, 0),
    };

    private static Dupla Tiago()
    {
        var d = new Dupla { Id = 1, Jogador1Id = 10, Jogador2Id = 11, ImpedimentoSextaNoite = true };
        d.HorariosDoOrganizador.Add(new HorarioDaDupla
            { PodeJogar = true, Inicio = Sexta.AddHours(18), Fim = Sexta.AddHours(19) });
        return d;
    }

    private static bool Dentro(IEnumerable<(DateTime Inicio, DateTime Fim)> janelas, DateTime h) =>
        janelas.Any(j => h >= j.Inicio && h < j.Fim);

    [Fact]
    public void O_pode_abre_o_impedimento_de_sexta_das_18_as_19()
    {
        var impedido = JanelasDeImpedimento.Da(Torneio(), Tiago()).ToList();

        Assert.False(Dentro(impedido, Sexta.AddHours(18)), "sexta 18:00 continua impedida");
        Assert.True(Dentro(impedido, Sexta.AddHours(19)), "sexta 19:00 deixou de ser impedida");
        Assert.True(Dentro(impedido, Sexta.AddHours(22).AddMinutes(10)), "sexta 22:10 deixou de ser impedida");
    }

    [Fact]
    public void O_pode_dentro_do_impedimento_nao_proibe_sabado_nem_domingo()
    {
        var evitar = ConcentracaoDeJogos.Da(Torneio(), Tiago()).ToList();

        Assert.False(Dentro(evitar, Sexta.AddDays(1).AddHours(10)), "sábado 10:00 ficou proibido nos grupos");
        Assert.False(Dentro(evitar, Sexta.AddDays(2).AddHours(9)), "domingo 09:00 ficou proibido nos grupos");
    }

    [Fact]
    public void Na_grade_o_jogo_cai_na_sexta_18h_ou_no_fim_de_semana_nunca_na_sexta_depois_das_19()
    {
        var torneio = Torneio();
        var duplas = new[] { Tiago(), new Dupla { Id = 2, Jogador1Id = 20, Jogador2Id = 21 } };
        var jogo = new Partida { Codigo = "X", Status = "Agendada", Fase = "Grupo A", CategoriaId = 1, Dupla1Id = 1, Dupla2Id = 2 };

        // Os dois horários que COMEÇAM entre 18 e 19 de sexta (18:00 e 18:50 — a janela vale pelo
        // início do jogo, como em todo o motor) já ocupados nas duas quadras: o jogo tem que ir
        // pro sábado, e não ceder pra sexta 19:40.
        var ocupados = new[] { 18 * 60, 18 * 60 + 50 }
            .SelectMany(m => new[] { "Q1", "Q2" }.Select(q => (Minuto: m, Quadra: q)))
            .Select((x, i) => new Partida
            {
                Codigo = $"O{i}", Status = "Agendada", Fase = "Grupo B", CategoriaId = 1,
                Dupla1Id = 100 + i, Dupla2Id = 200 + i, HorarioPrevisto = Sexta.AddMinutes(x.Minuto), NomeQuadra = x.Quadra,
            }).ToList();

        LevasDaGrade.Encaixar(torneio, new List<Partida> { jogo }, Sexta.AddHours(18), ocupados,
            new LevasDaGrade.Restricoes(
                RoboDoChaveamento.OcupantesPorDupla(duplas), new[] { "Q1", "Q2" }, null,
                JanelasDeImpedimento.PorDupla(torneio, duplas),
                ConcentracaoDeJogos.De(torneio, duplas)));

        Assert.Equal(Sexta.AddDays(1).AddHours(8), jogo.HorarioPrevisto);
    }
}
