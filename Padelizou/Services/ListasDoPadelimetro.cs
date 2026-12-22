using Padelizou.ViewModels;

namespace Padelizou.Services;

// AS QUATRO LISTAS DA ABA PADELÍMETRO (09/12/2026). 🗣️ Felipe: *"pode fazer todos"*, sobre a análise
// de produção: 25 dos 30 primeiros do "Brasil todo" tinham menos de 10 jogos (o topo decidido por um
// fim de semana), e a escala feminina — mais baixa por desenho (RANKING.md) — deixava todas as
// mulheres no fim da lista.
//
// - Masculino/feminino pela ESCADA do rótulo (`FaixaEscada`), a mesma que pinta "4ª fem" na coluna
//   Faixa. Sem escada conhecida → masculina, o mesmo padrão de `FaixasDePadelimetro.FaixaDoJogador`.
// - Tabela OFICIAL (com posição) só com quem saiu da calibração; os outros vão pra lista de baixo,
//   na mesma ordem. Nenhum número muda: é só onde cada um aparece.
public static class ListasDoPadelimetro
{
    public sealed record Listas(
        List<PadelimetroLinhaVM> Masculino, List<PadelimetroLinhaVM> MasculinoCalibrando,
        List<PadelimetroLinhaVM> Feminino, List<PadelimetroLinhaVM> FemininoCalibrando);

    public static Listas Separar(IEnumerable<PadelimetroLinhaVM> todas)
    {
        var lista = todas.ToList();
        bool Fem(PadelimetroLinhaVM l) => l.FaixaEscada == "feminina";
        bool Oficial(PadelimetroLinhaVM l) => !Padelimetro.EmCalibracao(l.Jogos);
        return new Listas(
            lista.Where(l => !Fem(l) && Oficial(l)).ToList(),
            lista.Where(l => !Fem(l) && !Oficial(l)).ToList(),
            lista.Where(l => Fem(l) && Oficial(l)).ToList(),
            lista.Where(l => Fem(l) && !Oficial(l)).ToList());
    }
}
