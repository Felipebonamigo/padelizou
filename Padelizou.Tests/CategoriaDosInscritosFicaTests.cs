using Xunit;

namespace Padelizou.Tests;

// A CATEGORIA ESCOLHIDA NA ABA INSCRITOS SOBREVIVE AO RECARREGAR (02/12/2026). Achado testando no
// Chromium as ações do card "Alterar/excluir esta dupla" e do selo da camisa: todas são POST com
// redirect pra página do torneio, e a lista voltava pra "Todas as categorias" — o organizador
// mudava a camisa de um e precisava escolher a categoria de novo pra mudar a do próximo.
public class CategoriaDosInscritosFicaTests
{
    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Details.cshtml")));
    }

    [Fact]
    public void Escolher_a_categoria_guarda_e_a_pagina_volta_nela()
    {
        var t = Tela();
        int f = t.IndexOf("function mostrarCategoriaInscritos", StringComparison.Ordinal);
        var funcao = t.Substring(f, t.IndexOf("function toggleImpedimentosEdicao", f, StringComparison.Ordinal) - f);
        Assert.Contains("sessionStorage.setItem('pdz-categoria-inscritos:'", funcao);
        Assert.Contains("sessionStorage.getItem('pdz-categoria-inscritos:'", t);
    }
}
