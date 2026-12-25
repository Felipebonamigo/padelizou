using System.Text.RegularExpressions;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — nenhuma das páginas públicas tinha `<h1>` (o título principal era h2 ou h3), e o
// Google e o leitor de tela usam o h1 pra saber do que a página trata. Os seletores do ranking,
// dos professores e dos inscritos eram anunciados só como "lista", sem dizer de quê.
public class TituloENomeDosCamposTests
{
    [Theory]
    [InlineData("Torneios", "Index.cshtml")]
    [InlineData("Torneios", "Details.cshtml")]
    [InlineData("Jogadores", "Ranking.cshtml")]
    [InlineData("Jogadores", "Perfil.cshtml")]
    [InlineData("Professores", "Index.cshtml")]
    [InlineData("Professores", "Perfil.cshtml")]
    [InlineData("Auth", "Login.cshtml")]
    [InlineData("Auth", "Cadastro.cshtml")]
    public void Pagina_publica_tem_um_titulo_principal(string pasta, string arquivo)
    {
        var view = CssDoSite.SemComentarioDeView(CssDoSite.View(pasta, arquivo));
        Assert.Equal(1, Regex.Count(view, @"<h1\b"));
    }

    [Theory]
    [InlineData("Jogadores", "Ranking.cshtml")]
    [InlineData("Professores", "Index.cshtml")]
    [InlineData("Auth", "_PreferenciasFields.cshtml")]
    public void Todo_seletor_diz_o_que_escolhe(string pasta, string arquivo)
    {
        var view = CssDoSite.SemComentarioDeView(CssDoSite.View(pasta, arquivo));
        foreach (Match m in Regex.Matches(view, @"<select\b[^>]*>"))
        {
            var id = Regex.Match(m.Value, @"\bid=""([^""]+)""").Groups[1].Value;
            Assert.True(m.Value.Contains("aria-label=") || (id != "" && view.Contains($"for=\"{id}\"")),
                $"{arquivo}: {m.Value[..Math.Min(90, m.Value.Length)]}");
        }
    }

    [Fact]
    public void Seletor_de_categoria_dos_inscritos_tem_nome() =>
        Assert.Matches(@"<select id=""seletorCategoriaInscritos""[^>]*aria-label=", CssDoSite.View("Torneios", "Details.cshtml"));

    [Fact]
    public void Foto_do_perfil_tem_descricao_e_campo_da_foto_tem_rotulo()
    {
        Assert.Matches(@"class=""rounded-circle shadow""[^>]*alt=|alt=[^>]*class=""rounded-circle shadow""", CssDoSite.View("Jogadores", "Perfil.cshtml"));
        Assert.Matches(@"<label[^>]*for=""fotoDoCadastro""", CssDoSite.View("Auth", "Cadastro.cshtml"));
    }
}
