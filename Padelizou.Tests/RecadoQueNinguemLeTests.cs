using System.Text.RegularExpressions;
using Xunit;

namespace Padelizou.Tests;

// O controller grava TempData["Erro"] ou ["Sucesso"], manda pra uma tela que não mostra nenhum dos dois, e
// quem apertou o botão fica sem saber o que aconteceu. Em 25/12/2026 eram 13 telas assim.
public class RecadoQueNinguemLeTests
{
    private static readonly Dictionary<string, string> Telas = CssDoSite.TodasAsViews().ToDictionary(
        v => Path.GetRelativePath(Path.Combine(CssDoSite.PastaWeb, "Views"), v).Replace('\\', '/').ToLowerInvariant(),
        v => CssDoSite.SemComentarioDeView(File.ReadAllText(v)));

    [Fact]
    public void Toda_tela_que_recebe_recado_mostra_o_recado()
    {
        var mudas = Directory.EnumerateFiles(Path.Combine(CssDoSite.PastaWeb, "Controllers"), "*.cs")
            .SelectMany(RecadosDo)
            .Where(r => Mostra(r.Tela, r.Tipo, new()) == false)
            .Select(r => $"{r.Tela} não mostra {r.Tipo} ({r.Onde})")
            .Distinct().Order().ToList();

        Assert.True(mudas.Count == 0, string.Join("\n", mudas));
    }

    private static IEnumerable<(string Tela, string Tipo, string Onde)> RecadosDo(string arquivo)
    {
        var nome = Path.GetFileName(arquivo);
        var pasta = nome[..nome.IndexOf("Controller", StringComparison.Ordinal)].Replace("Jogadors", "Jogadores");
        var linhas = File.ReadAllLines(arquivo);
        var pendentes = new Dictionary<string, int>();

        for (var i = 0; i < linhas.Length; i++)
        {
            if (Regex.IsMatch(linhas[i], @"^\s*(public|private|protected|internal)\s.*\(")) pendentes.Clear();
            if (Regex.Match(linhas[i], @"TempData\[""(Erro|Sucesso)""\]\s*(\?\?)?=") is { Success: true } gravou)
                pendentes[gravou.Groups[1].Value] = i;

            var destino = Regex.Match(linhas[i], @"RedirectToAction\((?:nameof\((\w+)\)|""(\w+)"")(?:\s*,\s*""(\w+)"")?");
            if (!destino.Success) continue;

            var acao = destino.Groups[1].Value + destino.Groups[2].Value;
            var outra = destino.Groups[3].Success ? destino.Groups[3].Value : pasta;
            foreach (var (tipo, linha) in pendentes.Where(p => i - p.Value <= 14))
                yield return ($"{outra}/{acao}", tipo, $"{nome}:{linha + 1}");

            if (linhas[i].Contains("return")) pendentes.Clear();
        }
    }

    // Nulo = a ação não tem tela com o nome dela (redireciona de novo, ou é endereço que não desenha nada).
    private static bool? Mostra(string tela, string tipo, HashSet<string> vistas)
    {
        if (!vistas.Add(tela)) return false;
        var acao = tela[(tela.IndexOf('/') + 1)..];
        var razor = Telas.GetValueOrDefault($"{tela}.cshtml".ToLowerInvariant())
                    ?? Telas.GetValueOrDefault($"shared/{acao}.cshtml".ToLowerInvariant());
        if (razor == null) return null;

        return razor.Contains($"TempData[\"{tipo}\"]")
            || Regex.Matches(razor, @"partial name=""([^""]+)""")
                .Any(p => Mostra($"{tela[..tela.IndexOf('/')]}/{p.Groups[1].Value}", tipo, vistas) == true);
    }
}
