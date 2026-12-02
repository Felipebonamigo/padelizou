using Padelizou.Models;

namespace Padelizou.Services;

// QUANDO O MATA-MATA NÃO CABE, QUEM CEDE É O JOGO DE GRUPO — NUNCA A FINAL, NUNCA O HORÁRIO.
//
// 🗣️ Felipe, 02/12/2026, no torneio 32: *"a final nunca pode ser antes de jogo de grupo, se nao
// couber o jogo com os impedimentos, coloca ele dentro do impedimento, mas nunca pode ficar sem
// horario os jogos, e tem q colocar dentro da grade de horarios possiveis"* · *"terminando 21:20 no
// sabado sendo que pode ir ate as 23"* · *"nao pode ficar jogo sem horario"*.
//
// No Er: 9 jogos de grupo no domingo de manhã (8 por "não pode" no sábado) seguram a final de
// todo mundo, e o domingo (2 quadras até 18h50) não comporta grupo + mata-mata — enquanto o sábado
// 22h10 e 23h ficam vazios. O encaixe guloso dos grupos não sabe disso: ele marca os grupos sem
// enxergar o mata-mata que vai nascer.
//
// A passada: enquanto a grade (jogos reais + prévia do mata-mata) tiver jogo sem horário, o jogo
// de grupo MAIS TARDE sobe pra vaga livre MAIS TARDE antes dele (a noite de sábado, no Er) — com
// as pessoas livres e quadra aberta que sirva à categoria. Primeiro sem quebrar impedimento; se não
// houver vaga assim, dentro do impedimento (o Conferir grade acusa, como sempre). Se no fim não
// melhorou, desfaz tudo.
public static class SubidaDosGrupos
{
    public static async Task<int> SubirAsync(Torneio torneio, List<Partida> partidas,
        IReadOnlyDictionary<int, int[]> ocupantes, IReadOnlyList<string> quadras,
        IReadOnlyDictionary<int, (DateTime Inicio, DateTime Fim)[]> impedimentos,
        SedesDoTorneio sedes, Func<Task<int>> semHorario)
    {
        int faltavam = await semHorario();
        if (faltavam == 0 || quadras.Count == 0) return 0;

        var duracao = TimeSpan.FromMinutes(VagasDaGrade.Duracao(torneio));
        var desfazer = new List<(Partida Jogo, DateTime? Horario, string? Quadra, int? Clube)>();
        int faltam = faltavam;

        // Teto: cada volta sobe um jogo; nunca mais voltas que jogos de grupo.
        int teto = partidas.Count(p => FasesTorneio.EhFaseDeGrupos(p.Fase));
        for (int volta = 0; volta < teto && faltam > 0; volta++)
        {
            var subido = Subir(torneio, partidas, ocupantes, quadras, impedimentos, sedes, duracao);
            if (subido == null) break;
            desfazer.Add(subido.Value);
            faltam = await semHorario();
        }

        if (faltam >= faltavam)
        {
            foreach (var (jogo, horario, quadra, clube) in desfazer)
            {
                jogo.HorarioPrevisto = horario;
                jogo.NomeQuadra = quadra;
                jogo.ClubeId = clube;
            }
            return 0;
        }
        return desfazer.Count;
    }

    private static (Partida, DateTime?, string?, int?)? Subir(Torneio torneio, List<Partida> partidas,
        IReadOnlyDictionary<int, int[]> ocupantes, IReadOnlyList<string> quadras,
        IReadOnlyDictionary<int, (DateTime Inicio, DateTime Fim)[]> impedimentos,
        SedesDoTorneio sedes, TimeSpan duracao)
    {
        var grupos = partidas
            .Where(p => p.Status == "Agendada" && p.HorarioPrevisto != null && p.NomeQuadra != null
                        && FasesTorneio.EhFaseDeGrupos(p.Fase))
            .OrderByDescending(p => p.HorarioPrevisto)
            .ToList();
        if (grupos.Count == 0) return null;

        // Só o RABO: os jogos de grupo do último dia que ainda tem grupo, subindo pra um dia ANTES.
        // Mexer num jogo de sábado à tarde não libera nada no domingo.
        var ultimoDia = grupos[0].HorarioPrevisto!.Value.Date;
        grupos = grupos.Where(p => p.HorarioPrevisto!.Value.Date == ultimoDia).ToList();

        var horarios = HorariosDaGrade.Montar(torneio, partidas, sedes)
            .Select(s => s.Horario)
            .OrderByDescending(h => h)
            .ToList();

        int[] Pessoas(Partida p) =>
            (ocupantes.TryGetValue(p.Dupla1Id, out var a) ? a : new[] { -p.Dupla1Id })
            .Concat(ocupantes.TryGetValue(p.Dupla2Id, out var b) ? b : new[] { -p.Dupla2Id })
            .ToArray();

        bool Impedido(Partida p, DateTime h) =>
            new[] { p.Dupla1Id, p.Dupla2Id }.Any(d =>
                impedimentos.TryGetValue(d, out var js) && js.Any(j => h >= j.Inicio && h < j.Fim));

        // O mais tarde primeiro; pra cada um, primeiro sem impedimento, depois dentro dele.
        foreach (var respeitarImpedimento in new[] { true, false })
        foreach (var jogo in grupos)
        {
            var pessoas = Pessoas(jogo);
            var daCategoria = sedes.QuadrasDe(jogo.CategoriaId);

            foreach (var h in horarios.Where(h => h.Date < ultimoDia))
            {
                if (respeitarImpedimento && Impedido(jogo, h)) continue;

                var naHora = partidas.Where(p => p != jogo && p.HorarioPrevisto is DateTime q
                                                 && q < h + duracao && h < q + duracao).ToList();
                if (naHora.Any(p => Pessoas(p).Intersect(pessoas).Any())) continue;

                var tomadas = naHora.Where(p => p.HorarioPrevisto == h).Select(p => p.NomeQuadra).ToHashSet();
                var quadra = quadras.FirstOrDefault(q =>
                    !tomadas.Contains(q)
                    && sedes.QuadraAberta(q, h)
                    && (daCategoria == null || daCategoria.Contains(q))
                    && (!sedes.EhSedeExtra(q) || sedes.PodeIrPraSedeExtra(jogo.CategoriaId)));
                if (quadra == null) continue;

                var antes = (jogo, jogo.HorarioPrevisto, jogo.NomeQuadra, jogo.ClubeId);
                jogo.HorarioPrevisto = h;
                jogo.NomeQuadra = quadra;
                jogo.ClubeId = sedes.ClubeDaQuadra(quadra) ?? jogo.ClubeId;
                return antes;
            }
        }
        return null;
    }
}
