using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 02/12/2026, com foto da tela: *"o botão de sortear as chaves não aparece no tema
// claro, somente quando passa o mouse por cima"*. Era `btn-outline-light` (texto e borda brancos)
// num painel de fundo claro — só o hover pintava o fundo e o texto aparecia.
public class BotaoSortearPagarDepoisVisivelTests
{
    [Fact]
    public void O_botao_nao_e_branco_sobre_fundo_claro()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var t = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Details.cshtml")));
        int f = t.IndexOf("asp-action=\"AdiarTaxaExterno\"", StringComparison.Ordinal);
        var form = t.Substring(f, t.IndexOf("</form>", f, StringComparison.Ordinal) - f);
        Assert.DoesNotContain("btn-outline-light", form);
    }
}
