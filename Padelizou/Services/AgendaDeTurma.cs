using padelizou.Models;
using Padelizou.Models;

namespace Padelizou.Services;

// "Um card só, com os N nomes" — a decisão do Felipe pra como a turma aparece na agenda. As
// N linhas de Aula que dividem um TurmaId (ver Models/Aula.TurmaId) continuam existindo de
// verdade no banco — é assim que cada aluno tem sua ficha e sua cobrança —, mas a TELA (Minha
// Agenda, calendário e lista) mostra uma representante só, com o preço somado e os nomes
// juntos. As ações que valem pra sessão inteira (Concluir, Cancelar, Apagar, Editar horário)
// cascadeiam pro grupo direto no controller — isto aqui é só o que aparece na tela.
public static class AgendaDeTurma
{
    // O que faz um card. ⚠️ `TurmaId` sozinho NÃO é a aula: ele é o mesmo em todas as semanas da
    // turma (ver Models/Aula.TurmaId), e até 25/12/2026 concluir, cancelar ou apagar a de hoje
    // levava a série inteira junto. O STATUS entra porque quem desmarcou sozinho já não está na
    // aula: ele tem o próprio card, e o dos outros continua com os botões e com o preço certo.
    public static (Guid? TurmaId, DateTime Quando, string Status) Chave(Aula a) => (a.TurmaId, a.DataHora, a.Status);

    // As linhas que o card representa — o botão mexe em quem a tela mostra, e em mais ninguém.
    // É a `Chave` escrita de um jeito que o banco entende: as duas têm que dizer a mesma coisa.
    public static IQueryable<Aula> DoMesmoCard(this IQueryable<Aula> aulas, Aula aula) =>
        aula.TurmaId == null
            ? aulas.Where(a => a.Id == aula.Id)
            : aulas.Where(a => a.ProfessorId == aula.ProfessorId && a.TurmaId == aula.TurmaId
                            && a.DataHora == aula.DataHora && a.Status == aula.Status);

    // Colapsa cada aula de turma numa linha representante. Aula sem TurmaId passa direto.
    public static List<Aula> Colapsar(IEnumerable<Aula> aulas)
    {
        var resultado = new List<Aula>();

        foreach (var grupo in aulas.GroupBy(Chave))
        {
            if (grupo.Key.TurmaId == null)
            {
                resultado.AddRange(grupo);
                continue;
            }

            // A ordem por Id é só pra ser DETERMINÍSTICA (mesmo grupo sempre escolhe a mesma
            // representante) — quem decide o que aparece de verdade é NomesJuntos, que junta
            // todo mundo, não só o primeiro.
            var linhas = grupo.OrderBy(a => a.Id).ToList();
            var representante = linhas[0];

            resultado.Add(new Aula
            {
                Id = representante.Id,
                ProfessorId = representante.ProfessorId,
                AlunoId = representante.AlunoId,
                Aluno = representante.Aluno,
                LocalAulaId = representante.LocalAulaId,
                LocalAula = representante.LocalAula,
                DataHora = representante.DataHora,
                DuracaoMinutos = representante.DuracaoMinutos,
                // A soma das fatias: é o valor da sessão inteira, que é o que faz sentido
                // mostrar num card que representa a turma toda.
                Preco = linhas.Sum(a => a.Preco),
                Status = representante.Status,
                QuantidadeAlunos = representante.QuantidadeAlunos,
                TurmaId = representante.TurmaId,
                // Prioridade mais alta na leitura do nome (ver NomeDoAluno em
                // MinhaAgenda.cshtml) — sobrepõe Aluno?.Nome e NomeAlunoAvulso de propósito.
                NomeCompletoAluno = NomesJuntos(linhas.Select(NomeDeExibicao)),
                NomeAlunoAvulso = representante.NomeAlunoAvulso,
                TelefoneAlunoAvulso = representante.TelefoneAlunoAvulso,
                Acompanhantes = representante.Acompanhantes,
                RecorrenciaId = representante.RecorrenciaId,
                RecorrenciaSemFim = representante.RecorrenciaSemFim,
                GoogleEventId = representante.GoogleEventId,
                Compareceu = representante.Compareceu,
                CanceladaEm = representante.CanceladaEm,
                CanceladaPor = representante.CanceladaPor,
                CobrarMesmoFaltando = representante.CobrarMesmoFaltando,
                // ⚠️ NÃO é o da representante. O card mostra o preço SOMADO da sessão, então
                // "paga" aqui afirma que a soma inteira entrou — e numa turma de três com dois
                // pagos isso seria mentira em cima de dinheiro (ver RecebimentoDaAula.DaSessao).
                PagaEm = RecebimentoDaAula.DaSessao(linhas),
                AlunoPagaQuadra = representante.AlunoPagaQuadra,
                RecuperaAulaId = representante.RecuperaAulaId,
                RecuperaAula = representante.RecuperaAula,
            });
        }

        return resultado.OrderBy(a => a.DataHora).ToList();
    }

    public static string NomeDeExibicao(Aula a) =>
        a.NomeCompletoAluno ?? a.Aluno?.Nome ?? a.NomeAlunoAvulso ?? "Aluno avulso";

    // A Google Agenda leva UM evento por aula, e não por aluno: a turma joga junto, e três avisos
    // iguais no mesmo horário não ajudam ninguém. O título leva todos os nomes, do jeito que o
    // professor escreveu.
    public static Aula ParaOGoogle(IReadOnlyList<Aula> linhas) => linhas.Count == 1
        ? linhas[0]
        : new Aula
        {
            Id = linhas[0].Id,
            ProfessorId = linhas[0].ProfessorId,
            LocalAula = linhas[0].LocalAula,
            DataHora = linhas[0].DataHora,
            DuracaoMinutos = linhas[0].DuracaoMinutos,
            GoogleEventId = linhas[0].GoogleEventId,
            NomeAlunoAvulso = NomesJuntos(linhas.Select(a => a.NomeAlunoAvulso ?? a.Aluno?.Nome)),
        };

    // "Fulano, Beltrano e Cicrano" — vírgula entre todos, "e" só antes do último.
    public static string NomesJuntos(IEnumerable<string?> nomes)
    {
        var lista = nomes.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        return lista.Count switch
        {
            0 => "Aluno",
            1 => lista[0]!,
            _ => string.Join(", ", lista.Take(lista.Count - 1)) + " e " + lista[^1],
        };
    }
}
