using System.Text.RegularExpressions;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — raio-x do sistema no celular (Chromium + axe): "Esqueci minha senha", "Termos de
// Uso" e todo link sem classe sumiam no tema escuro (contraste 1,65), e "Nunca jogou padel?"
// sumia no topo da home nos DOIS temas.
//
// Causa: `a { color: var(--pdz-navy-600) }` fixava o azul-marinho, e a cor de link do tema
// escuro (`--bs-link-color`) existia sem ninguém ler. Mesmo tipo de regra única fazia as
// etiquetas amarelas ("Campeão") ficarem com letra clara: `.text-dark` virava claro no escuro
// sem olhar que o amarelo NÃO muda com o tema.
//
// 4,5 é o mínimo da WCAG AA pra texto normal.
public class LegibilidadeNosDoisTemasTests
{
    private const double Minimo = 4.5;

    public static TheoryData<string, bool> TextosQueMudamComOTema()
    {
        var casos = new TheoryData<string, bool>();
        foreach (var seletor in new[] { "a", ".text-muted", ".text-primary", ".text-success", ".text-danger", ".text-secondary" })
        {
            casos.Add(seletor, false);
            casos.Add(seletor, true);
        }
        return casos;
    }

    // As utilitárias do Bootstrap que o site.css não redefinir continuam com a cor dele.
    private static readonly Dictionary<string, string> DoBootstrap = new()
    {
        [".text-success"] = "#198754",
        [".text-danger"] = "#dc3545",
        [".text-secondary"] = "#6c757d",
    };

    [Theory]
    [MemberData(nameof(TextosQueMudamComOTema))]
    public void Texto_se_le_no_cartao_dos_dois_temas(string seletor, bool escuro)
    {
        var cor = CorDoSeletor(seletor, escuro);

        foreach (var fundo in new[] { "var(--pdz-surface)", "var(--pdz-surface-alt)" })
        {
            var contraste = CssDoSite.Contraste(cor, CssDoSite.Resolver(fundo, escuro));
            Assert.True(contraste >= Minimo,
                $"`{seletor}` ({cor}) sobre {fundo} no tema {(escuro ? "escuro" : "claro")}: contraste {contraste:0.00}, mínimo {Minimo}.");
        }
    }

    // A faixa da home é escura nos dois temas: o link dela não pode usar a cor de link da página.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Link_na_faixa_da_home_se_le(bool escuro)
    {
        var cor = CssDoSite.Declaracao(CssDoSite.Css, ".pdz-hero a:not(.btn)", "color");
        Assert.True(cor != null, "Falta a cor do link dentro de `.pdz-hero`: ele herda a cor de link da página e some no azul.");

        foreach (var fundo in new[] { "#1C2742", "#29396a" }) // as pontas do degradê da faixa
            Assert.True(CssDoSite.Contraste(CssDoSite.Resolver(cor!, escuro), fundo) >= Minimo, $"{cor} sobre {fundo}");
    }

    // Amarelo e azul-claro são os mesmos nos dois temas — a letra em cima deles é escura nos dois.
    [Theory]
    [InlineData(".bg-warning", "#ffc107")]
    [InlineData(".bg-info", "#0dcaf0")]
    public void Etiqueta_de_fundo_claro_fixo_mantem_a_letra_escura_no_tema_escuro(string fundo, string corDoFundo)
    {
        var regra = Regex.Matches(CssDoSite.Css, @"([^{}]+)\{([^}]*)\}")
            .Where(m => m.Groups[1].Value.Contains("data-bs-theme=\"dark\"") && m.Groups[1].Value.Contains(".text-dark")
                        && m.Groups[1].Value.Contains(fundo))
            .Select(m => Regex.Match(m.Groups[2].Value, @"(?<![\w-])color\s*:\s*([^;!]+)"))
            .LastOrDefault(m => m.Success);

        Assert.True(regra != null, $"No tema escuro, `{fundo}.text-dark` fica com letra clara sobre fundo claro.");
        Assert.True(CssDoSite.Contraste(CssDoSite.Resolver(regra!.Groups[1].Value, escuro: true), corDoFundo) >= Minimo);
    }

    // O bronze do 3º lugar: letra branca dava 3,14.
    [Theory]
    [InlineData("Jogadores", "Ranking.cshtml")]
    [InlineData("Jogadores", "_TabelaRankingAmericano.cshtml")]
    [InlineData("Jogadores", "_TrofeusDoAmericano.cshtml")]
    public void Selo_do_terceiro_lugar_nao_usa_letra_branca(string pasta, string arquivo) =>
        Assert.DoesNotContain("background:#cd7f32;color:#fff", CssDoSite.View(pasta, arquivo));

    // "a partir de R$ 100" saía em verde-limão sobre branco: 1,69. O verde da marca como LETRA só
    // serve em faixa escura fixa; em cartão e página a letra verde é `--pdz-verde-texto`.
    [Fact]
    public void Verde_limao_como_letra_so_em_faixa_escura()
    {
        // As telas que têm a faixa azul-marinho. Entrar aqui exige olhar o fundo do elemento.
        string[] comFaixaEscura =
        [
            "Auth/Perfil.cshtml:2", "Home/Index.cshtml:2", "Professores/Perfil.cshtml:1", "Torneios/Details.cshtml:2",
            "Torneios/Mvp.cshtml:2", "Shared/_RankingDePalpiteiros.cshtml:2", "MarcarJogo/Index.cshtml:1",
        ];

        var achadas = CssDoSite.TodasAsViews()
            .Select(arquivo => (Nome: Path.GetRelativePath(Path.Combine(CssDoSite.PastaWeb, "Views"), arquivo).Replace('\\', '/'),
                                Quantas: Regex.Count(CssDoSite.SemComentarioDeView(File.ReadAllText(arquivo)),
                                    @"<(?!i\b)[a-z]\w*\b(?:[^>""]|""[^""]*"")*""[^""]*(?<![-\w])color:\s*var\(--(?:padel-green|pdz-lime)\)")))
            .Where(x => x.Quantas > 0)
            .Select(x => $"{x.Nome}:{x.Quantas}")
            .Order(StringComparer.Ordinal);

        Assert.Equal(comFaixaEscura.Order(StringComparer.Ordinal), achadas);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void O_verde_de_letra_se_le_nos_dois_temas(bool escuro)
    {
        foreach (var fundo in new[] { "var(--pdz-surface)", "var(--pdz-surface-alt)" })
            Assert.True(CssDoSite.Contraste(CssDoSite.Resolver("var(--pdz-verde-texto)", escuro), CssDoSite.Resolver(fundo, escuro)) >= Minimo, fundo);
    }

    private static string CorDoSeletor(string seletor, bool escuro)
    {
        var cor = (escuro ? CssDoSite.Declaracao(CssDoSite.Css, ":root[data-bs-theme=\"dark\"] " + seletor, "color") : null)
            ?? CssDoSite.Declaracao(CssDoSite.Css, seletor, "color")
            ?? DoBootstrap[seletor];
        return CssDoSite.Resolver(cor, escuro);
    }
}
