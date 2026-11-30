namespace Padelizou.Services;

// O MATA-MATA PREVISTO CAINDO NO "NÃO PODE JOGAR" DE QUEM PODE CHEGAR NELE (30/11/2026).
//
// 🗣️ Felipe: *"a parte de impedimentos [...] tem q cuidar também para os possíveis mata-mata"*,
// e a decisão: *"considerando todas as duplas, mas nesse primeiro momento não pode ter horário
// livre na quadra, apenas avise naquele botão de conferir a grade"*.
//
// Por isso aqui é SÓ A CONTA DO AVISO: a grade continua igual. Pra cada dupla com impedimento, os
// jogos previstos que PODEM ser dela (quem monta a lista é TorneiosController, com a régua do "só
// meus jogos" — a mesma de EliminatoriasNoMesmoHorario), e cada um que começa dentro da janela vira
// uma linha. Jogo REAL não entra: esse já é o achado "Impedimento" de AuditoriaDaGrade.
//
// A pessoa em duas categorias (o outro lado do pedido) já é avisada por EliminatoriasNoMesmoHorario.
public static class ImpedimentoNaPrevia
{
    public record Dupla(string Nome, string Impedimento, IReadOnlyList<(DateTime Inicio, DateTime Fim)> Janelas,
        IReadOnlyList<EliminatoriasNoMesmoHorario.Jogo> Jogos);

    public static List<string> Possiveis(IEnumerable<Dupla> duplas)
    {
        var avisos = new List<string>();
        foreach (var dupla in duplas)
            foreach (var jogo in dupla.Jogos.Where(j => !j.Real).OrderBy(j => j.Inicio))
                // A régua do achado de impedimento (AuditoriaDaGrade): o jogo COMEÇA dentro da janela.
                if (dupla.Janelas.Any(j => jogo.Inicio >= j.Inicio && jogo.Inicio < j.Fim))
                    avisos.Add($"{dupla.Nome}: {jogo.Rotulo} da {jogo.Categoria} está prevista {jogo.Inicio:dd/MM HH:mm}, "
                               + $"dentro do impedimento \"{dupla.Impedimento}\" — se passarem até lá, a grade vai ter que mudar.");
        return avisos.Distinct().ToList();
    }
}
