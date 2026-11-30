using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Rafael, 29/11, print da chave da DTN Verde: "e aqui quem ganha é quem perde kkk" — o quadro
// punha quem VENCEU a final (6x2) embaixo de "Campeão". Na DTN quem leva é quem PERDE a final.
public class QuemLevaADtnNoQuadroTests
{
    private static Partida Final(string status = "Finalizada")
    {
        var d1 = new Dupla { Id = 1 };
        var d2 = new Dupla { Id = 2 };
        return new Partida { Fase = "Final", Status = status, Dupla1Id = 1, Dupla1 = d1, Dupla2Id = 2, Dupla2 = d2, VencedorId = 1 };
    }

    [Fact]
    public void Na_chave_comum_o_destaque_e_quem_venceu_a_final() =>
        Assert.Equal(1, ChaveDtn.QuemFechaAChave(Final(), invertida: false)?.Id);

    [Fact]
    public void Na_DTN_o_destaque_e_quem_perdeu_a_final() =>
        Assert.Equal(2, ChaveDtn.QuemFechaAChave(Final(), invertida: true)?.Id);

    [Fact]
    public void Final_por_acabar_nao_destaca_ninguem() =>
        Assert.Null(ChaveDtn.QuemFechaAChave(Final("AoVivo"), invertida: true));

    // 🗣️ Rafael, 30/11, print da Finalíssima: "só está finalíssima ainda marca o ganhador como
    // campeão". Na Finalíssima também quem perde é quem disputa o troféu DTN.
    [Theory]
    [InlineData(ChaveDtn.Dtn, true)]
    [InlineData(ChaveDtn.Finalissima, true)]
    [InlineData(null, false)]
    public void DTN_e_Finalissima_destacam_quem_perdeu(string? papel, bool invertido) =>
        Assert.Equal(invertido, ChaveDtn.QuadroInvertido(new Categoria { PapelDaChave = papel }));

    [Fact]
    public void O_quadro_usa_a_regra_e_escreve_DTN_na_chave_invertida()
    {
        var pasta = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(pasta, "Padelizou", "Views"))) pasta = Path.GetDirectoryName(pasta)!;
        var quadro = File.ReadAllText(Path.Combine(pasta, "Padelizou", "Views", "Torneios", "_ChaveDoMataMata.cshtml"));
        var details = File.ReadAllText(Path.Combine(pasta, "Padelizou", "Views", "Torneios", "Details.cshtml"));

        Assert.Contains("ChaveDtn.QuemFechaAChave(jogoFinal, invertida)", quadro);
        Assert.Contains("invertida ? \"Leva o DTN\" : \"Campeão\"", quadro);
        Assert.Contains("[\"ChaveInvertida\"] = Padelizou.Services.ChaveDtn.QuadroInvertido(categoria)", details);
    }
}
