using Padelizou.Models;

namespace Padelizou.Services;

// O SORTEIO NÃO PÕE NO MESMO GRUPO DUAS DUPLAS SEM HORÁRIO EM COMUM (03/12/2026).
//
// 🗣️ Felipe, no torneio 32: *"eu havia solicitado para evitar os impedimentos, como critério, por
// que manteve impedimentos mesmo após o sorteio?"*; aprovando a proposta: *"ok, faça essa
// proposta, e deixe pronto para os próximos"*.
//
// 🕳️ O sorteio monta os grupos SÓ pelo ranking, por faixas (ChaveDaCategoria). Na 5ª Masculina
// do 32 isso pôs no mesmo grupo a 1091 (impedimento na sexta) e a 1122 (não pode o sábado
// inteiro): os grupos acabam antes do mata-mata de sábado à noite, então aquele jogo tinha ZERO
// horários possíveis. Nenhuma grade resolve isso — o motor só escolhe horário, e furou o
// impedimento como o Felipe tinha mandado ("a ordem vale mais que o impedimento"). Trocar a 1122
// com QUALQUER dupla da mesma faixa de outro grupo resolvia.
//
// A REGRA: depois de montar os grupos por faixa, cada par de duplas do grupo precisa de pelo
// menos um horário da fase de grupos em que as duas podem jogar. Se não tem, uma delas troca de
// lugar com a dupla da MESMA POSIÇÃO (= mesma faixa de ranking) de outro grupo. O cabeça
// (posição 0) nunca sai do lugar, então os cabeças continuam separados e os grupos equilibrados.
// Sem troca que resolva, o par volta pra tela avisar antes de publicar.
//
// ⚠️ O PESO: impedimento (a promessa paga) pesa muito mais que o pedido de concentração ("os 2
// jogos na sexta", "pode jogar entre" — o favor). Uma troca nunca troca um impedimento por um
// pedido: ela só acontece se a soma dos pesos dos dois grupos cair.
public static class GruposSemConflito
{
    // Nenhum horário da fase de grupos serve às duas sem furar impedimento.
    public const int SemHorario = 100;

    // Há horário sem impedimento, mas nenhum que respeite também o pedido de concentração.
    public const int ForaDoPedido = 1;

    public sealed record Resultado(List<(Dupla Saiu, Dupla Entrou)> Trocas, List<(Dupla A, Dupla B)> SemHorarioComum);

    /// <summary>
    /// Os horários em que a fase de grupos pode acontecer: do primeiro horário do torneio até onde
    /// os grupos podem ir sem tirar a vaga do mata-mata — as vagas do torneio inteiro menos
    /// <paramref name="vagasDoMataMata"/>. Nulo quando não dá pra saber (sem último dia).
    /// </summary>
    // ⚠️ NÃO É "ATÉ ONDE OS GRUPOS VÃO", É "ATÉ ONDE ELES PODEM IR". Num torneio folgado os grupos
    // acabam cedo, mas a grade estica o grupo de quem tem impedimento pro horário que serve (ver
    // VagasDaGrade.AlcanceNecessario). O limite de verdade é o mata-mata: ele precisa das últimas
    // vagas. No 32: 90 vagas − 36 do mata-mata = 54 → sábado 20:30, sem o domingo — exatamente o
    // que tornava 1091 × 1122 impossível.
    //
    // atalho: conta vagas, não a fila do mata-mata (a final espera a semi). Erra pro lado
    // folgado — pode achar horário que a grade não vai usar —, nunca acusa par que tem solução.
    public static List<DateTime>? HorariosDaFaseDeGrupos(Torneio torneio, int vagasDoMataMata, SedesDoTorneio? sedes)
    {
        if (torneio.DataInicio == null || torneio.DataFim == null) return null;
        var calendario = HorarioDoDia.Do(torneio);
        if (calendario.UltimoInicio == null) return null;

        int quadras = Math.Max(torneio.QuantidadeQuadras, 1);
        int duracao = VagasDaGrade.Duracao(torneio);
        int dias = Math.Max(1, (torneio.DataFim.Value.Date - torneio.AberturaDaGrade.Date).Days + 1);
        int teto = quadras * (24 * 60 / duracao + 1) * dias;

        // Cada horário rende uma vaga por quadra ABERTA naquele instante (as sedes abrem e fecham).
        var porHorario = calendario.Horarios(torneio.AberturaDaGrade, quadras, duracao, teto)
            .Distinct()
            .Select(h => (Horario: h, Vagas: Math.Min(sedes?.QuadrasAbertasEm(h) ?? quadras, quadras)))
            .Where(x => x.Vagas > 0)
            .ToList();

        int dosGrupos = porHorario.Sum(x => x.Vagas) - Math.Max(vagasDoMataMata, 0);
        if (dosGrupos <= 0) return null;

        var horarios = new List<DateTime>();
        int somadas = 0;
        foreach (var (horario, vagas) in porHorario)
        {
            if (somadas >= dosGrupos) break;
            horarios.Add(horario);
            somadas += vagas;
        }
        return horarios;
    }

