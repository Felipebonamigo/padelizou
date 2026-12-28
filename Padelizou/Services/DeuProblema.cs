using Padelizou.Models;

namespace Padelizou.Services;

// "DEU PROBLEMA?" — o imprevisto do dia de jogo, perguntado em português (22/12/2026, parte 1).
//
// A tela reúne o que já existia espalhado (W.O., reabrir, voltar pra fila, mudar de quadra, abrir
// horário, avisar todo mundo) e posta nas MESMAS ações. O que está aqui é o recorte: oferecer apenas
// o que o servidor vai aceitar.
//
// Parte 2 (23/12/2026): W.O. em todos os jogos que FALTAM a quem desistiu (os feitos ficam, escolha do
// Felipe), empurrar vários horários de uma vez e esvaziar uma quadra — a mesma regra, em lote.
public static class DeuProblema
{
    public const string Wo = "wo", Desistiu = "desistiu", Atraso = "atraso", Quadra = "quadra",
        Placar = "placar", JogoErrado = "jogo", Outra = "outra";

    public const int MaximoDeEmpurroes = 12;

    // Quantos horários dá pra empurrar de uma vez na tela: até umas 4 horas.
    public static int EmpurroesNaTela(int duracaoMinutos) => Math.Clamp(240 / Math.Max(1, duracaoMinutos), 1, MaximoDeEmpurroes);

    public static string Tempo(int minutos) => minutos < 60 ? $"{minutos} minutos"
        : minutos % 60 == 0 ? $"{minutos / 60}h" : $"{minutos / 60}h{minutos % 60:00}";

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

    // Jogo em quadra ou jogado: um agendado empurrado pra cima dele encavalaria. O W.O. não foi jogado, e
    // o que acabou antes da hora dele deixou a vaga (25/12/2026): não seguram nada — senão quem desiste
    // ou joga de manhã travaria os horários da tarde.
    public static bool SeguraOHorario(Partida jogo) =>
        jogo.Status != "Agendada" && !EncerramentoPorWo.Foi(jogo) && !(jogo.HorarioFimReal < jogo.HorarioPrevisto);

    // O próximo dia com jogo por jogar, e os horários dele a partir dos quais dá pra empurrar. O
    // InserirHorario recusa quando há jogo em quadra ou encerrado dali em diante.
    public static Dia? ParaEmpurrar(IEnumerable<Partida> jogos, DateTime agora) =>
        jogos.Where(j => j.HorarioPrevisto?.Date >= agora.Date)
            .GroupBy(j => (j.HorarioPrevisto ?? agora).Date).OrderBy(g => g.Key)
            .Select(g =>
            {
                var travado = g.Where(SeguraOHorario).Max(j => j.HorarioPrevisto);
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

    public sealed record PlanoDaQuadra(IReadOnlyList<(Partida Jogo, string Para)> Jogos,
        IReadOnlyList<(ReservaDeHorario Previsto, string Para)> Previstos, int SemLugar)
    {
        public int Saem => Jogos.Count + Previstos.Count;
    }

    // ESVAZIAR UMA QUADRA: pra onde vai cada jogo dela, no MESMO horário. Só pra quadra livre, aberta e
    // do mesmo clube — trocar com um ocupado devolveria um jogo à quadra parada, e mandar gente pra
    // outro clube é decisão do organizador. O que não cabe fica onde está e é contado.
    //
    // O previsto (reserva de eliminatória que ainda vai nascer) sai junto, senão nasceria na quadra
    // parada. O jogo que está em quadra agora fica de fora: esse se muda à mão.
    public static PlanoDaQuadra Esvaziar(Torneio torneio, string quadra, IReadOnlyCollection<Partida> jogos,
        IEnumerable<ReservaDeHorario> reservas, IReadOnlyCollection<string> quadras, SedesDoTorneio sedes)
    {
        var existem = ReservasDeHorario.JogosQueExistem(jogos);
        var previstos = reservas.Where(r => !ReservasDeHorario.JaNasceu(existem, r)).ToList();

        var ocupacao = jogos.Where(j => j.Status != "Finalizada")
            .Select(j => (j.NomeQuadra, Hora: j.HorarioPrevisto, j.Fase))
            .Concat(previstos.Select(r => (r.NomeQuadra, Hora: (DateTime?)r.Horario, r.Fase)))
            .Where(x => x.NomeQuadra != null && x.NomeQuadra != quadra && x.Hora != null)
            .Select(x => (Quadra: x.NomeQuadra ?? "", De: x.Hora ?? default, Ate: (x.Hora ?? default) + DuracaoDaPartida.Tempo(torneio, x.Fase)))
            .ToList();
        var candidatas = quadras.Where(q => q != quadra && sedes.ClubeDaQuadra(q) == sedes.ClubeDaQuadra(quadra)).ToList();

        string? Lugar(DateTime de, string fase)
        {
            var ate = de + DuracaoDaPartida.Tempo(torneio, fase);
            var livre = candidatas.FirstOrDefault(q => sedes.QuadraAberta(q, de)
                && !ocupacao.Any(o => o.Quadra == q && o.De < ate && de < o.Ate));
            if (livre != null) ocupacao.Add((livre, de, ate));
            return livre;
        }

        var saem = new List<(Partida, string)>();
        var saemPrevistos = new List<(ReservaDeHorario, string)>();
        int semLugar = 0;
        foreach (var j in jogos.Where(j => j.Status == "Agendada" && j.NomeQuadra == quadra).OrderBy(j => j.HorarioPrevisto).ThenBy(j => j.Id))
        {
            if (j.HorarioPrevisto is DateTime h && Lugar(h, j.Fase) is { } para) saem.Add((j, para));
            else semLugar++;
        }
        foreach (var r in previstos.Where(r => r.NomeQuadra == quadra).OrderBy(r => r.Horario))
        {
            if (Lugar(r.Horario, r.Fase) is { } para) saemPrevistos.Add((r, para));
            else semLugar++;
        }
        return new PlanoDaQuadra(saem, saemPrevistos, semLugar);
    }
}
