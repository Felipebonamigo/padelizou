using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// CAMPANHA QUASE SOMA ZERO (09/12/2026). Análise de produção: em 5 torneios a campanha tirou −756 PDZ do
// sistema (224 penas × 21 bônus) — o jogador mediano afundava pro fundo da faixa sem ter piorado.
// 🗣️ Felipe escolheu a opção B: campeão +5, não saiu do grupo −2, caiu na estreia 0. Nos mesmos 5
// torneios a drenagem cairia pra −85.
public class CampanhaEquilibradaTests
{
    [Fact]
    public void Campeao_ganha_5()
    {
        var a = CampanhaNoPadelimetro.Ajuste(600, CampeoesDoTorneio.FaseDeCampeao, "Quartas de Final", "4ª Categoria Masculina");
        Assert.Equal(5, a!.Value.Delta);
    }

    [Fact]
    public void Quem_nao_saiu_do_grupo_perde_2()
    {
        var a = CampanhaNoPadelimetro.Ajuste(600, CampanhaNoPadelimetro.FicouNaChave, "Quartas de Final", "4ª Categoria Masculina");
        Assert.Equal(-2, a!.Value.Delta);
    }

    [Fact]
    public void Quem_caiu_na_estreia_do_mata_mata_nao_perde_nada()
    {
        Assert.Null(CampanhaNoPadelimetro.Ajuste(600, "Quartas de Final", "Quartas de Final", "4ª Categoria Masculina"));
    }
}
