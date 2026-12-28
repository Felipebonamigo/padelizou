using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 28/12/2026, print do "Nós registramos os resultados para você" na criação:
// "aqui tem que pôr, porque tem o deslocamento da equipe também". Sem custo até 25 km de
// Gravataí; acima disso, combinado à parte na confirmação do pedido.
public class DeslocamentoDaEquipeDoRegistroTests
{
    [Fact]
    public void A_regra_do_deslocamento_mora_na_configuracao()
    {
        var cfg = new RegistroResultadosSettings();
        Assert.Equal(25, cfg.DeslocamentoGratisAteKm);
        Assert.Equal("Gravataí", cfg.DeslocamentoAPartirDe);
        // 🗣️ Felipe, 28/12/2026: "acima de 25km cobra R$ 2 por km".
        Assert.Equal(2m, cfg.DeslocamentoPorKm);
    }

    [Theory]
    [InlineData("Create.cshtml")]
    [InlineData("Details.cshtml")]
    public void O_card_do_registro_avisa_o_deslocamento(string view)
    {
        var fonte = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Padelizou", "Views", "Torneios", view));
        var i = fonte.IndexOf("por jogo lançado", StringComparison.Ordinal);
        Assert.True(i > 0);
        var trecho = fonte.Substring(i, 2500);
        Assert.Contains("DeslocamentoGratisAteKm", trecho);
        Assert.Contains("DeslocamentoAPartirDe", trecho);
        Assert.Contains("DeslocamentoPorKm", trecho);
        Assert.DoesNotContain("combinado à parte", trecho);
    }
}
