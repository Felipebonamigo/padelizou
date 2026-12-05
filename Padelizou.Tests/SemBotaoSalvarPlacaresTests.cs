using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 05/12/2026, print da aba Ao Vivo do EPT: *"acho que não tem por que ter o 'salvar
// placares' lá em cima, se ele já salva quando altera"*. O −/+ grava a cada toque e digitar grava
// ao sair do campo (wwwroot/js/placar-ao-vivo.js); falha de rede volta pra fila e sai no toque
// seguinte, com o "não salvou — toque de novo" no card. O formulário FICA: os campos dos cards se
// ligam a ele por `form="pdzPlacaresAoVivo"` e o envio por fetch usa a ação dele.
public class SemBotaoSalvarPlacaresTests
{
    [Fact]
    public void A_aba_ao_vivo_nao_tem_mais_o_botao_e_o_formulario_continua()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var t = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "_JogosDoTorneio.cshtml")));
        Assert.DoesNotContain("Salvar placares", t);
        Assert.DoesNotContain("form=\"pdzPlacaresAoVivo\" class=\"btn", t);
        Assert.Contains("id=\"pdzPlacaresAoVivo\"", t);
    }
}
