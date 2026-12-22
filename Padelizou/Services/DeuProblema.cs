using Padelizou.Models;

namespace Padelizou.Services;

// "DEU PROBLEMA?" — o imprevisto do dia de jogo, perguntado em português (22/12/2026, parte 1).
//
// ⚠️ NENHUMA AÇÃO NOVA: a tela só reúne o que já existia espalhado (W.O., reabrir, voltar pra fila,
// mudar de quadra, abrir horário, avisar todo mundo) e posta nas MESMAS ações. O que está aqui é
// só o recorte: oferecer apenas o que o servidor vai aceitar.
//
// Parte 2 (ainda não feita): W.O. em todos os jogos de quem desistiu, empurrar várias horas de uma
// vez e mudar todos os jogos de uma quadra.
public static class DeuProblema
{
    public const string Wo = "wo", Desistiu = "desistiu", Atraso = "atraso", Quadra = "quadra",
        Placar = "placar", JogoErrado = "jogo", Outra = "outra";

    public sealed record Opcao(string Chave, string Icone, string Titulo, string Frase);

    public sealed record Dia(DateTime Data, IReadOnlyList<TimeSpan> Horas);

    public sealed record Destino(string Quadra, bool Livre);

    public static readonly IReadOnlyList<Opcao> Opcoes =
    [
        new(Wo, "person-x", "Uma dupla não apareceu", "Dar W.O. em um jogo"),
        new(Desistiu, "heart-pulse", "Alguém se machucou ou desistiu", "Colocar outra pessoa ou dar W.O. nos próximos jogos"),
        new(Atraso, "cloud-rain", "Choveu ou atrasou tudo", "Empurrar os próximos jogos"),
        new(Quadra, "cone-striped", "Uma quadra não pode ser usada", "Passar os jogos dela para outra"),
        new(Placar, "pencil-square", "O placar está errado", "Corrigir ou reabrir o jogo"),
        new(JogoErrado, "arrow-counterclockwise", "Comecei o jogo errado", "Voltar o jogo para a fila"),
        new(Outra, "megaphone", "É outra coisa", "Avisar todo mundo ou falar com o Padelizou"),
    ];

    // Finalizado se corrige pelo placar; jogo sem as duas duplas o W.O. recusa (EncerramentoPorWo).
    public static List<Partida> PorAcabar(IEnumerable<Partida> jogos) =>
        jogos.Where(j => j.Status is "Agendada" or "AoVivo" && j.Dupla1Id != j.Dupla2Id)
            .OrderBy(j => j.HorarioPrevisto ?? DateTime.MaxValue).ThenBy(j => j.Id).ToList();

    // O próximo dia com jogo por jogar, e os horários dele a partir dos quais dá pra empurrar. O
    // InserirHorario recusa quando há jogo em quadra ou encerrado dali em diante.
    public static Dia? ParaEmpurrar(IEnumerable<Partida> jogos, DateTime agora) =>
        jogos.Where(j => j.HorarioPrevisto?.Date >= agora.Date)
            .GroupBy(j => (j.HorarioPrevisto ?? agora).Date).OrderBy(g => g.Key)
            .Select(g =>
            {
                var travado = g.Where(j => j.Status != "Agendada").Max(j => j.HorarioPrevisto);
                return new Dia(g.Key, g.Where(j => j.Status == "Agendada" && (travado == null || j.HorarioPrevisto > travado))
                    .Select(j => (j.HorarioPrevisto ?? agora).TimeOfDay).Distinct().Order().ToList());
            })
            .FirstOrDefault(d => d.Horas.Count > 0);

    // As outras quadras, livres primeiro: na ocupada os dois jogos TROCAM (Services/TrocaDeQuadra), e
    // um deles acabaria na quadra que parou.
    public static List<Destino> Destinos(Partida jogo, IEnumerable<string> quadras, IReadOnlyCollection<Partida> jogos) =>
        quadras.Where(q => q != jogo.NomeQuadra)
            .Select(q => new Destino(q, TrocaDeQuadra.QuemOcupa(jogo, q, jogos) == null))
            .OrderByDescending(d => d.Livre).ToList();
}
