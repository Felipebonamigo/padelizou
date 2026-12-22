using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Padelizou.Controllers;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 22/12/2026: *"na parte de torneios, vamos criar um botão, como funciona, explicando
// como funciona cada etapa do torneio, sem os valores exatos"*.
public class ComoFuncionaOTorneioTests
{
    private static string Fonte(params string[] caminho)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var raiz = dir?.FullName ?? throw new DirectoryNotFoundException();
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine([raiz, "Padelizou", .. caminho])));
    }

    // Quem ainda não tem conta é justamente quem mais precisa da explicação.
    [Fact]
    public void A_pagina_abre_sem_login()
    {
        var acao = typeof(TorneiosController).GetMethod("ComoFunciona");
        Assert.NotNull(acao);
        Assert.Null(acao.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(typeof(TorneiosController).GetCustomAttribute<AuthorizeAttribute>());
    }

    [Theory]
    [InlineData("Index.cshtml")]
    [InlineData("Create.cshtml")]
    public void O_botao_esta_na_lista_e_na_criacao(string tela)
        => Assert.Contains("asp-action=\"ComoFunciona\"", Fonte("Views", "Torneios", tela));

    // Na criação ele abre em outra aba: na mesma, levaria embora o formulário já preenchido.
    [Fact]
    public void Na_criacao_o_link_nao_perde_o_formulario()
        => Assert.Matches("asp-action=\"ComoFunciona\"[^>]*target=\"_blank\"", Fonte("Views", "Torneios", "Create.cshtml"));

    [Theory]
    [InlineData("criar")]
    [InlineData("inscricoes")]
    [InlineData("sorteio")]
    [InlineData("placar")]
    [InlineData("aovivo")]
    [InlineData("final")]
    public void Cada_etapa_existe_e_o_indice_leva_ate_ela(string etapa)
    {
        var pagina = Fonte("Views", "Torneios", "ComoFunciona.cshtml");
        Assert.Contains($"id=\"{etapa}\"", pagina);
        Assert.Contains($"href=\"#{etapa}\"", pagina);
    }

    [Fact]
    public void Fala_do_youtube_e_nao_diz_valor_nenhum()
    {
        var pagina = Fonte("Views", "Torneios", "ComoFunciona.cshtml");
        Assert.Contains("YouTube", pagina);
        var texto = Regex.Replace(Regex.Replace(pagina, "<style>.*?</style>", "", RegexOptions.Singleline), "<[^>]+>", " ");
        Assert.DoesNotContain("R$", texto);
        Assert.DoesNotMatch(@"\d\s*%", texto);
        Assert.DoesNotContain("Taxa", texto, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void O_buscador_encontra_a_pagina()
        => Assert.Contains("\"/Torneios/ComoFunciona\"", Fonte("Controllers", "SitemapController.cs"));
}
