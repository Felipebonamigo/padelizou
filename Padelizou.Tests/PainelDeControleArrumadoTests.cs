using Xunit;

namespace Padelizou.Tests;

// O PAINEL DE CONTROLE NA ORDEM DO USO (30/11/2026). 🗣️ Felipe, com o print da 3ª Etapa EPT:
//   - *"essa parte de cancelar torneio deve ir lá pra baixo, no final da página"*;
//   - *"o próxima edição só deve aparecer quando finalizar o torneio"*;
//   - *"os organizadores podem ficar minimizados"*;
//   - *"editar dados do torneio deve ficar no topo, junto com o 'encerrar inscrições' e com
//     'ocultar do público'"*.
public class PainelDeControleArrumadoTests
{
    private static string Painel()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var view = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Details.cshtml")));
        int i = view.IndexOf("id=\"admin\"", StringComparison.Ordinal);
        int j = view.IndexOf("id=\"pagamentos\"", i, StringComparison.Ordinal);
        Assert.True(i >= 0 && j > i);
        return view[i..j];
    }

    private static int Onde(string painel, string trecho)
    {
        int i = painel.IndexOf(trecho, StringComparison.Ordinal);
        Assert.True(i >= 0, $"não achei {trecho}");
        return i;
    }

    [Fact]
    public void Editar_e_ocultar_ficam_no_topo_logo_depois_do_status()
    {
        var p = Painel();
        int encerrar = Onde(p, "Encerrar Inscrições");
        int ocultar = Onde(p, "Ocultar do público");
        int editar = Onde(p, "Editar Dados do Torneio");
        int avaliacao = Onde(p, "ResumoDaEnquete");

        Assert.True(encerrar < ocultar && ocultar < avaliacao, "Ocultar do público tem que vir logo depois do status.");
        Assert.True(encerrar < editar && editar < avaliacao, "Editar dados tem que vir logo depois do status.");
    }

    [Fact]
    public void Cancelar_torneio_e_a_ultima_coisa_do_painel()
    {
        var p = Painel();
        Assert.True(Onde(p, "asp-action=\"CancelarTorneio\"") > Onde(p, "Gerenciar Inscritos"));
    }

    [Fact]
    public void Proxima_edicao_so_aparece_com_o_torneio_finalizado()
    {
        var p = Painel();
        int duplicar = Onde(p, "asp-action=\"Duplicar\"");
        int gate = p.LastIndexOf("@if (Model.Status == \"Finalizado\")", duplicar, StringComparison.Ordinal);
        Assert.True(gate >= 0 && duplicar - gate < 2000, "O card da próxima edição tem que estar dentro do @if de Finalizado.");
    }

    [Fact]
    public void Organizadores_vem_recolhido()
    {
        var p = Painel();
        int titulo = Onde(p, "Organizadores deste Torneio");
        int details = p.LastIndexOf("<details", titulo, StringComparison.Ordinal);
        Assert.True(details >= 0 && titulo - details < 300, "Organizadores tem que estar num <details>.");
        Assert.DoesNotContain(" open", p.Substring(details, p.IndexOf('>', details) - details));
    }
}
