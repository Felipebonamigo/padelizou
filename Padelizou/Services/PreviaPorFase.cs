using Padelizou.Models;

namespace Padelizou.Services;

// EM QUE DIA E HORA CAI CADA FASE DE CADA CATEGORIA — ANTES DO SORTEIO (30/11/2026).
//
// 🗣️ Mila (Er Padel): *"na 4ª categoria, como tem 16 duplas vai ter oitavas — se as oitavas vão
// ser no sábado à noite ou vai cair domingo de manhã"*. O Planejamento respondia quantos jogos
// cabem por DIA (PlanejamentoDeQuadras); a pergunta dela é por FASE.
//
// ⚠️ NENHUMA CONTA DE GRADE AQUI. Os jogos são FICTÍCIOS (duplas e pessoas inventadas, com o
// tamanho real de cada categoria) e quem decide a hora é o MESMO encaixe do sorteio
// (LevasDaGrade.Encaixar): ordem das fases do torneio inteiro, barreira de posto, piso da
// categoria, intercalação dos grupos. Uma conta paralela já mentiu nesta tela uma vez (ver o
// cabeçalho de PrevisaoDoTorneio).
//
// O que ela NÃO enxerga, e a tela diz: impedimento de horário e concentração das duplas (ainda
// não há quem joga com quem), torneio em dois clubes e categoria de TIMES (fora da prévia).
// atalho: só com os horários GRAVADOS do torneio, não com os botões girados na simulação.
public static class PreviaPorFase
{
    public const string Grupos = "Grupos";

    // SemHorario: quantos jogos da fase o encaixe não conseguiu pôr na grade (não cabem).
    public sealed record Linha(string Categoria, string Fase, int Jogos, DateTime? De, DateTime? Ate, int SemHorario = 0);

    public static List<Linha> Montar(Torneio torneio, IReadOnlyList<string> quadras, SedesDoTorneio? sedes = null)
    {
        var jogos = new List<Partida>();
        var ocupantes = new Dictionary<int, int[]>();
        int proximaDupla = 1, proximaPessoa = 1, proximoJogo = 1;

        int NovaDupla()
        {
            int id = proximaDupla++;
            ocupantes[id] = new[] { proximaPessoa++, proximaPessoa++ };
            return id;
        }

        void Jogo(Categoria c, string fase, int d1, int d2) => jogos.Add(new Partida
        {
            Id = proximoJogo, Codigo = $"P{proximoJogo++:0000}", TorneioId = torneio.Id,
            Status = "Agendada", Fase = fase, CategoriaId = c.Id,
            Dupla1Id = d1, Dupla2Id = d2,
        });

        // O mata-mata a partir do quadro: a primeira fase tem só os jogos que não são bye, as
        // seguintes são o quadro inteiro. Os lados de cada jogo são duplas NOVAS — ainda não se
        // sabe quem passa, e o piso da categoria (LevasDaGrade.PisoDaCategoria) já segura cada
        // fase atrás da anterior.
        void MataMata(Categoria c, int classificados)
        {
            if (classificados < 2) return;
            int quadro = ChaveamentoMataMata.MenorPotenciaDe2APartirDe(classificados);
            int naPrimeira = classificados - quadro / 2;
            for (; quadro >= 2; quadro /= 2, naPrimeira = quadro / 2)
                for (int i = 0; i < naPrimeira; i++)
                    Jogo(c, ChaveamentoMataMata.NomeFase(quadro), NovaDupla(), NovaDupla());
        }

        foreach (var c in torneio.Categorias.Where(c => !c.DeTimes).OrderBy(c => c.Id))
        {
            int duplas = c.Duplas.Count(d => !ForaDoSorteio.FicaDeFora(d));
            if (duplas < 2) continue;

            if (c.ChaveDireta)
            {
                MataMata(c, duplas);
                continue;
            }

            // Os tamanhos dos grupos pela MESMA régua da previsão e do sorteio: grupos pedidos
            // pelo organizador (SorteioDosGrupos) ou a de sempre, de 3 com o resto em grupos de 2.
            var tamanhos = c.TodosContraTodos
                ? new List<int> { duplas }
                : c.QuantidadeGrupos is int pedidos && SorteioDosGrupos.Valido(pedidos, duplas)
                ? SorteioDosGrupos.EmGrupos(Enumerable.Range(0, duplas).ToList(), pedidos).Select(g => g.Count).ToList()
                : TamanhosPadrao(duplas);

            int vagas = ClassificacaoDeGrupos.VagasPorGrupo(c), classificados = 0;
            for (int g = 0; g < tamanhos.Count; g++)
            {
                var doGrupo = Enumerable.Range(0, tamanhos[g]).Select(_ => NovaDupla()).ToList();
                for (int a = 0; a < doGrupo.Count; a++)
                    for (int b = a + 1; b < doGrupo.Count; b++)
                        Jogo(c, $"Grupo {(char)('A' + g)}", doGrupo[a], doGrupo[b]);
                classificados += Math.Min(vagas, tamanhos[g]);
            }
            if (!c.TodosContraTodos) MataMata(c, classificados);
        }

        if (jogos.Count == 0) return new List<Linha>();

        // ⚠️ SEM a navegação `Categoria` nos jogos fictícios: com ela, uma categoria rastreada pelo
        // EF poderia adotá-los e um SaveChanges no mesmo pedido os gravaria. Só o Id, e o nome daqui.
        var nomes = torneio.Categorias.ToDictionary(c => c.Id, c => c.Nome);

        LevasDaGrade.Encaixar(torneio, jogos, torneio.AberturaDaGrade, Array.Empty<Partida>(),
            // As SEDES vão junto (02/12/2026): sem elas a prévia abria as quadras o dia inteiro e
            // encaixava jogo no domingo depois das 19h40, com o "Faltam 4 jogos" logo acima.
            new LevasDaGrade.Restricoes(ocupantes, quadras, Sedes: sedes));

        return jogos
            .GroupBy(j => (j.CategoriaId, Fase: FasesTorneio.EhFaseDeGrupos(j.Fase) ? Grupos : j.Fase ?? ""))
            .OrderBy(g => g.Key.CategoriaId)
            .ThenBy(g => g.Key.Fase == Grupos ? -1 : OrdemDasFases.Posto(g.Key.Fase))
            .Select(g => new Linha(nomes[g.Key.CategoriaId], g.Key.Fase, g.Count(),
                g.Min(j => j.HorarioPrevisto), g.Max(j => j.HorarioPrevisto),
                g.Count(j => j.HorarioPrevisto == null)))
            .ToList();
    }

    // 2 duplas: um grupo só. Senão grupos de 3, e o resto (1 ou 2) vira grupos de 2 — a régua de
    // PrevisaoDoTorneio.FaseDeGrupos, que espelha o GerarChaves.
    private static List<int> TamanhosPadrao(int duplas)
    {
        if (duplas < 3) return new List<int> { duplas };
        int deDois = (duplas % 3) switch { 1 => 2, 2 => 1, _ => 0 };
        return Enumerable.Repeat(2, deDois).Concat(Enumerable.Repeat(3, (duplas - deDois * 2) / 3)).ToList();
    }
}
