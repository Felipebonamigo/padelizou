using System.Text.RegularExpressions;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — medido no Chromium com o site de verdade, a 360px (Galaxy A e S comuns):
//   • logado e com a seta de voltar, o menu caía pra 2ª linha: topo de 98px em vez de 59px;
//   • o selo do palpitômetro no perfil media 429px e a página inteira rolava de lado;
//   • as conquistas, em 4 colunas, partiam a palavra: "Explora/dor", "Campe/ão";
//   • com a letra do aparelho em 130%, "Esquerda | Direita | Ambos" vazava 82px no cadastro.
public class TelasCabemNoCelularEstreitoTests
{
    // Num flex que quebra linha, item só encolhe se a base dele não contar o conteúdo.
    [Fact]
    public void A_marca_cede_espaco_em_vez_de_empurrar_o_menu_pra_segunda_linha()
    {
        var recolhido = CssDoSite.Midia("@media (max-width: 1199.98px)");

        Assert.Equal("1 1 0", CssDoSite.Declaracao(recolhido, ".pdz-navbar .navbar-brand", "flex"));
        Assert.Equal("0", CssDoSite.Declaracao(recolhido, ".pdz-navbar .navbar-brand", "min-width"));
        Assert.Equal("max-content", CssDoSite.Declaracao(recolhido, ".pdz-navbar .navbar-brand", "max-width"));
    }

    // A faixa verde "Em testes" logo abaixo já diz o mesmo que o selo.
    [Fact]
    public void O_selo_beta_sai_da_barra_no_celular_estreito() =>
        Assert.Equal("none", CssDoSite.Declaracao(CssDoSite.Midia("@media (max-width: 374.98px)"), ".pdz-navbar .pdz-selo-beta", "display"));

    [Theory]
    [InlineData("no palpitômetro ·")]
    [InlineData("desafio(s) ·")]
    public void Selo_comprido_do_perfil_quebra_linha(string trecho)
    {
        var view = CssDoSite.View("Jogadores", "Perfil.cshtml");
        int i = view.IndexOf(trecho, StringComparison.Ordinal);
        Assert.True(i > 0, $"Não achei `{trecho}` no perfil.");
        var selo = view[view.LastIndexOf("<span class=\"badge", i, StringComparison.Ordinal)..i];
        Assert.Contains("text-wrap", selo[..selo.IndexOf('>')]);
    }

    [Fact]
    public void Conquista_nao_parte_a_palavra()
    {
        Assert.Contains("pdz-conquistas", CssDoSite.View("Jogadores", "Perfil.cshtml"));

        var medida = CssDoSite.Declaracao(CssDoSite.Css, ".pdz-conquistas > *", "flex") ?? "";
        var largura = Regex.Match(medida, @"(\d+(?:\.\d+)?)rem");
        Assert.True(largura.Success, "`.pdz-conquistas` precisa de largura em rem (acompanha a letra do aparelho).");
        // "Heptacampeão" é o nome mais comprido: 5,3rem na letra do cartão, mais .5rem de respiro.
        Assert.True(double.Parse(largura.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) >= 5.8, medida);
        Assert.Equal("normal", CssDoSite.Declaracao(CssDoSite.Css, ".pdz-conquista-nome", "overflow-wrap"));
    }

    [Fact]
    public void Grupo_de_botoes_largo_quebra_linha_quando_a_letra_cresce() =>
        Assert.Equal("wrap", CssDoSite.Declaracao(CssDoSite.Css, ".btn-group.w-100", "flex-wrap"));
}
