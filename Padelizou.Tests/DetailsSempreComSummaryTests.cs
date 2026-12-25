using System.Text.RegularExpressions;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — o painel do organizador mostrava uma caixa escrita "Details", em inglês.
//
// O `<summary>` só vale como título se for FILHO DIRETO do `<details>`. Dentro de uma `<div>`, o
// navegador ignora e escreve o título padrão dele — e quem abre não sabe o que tem ali. Era o
// cartão "Organizadores deste Torneio", minimizado em 30/11 com o summary dentro do card-body.
public class DetailsSempreComSummaryTests
{
    [Fact]
    public void Todo_details_comeca_pelo_summary()
    {
        var errados = new List<string>();
        foreach (var arquivo in CssDoSite.TodasAsViews())
        {
            var view = CssDoSite.SemComentarioDeView(File.ReadAllText(arquivo));
            view = Regex.Replace(view, @"<script\b.*?</script>", m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);

            foreach (Match abre in Regex.Matches(view, @"<details\b(?:[^>""']|""[^""]*""|'[^']*')*>"))
            {
                var primeira = Regex.Match(view[(abre.Index + abre.Length)..], @"<([a-zA-Z][\w-]*)");
                if (primeira.Groups[1].Value != "summary")
                    errados.Add($"{Path.GetFileName(arquivo)}:{view[..abre.Index].Count(c => c == '\n') + 1} começa com <{primeira.Groups[1].Value}>");
            }
        }

        Assert.True(errados.Count == 0, "`<details>` sem `<summary>` como primeiro filho vira \"Details\" na tela: " + string.Join("; ", errados));
    }
}
