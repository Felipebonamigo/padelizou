using System.Globalization;
using System.Text.RegularExpressions;

namespace Padelizou.Tests;

// O site.css e as views lidos como texto, pros testes de guarda de tela. Junta o que cada teste
// vinha copiando (achar a pasta do projeto, tirar comentário, resolver var(), contraste WCAG).
internal static class CssDoSite
{
    public static string PastaWeb { get; } = AcharPastaWeb();

    public static string Css { get; } = SemComentario(File.ReadAllText(Path.Combine(PastaWeb, "wwwroot", "css", "site.css")));

    public static string View(params string[] caminho) =>
        File.ReadAllText(Path.Combine(PastaWeb, "Views", Path.Combine(caminho)));

    public static IEnumerable<string> TodasAsViews() =>
        Directory.EnumerateFiles(Path.Combine(PastaWeb, "Views"), "*.cshtml", SearchOption.AllDirectories);

    // Razor e HTML comentados não chegam na tela: contam como se não existissem. As quebras de
    // linha ficam, pra mensagem de erro apontar a linha certa.
    public static string SemComentarioDeView(string razor)
    {
        static string SoAsLinhas(Match m) => new('\n', m.Value.Count(c => c == '\n'));
        razor = Regex.Replace(razor, @"@\*.*?\*@", SoAsLinhas, RegexOptions.Singleline);
        return Regex.Replace(razor, "<!--.*?-->", SoAsLinhas, RegexOptions.Singleline);
    }

    // A última declaração vence, como na cascata. Só casa o seletor sozinho no começo da linha.
    public static string? Declaracao(string css, string seletor, string propriedade)
    {
        string? achada = null;
        foreach (Match bloco in Regex.Matches(css, @"(?m)^[ \t]*" + Regex.Escape(seletor) + @"[ \t]*\{([^}]*)\}"))
            foreach (Match decl in Regex.Matches(bloco.Groups[1].Value, @"(?<![\w-])([\w-]+)\s*:\s*([^;]+);"))
                if (decl.Groups[1].Value == propriedade)
                    achada = decl.Groups[2].Value.Replace("!important", "").Trim();
        return achada;
    }

    // Tudo que está dentro dos `@media` com esta condição.
    public static string Midia(string condicao)
    {
        var dentro = "";
        for (int i = Css.IndexOf(condicao, StringComparison.Ordinal); i >= 0; i = Css.IndexOf(condicao, i + 1, StringComparison.Ordinal))
        {
            int abre = Css.IndexOf('{', i), nivel = 1, j = abre + 1;
            for (; j < Css.Length && nivel > 0; j++)
                nivel += Css[j] == '{' ? 1 : Css[j] == '}' ? -1 : 0;
            dentro += Css[(abre + 1)..(j - 1)] + "\n";
        }
        return dentro;
    }

    public static string Resolver(string valor, bool escuro)
    {
        for (int volta = 0; volta < 6 && valor.Contains("var(", StringComparison.Ordinal); volta++)
            valor = Regex.Replace(valor, @"var\(\s*(--[\w-]+)\s*\)", m =>
                (escuro ? Declaracao(Css, ":root[data-bs-theme=\"dark\"]", m.Groups[1].Value) : null)
                ?? Declaracao(Css, ":root", m.Groups[1].Value) ?? m.Value);
        return valor.Trim();
    }

    public static double Contraste(string cor1, string cor2)
    {
        double l1 = Luminancia(cor1), l2 = Luminancia(cor2);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static double Luminancia(string cor)
    {
        var hex = Regex.Match(cor, "#([0-9a-fA-F]{6}|[0-9a-fA-F]{3})$");
        if (!hex.Success) throw new Xunit.Sdk.XunitException($"`{cor}` não é uma cor sólida que dê pra medir.");
        var d = hex.Groups[1].Value;
        if (d.Length == 3) d = string.Concat(d.Select(c => $"{c}{c}"));
        double Canal(int i)
        {
            double v = int.Parse(d.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal(0) + 0.7152 * Canal(1) + 0.0722 * Canal(2);
    }

    private static string SemComentario(string css) => Regex.Replace(css, @"/\*.*?\*/", "", RegexOptions.Singleline);

    private static string AcharPastaWeb()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "Padelizou", "Views")))
                return Path.Combine(dir.FullName, "Padelizou");
        throw new DirectoryNotFoundException("Não achei a pasta do projeto web a partir de " + AppContext.BaseDirectory);
    }
}
