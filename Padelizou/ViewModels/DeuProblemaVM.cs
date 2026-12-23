using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.ViewModels;

public class DeuProblemaVM
{
    public required Torneio Torneio { get; init; }
    public DeuProblema.Opcao? Opcao { get; init; }      // nulo = a pergunta inicial
    public required List<Partida> Jogos { get; init; }
    public required List<string> Quadras { get; init; }
    public string? QuadraEscolhida { get; init; }
    public DeuProblema.PlanoDaQuadra? Plano { get; init; }      // só com a quadra escolhida
    public DateTime Agora { get; init; }
}