    /// <summary>
    /// O peso de pôr duas duplas no mesmo grupo: <see cref="SemHorario"/>,
    /// <see cref="ForaDoPedido"/> ou 0. Lê as MESMAS janelas que a grade lê
    /// (<see cref="JanelasDeImpedimento"/> e <see cref="ConcentracaoDeJogos"/>).
    /// </summary>
    public static Func<Dupla, Dupla, int> Custo(Torneio torneio, IReadOnlyList<DateTime> horarios)
    {
        var cache = new Dictionary<Dupla, (HashSet<DateTime> SemImpedimento, HashSet<DateTime> NoPedido)>(
            ReferenceEqualityComparer.Instance);

        (HashSet<DateTime> SemImpedimento, HashSet<DateTime> NoPedido) Livres(Dupla dupla)
        {
            if (cache.TryGetValue(dupla, out var pronto)) return pronto;

            var impedido = JanelasDeImpedimento.Da(torneio, dupla).ToList();
            var foraDoPedido = ConcentracaoDeJogos.Da(torneio, dupla).ToList();
            static bool Dentro(List<(DateTime Inicio, DateTime Fim)> janelas, DateTime h) =>
                janelas.Any(j => j.Inicio <= h && h < j.Fim);

            var semImpedimento = horarios.Where(h => !Dentro(impedido, h)).ToHashSet();
            var noPedido = semImpedimento.Where(h => !Dentro(foraDoPedido, h)).ToHashSet();
            return cache[dupla] = (semImpedimento, noPedido);
        }

        return (a, b) =>
        {
            var (semA, pedidoA) = Livres(a);
            var (semB, pedidoB) = Livres(b);
            if (!semA.Overlaps(semB)) return SemHorario;
            if (!pedidoA.Overlaps(pedidoB)) return ForaDoPedido;
            return 0;
        };
    }

    /// <summary>
    /// Troca duplas de grupo, sempre na mesma posição (mesma faixa) e nunca o cabeça, enquanto
    /// isso baixar o peso. Mexe em <paramref name="grupos"/>. Os grupos antes de
    /// <paramref name="primeiroGrupoPorFaixa"/> (os de 2 só com cabeças) ficam de fora.
    /// </summary>
    public static Resultado Ajustar(List<List<Dupla>> grupos, int primeiroGrupoPorFaixa, Func<Dupla, Dupla, int> custo)
    {
        int Peso(List<Dupla> grupo)
        {
            int soma = 0;
            for (int i = 0; i < grupo.Count; i++)
                for (int j = i + 1; j < grupo.Count; j++)
                    soma += custo(grupo[i], grupo[j]);
            return soma;
        }

        void Trocar(int g1, int g2, int k) => (grupos[g1][k], grupos[g2][k]) = (grupos[g2][k], grupos[g1][k]);

        var trocas = new List<(Dupla Saiu, Dupla Entrou)>();

        // A melhor troca de cada vez, até nenhuma ajudar. A ordem de busca é fixa (grupo, posição,
        // grupo), então o mesmo sorteio dá o mesmo ajuste. O teto é só uma trava: cada troca baixa
        // o peso, que é finito.
        for (int volta = 0; volta < 100; volta++)
        {
            int melhorGanho = 0;
            (int G1, int G2, int K)? melhor = null;

            for (int g1 = primeiroGrupoPorFaixa; g1 < grupos.Count; g1++)
            {
                int pesoG1 = Peso(grupos[g1]);
                if (pesoG1 == 0) continue;            // só mexe a partir de um grupo com problema

                for (int k = 1; k < grupos[g1].Count; k++)
                {
                    for (int g2 = primeiroGrupoPorFaixa; g2 < grupos.Count; g2++)
                    {
                        if (g2 == g1 || k >= grupos[g2].Count) continue;

                        int antes = pesoG1 + Peso(grupos[g2]);
                        Trocar(g1, g2, k);
                        int depois = Peso(grupos[g1]) + Peso(grupos[g2]);
                        Trocar(g1, g2, k);

                        if (antes - depois > melhorGanho)
                        {
                            melhorGanho = antes - depois;
                            melhor = (g1, g2, k);
                        }
                    }
                }
            }

            if (melhor is not { } m) break;
            trocas.Add((grupos[m.G1][m.K], grupos[m.G2][m.K]));
            Trocar(m.G1, m.G2, m.K);
        }

        var semHorario = new List<(Dupla A, Dupla B)>();
        foreach (var grupo in grupos)
            for (int i = 0; i < grupo.Count; i++)
                for (int j = i + 1; j < grupo.Count; j++)
                    if (custo(grupo[i], grupo[j]) >= SemHorario) semHorario.Add((grupo[i], grupo[j]));

        return new Resultado(trocas, semHorario);
    }
}
