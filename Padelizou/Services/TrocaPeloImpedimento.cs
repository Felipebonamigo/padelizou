using Padelizou.Models;

namespace Padelizou.Services;

// IMPEDIMENTO MUDADO DEPOIS DO SORTEIO: TROCA SÓ OS JOGOS DESSA DUPLA (02/12/2026).
//
// 🗣️ Felipe: *"faça com que o sistema tente organizar para que ela encaixe no horario possivel
// trocando com algum outro sem impedimento, mas trocando apenas os jogos dessa dupla com um
// outro, sem trocar todos"*.
//
// Cada jogo da dupla que caiu dentro do impedimento troca DE VAGA com outro jogo — a mesma troca do
// botão "Trocar horários" da aba Jogos (Services/TrocaDeHorario: hora, quadra, clube e lugar na
// linha), só que escolhida aqui. Refazer a grade inteira mexeria no horário de quem já se
// organizou; isto mexe em dois jogos por vez.
//
// Um jogo serve de par quando:
//   - ainda não começou (Agendada, com hora);
//   - é da MESMA ETAPA: grupo com grupo (de qualquer categoria), ou mata-mata da mesma categoria
//     e da mesma fase — trocar grupo com quartas poria as quartas antes do grupo que as decide;
//   - tem a mesma duração (a vaga de um cabe o outro);
//   - cada categoria pode jogar no clube da vaga nova;
//   - ninguém dos dois jogos fica dentro de impedimento depois da troca;
//   - ninguém dos dois jogos fica em duas quadras ao mesmo tempo depois da troca.
// Entre os que servem, o mais perto do horário original — o jogo anda o mínimo.
//
// atalho: não olha concentração, descanso nem quadra presa à categoria — são preferências que a
// grade cede no aperto; o Conferir grade aponta se alguma ficou torta.
public static class TrocaPeloImpedimento
{
    public sealed record Resultado(List<(Partida Movido, Partida Par)> Trocas, List<Partida> SemTroca);

    public static Resultado Resolver(IReadOnlyList<Partida> jogos, int duplaId,
        IReadOnlyDictionary<int, (DateTime Inicio, DateTime Fim)[]> janelas,
        IReadOnlyDictionary<int, int[]> ocupantes, Func<Partida, TimeSpan> duracao, SedesDoTorneio? sedes = null)
    {
        var trocas = new List<(Partida, Partida)>();
        var semTroca = new List<Partida>();

        int[] Pessoas(int dupla) => ocupantes.TryGetValue(dupla, out var p) ? p : new[] { -dupla };
        IEnumerable<int> PessoasDo(Partida j) => Pessoas(j.Dupla1Id).Concat(Pessoas(j.Dupla2Id));

        bool Impedido(int dupla, DateTime quando) =>
            janelas.TryGetValue(dupla, out var js) && js.Any(x => quando >= x.Inicio && quando < x.Fim);
        bool JogoImpedido(Partida j, DateTime quando) => Impedido(j.Dupla1Id, quando) || Impedido(j.Dupla2Id, quando);

        static bool Mexivel(Partida j) => j.Status == "Agendada" && j.HorarioPrevisto != null;

        bool MesmaEtapa(Partida a, Partida b) =>
            FasesTorneio.EhFaseDeGrupos(a.Fase)
                ? FasesTorneio.EhFaseDeGrupos(b.Fase)
                : a.CategoriaId == b.CategoriaId && a.Fase == b.Fase;

        // As pessoas de `j` ficariam livres em `quando`, sem contar os dois jogos da troca?
        bool Livres(Partida j, DateTime quando, Partida a, Partida b)
        {
            var pessoas = PessoasDo(j).ToHashSet();
            var fim = quando + duracao(j);
            return !jogos.Any(o => !ReferenceEquals(o, a) && !ReferenceEquals(o, b)
                && o.HorarioPrevisto is DateTime h && h < fim && quando < h + duracao(o)
                && PessoasDo(o).Any(pessoas.Contains));
        }

        var daDupla = jogos
            .Where(j => (j.Dupla1Id == duplaId || j.Dupla2Id == duplaId) && Mexivel(j))
            .OrderBy(j => j.HorarioPrevisto)
            .ToList();

        foreach (var meu in daDupla)
        {
            var antes = meu.HorarioPrevisto!.Value;
            if (!JogoImpedido(meu, antes)) continue;

            var par = jogos
                .Where(o => !ReferenceEquals(o, meu) && Mexivel(o) && MesmaEtapa(meu, o)
                    && duracao(o) == duracao(meu)
                    && TrocaDeHorario.MotivoParaNaoTrocar(meu, o, meu.TorneioId ?? 0, sedes) == null)
                .Where(o => !JogoImpedido(meu, o.HorarioPrevisto!.Value) && !JogoImpedido(o, antes))
                .Where(o => Livres(meu, o.HorarioPrevisto!.Value, meu, o) && Livres(o, antes, meu, o))
                .OrderBy(o => Math.Abs((o.HorarioPrevisto!.Value - antes).Ticks))
                .FirstOrDefault();

            if (par == null)
            {
                semTroca.Add(meu);
                continue;
            }

            TrocaDeHorario.Trocar(meu, par);
            trocas.Add((meu, par));
        }

        return new Resultado(trocas, semTroca);
    }
}
