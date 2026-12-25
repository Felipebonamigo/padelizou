using System.Text.RegularExpressions;

namespace Padelizou.Tests;

// O QUE A PESSOA DIGITOU APARECE NA TELA COMO TEXTO, sempre (25/12/2026).
//
// Nome, apelido, time, título de reserva: tudo isso é escrito por gente, e gente escreve
// apóstrofo, aspas e sinal de menor. Dois jeitos de montar tela erram com isso, e os dois já
// existiam em mais de um arquivo:
//
//   1. `onsubmit="return confirm('Remover @x.Nome?')"` — o Razor escapa pra HTML, o navegador
//      DESFAZ antes de rodar, e o apóstrofo de "Sant'Ana" fecha a frase no meio: o botão de
//      confirmar para de perguntar. A saída da casa é o `data-confirmar` (js/confirmar.js), que
//      lê o atributo como texto.
//   2. `caixa.innerHTML = '<b>' + dados.nome + '</b>'` — o nome vira marcação. A saída é
//      `textContent`, ou `pdzTexto(...)` (js/site.js) quando a frase tem negrito no meio.
//
// São varreduras, e não um teste por tela, porque o defeito não está numa tela: está no jeito de
// escrever a próxima.
public class TextoDigitadoNaTelaTests
{
    [Fact]
    public void Comando_embutido_na_tela_nao_leva_valor_entre_aspas()
    {
        var culpados = Telas()
            .SelectMany(t => ComandosEmbutidos(t.Fonte)
                .Where(c => TemValorEntreAspas(c.Comando))
                .Select(c => $"{t.Nome}:{c.Linha}  {Resumo(c.Comando)}"))
            .ToList();

        Assert.True(culpados.Count == 0,
            "Valor do servidor dentro de aspas num on...= da tela. Pergunta usa data-confirmar; "
            + "o resto vai em data-* e o script lê com dataset:\n  " + string.Join("\n  ", culpados));
    }

    [Fact]
    public void Nome_de_gente_nao_e_colado_cru_em_html()
    {
        var culpados = Scripts()
            .SelectMany(s => NomesCrus(s.Fonte).Select(n => $"{s.Nome}:{s.Linha + n.Linha}  {n.Valor}"))
            .Distinct()
            .ToList();

        Assert.True(culpados.Count == 0,
            "Texto digitado por gente colado em HTML sem passar por pdzTexto(...):\n  "
            + string.Join("\n  ", culpados));
    }

    // A pergunta tem UM dono, o js/confirmar.js, que vale pro site inteiro. Tela que também escuta o
    // `data-confirmar` pergunta duas vezes: a janela do navegador e, por cima, a da casa.
    // Escrever o atributo pode (a frase que depende do que foi escolhido); escutar o envio, não.
    // Nove ações do site são "Cancelar alguma coisa" (a aula, a reserva, o torneio...). Com o botão de
    // desistir também se chamando "Cancelar", a janela oferecia "Cancelar" ao lado de "Cancelar a aula".
    [Fact]
    public void O_botao_de_desistir_da_pergunta_nao_se_chama_Cancelar() =>
        Assert.Matches(@"pdz-confirmar-cancelar""[^>]*>\s*Voltar\s*</button>", CssDoSite.View("Shared", "_ModalConfirmar.cshtml"));

    [Fact]
    public void So_o_confirmar_js_escuta_o_data_confirmar() =>
        Assert.Empty(Scripts().Where(s => s.Fonte.Contains("target.dataset.confirmar")).Select(s => s.Nome));

    // O canário das duas varreduras: se o leitor parar de enxergar, elas passam vazias.
    [Fact]
    public void A_varredura_enxerga_os_dois_erros()
    {
        Assert.True(TemValorEntreAspas("return confirm('Remover @a.Nome?');"));
        Assert.True(TemValorEntreAspas("abrir(@a.Id, '@a.Nome.Replace(\"'\", \"\\\\'\")')"));
        Assert.False(TemValorEntreAspas("tocar(@partida.Id, 'sets1', -1)"));
        Assert.False(TemValorEntreAspas("return @(x > 0 ? \"a !== ''\" : \"confirm('Cancelar?')\");"));

        Assert.Single(NomesCrus("b.innerHTML = '<b>' + dados.nome + '</b>';"));
        Assert.Single(NomesCrus("var foto = j.foto; b.innerHTML = '<img src=\"' + foto + '\">';"));
        Assert.Empty(NomesCrus("b.innerHTML = '<b>' + pdzTexto(j.exibicao || j.nome) + '</b>';"));
        Assert.Empty(NomesCrus("var foto = pdzTexto(j.foto); b.innerHTML = '<img src=\"' + foto + '\">';"));
        Assert.Empty(NomesCrus("b.textContent = dados.nome;"));

        Assert.True(Telas().Sum(t => ComandosEmbutidos(t.Fonte).Count()) > 40);
        Assert.True(Scripts().Count() > 60);
    }

    // ── onclick="..." e companhia ─────────────────────────────────────────────────────

    private static IEnumerable<(int Linha, string Comando)> ComandosEmbutidos(string fonte)
    {
        foreach (Match m in Regex.Matches(fonte, @"\son[a-z]+\s*=\s*"""))
        {
            var fim = m.Index + m.Length;
            while (fim < fonte.Length && fonte[fim] != '"')
            {
                // Dentro de um @( ... ) a aspa é do C#, não do atributo. E `@x.Metodo("...")` idem.
                fim = fonte[fim] == '@' ? DepoisDaExpressao(fonte, fim) : fim + 1;
            }
            yield return (LinhaDe(fonte, m.Index), fonte[(m.Index + m.Length)..Math.Min(fim, fonte.Length)]);
        }
    }

    // Pula "@(...)" ou "@algo.Metodo(...).Outro", com aspas de C# dentro dos parênteses.
    private static int DepoisDaExpressao(string fonte, int arroba)
    {
        var i = arroba + 1;
        while (i < fonte.Length && (char.IsLetterOrDigit(fonte[i]) || fonte[i] is '.' or '_' or '('))
        {
            if (fonte[i] != '(') { i++; continue; }

            var profundidade = 0;
            var emTexto = false;
            for (; i < fonte.Length; i++)
            {
                if (fonte[i] == '\\') { i++; continue; }
                if (fonte[i] == '"') emTexto = !emTexto;
                else if (!emTexto && fonte[i] == '(') profundidade++;
                else if (!emTexto && fonte[i] == ')' && --profundidade == 0) { i++; break; }
            }
        }
        return Math.Max(i, arroba + 1);
    }

    private static bool TemValorEntreAspas(string comando)
    {
        var dentro = false;
        for (var i = 0; i < comando.Length; i++)
        {
            if (comando[i] == '\\') { i++; continue; }
            if (comando[i] == '\'') { dentro = !dentro; continue; }
            if (comando[i] != '@') continue;
            if (dentro) return true;
            i = DepoisDaExpressao(comando, i) - 1;
        }
        return false;
    }

    // ── innerHTML montado com + ───────────────────────────────────────────────────────

    private static readonly Regex Nome = new(
        @"(?<![\w$\[])(?:[A-Za-z_$][\w$]*(?:\.[A-Za-z_$][\w$]*)*\.|\)\s*\.)?(?:nome\w*|exibicao|apelido|parceiroAtual|categoriaDeclarada|foto\w*|rotuloDe)(?![\w$])",
        RegexOptions.IgnoreCase);

    private static readonly Regex Escapa = new(@"(pdzTexto\w*|[eE]scapar|\btexto|\.text|encodeURIComponent)$");

    private static IEnumerable<(int Linha, string Valor)> NomesCrus(string js)
    {
        foreach (var (linha, codigo, textos) in Instrucoes(js))
        {
            if (!textos.Any(t => Regex.IsMatch(t, "<[a-z/]"))) continue;

            foreach (Match m in Nome.Matches(codigo))
            {
                var depois = codigo[(m.Index + m.Length)..].TrimStart();
                // Pergunta ("tem apelido?") e atribuição não vão pra tela.
                if (Regex.IsMatch(depois, @"^(\?(?!\.)|&&|=)")) continue;
                if (FuncoesEmVolta(codigo, m.Index).Any(f => Escapa.IsMatch(f))) continue;
                if (Escapa.IsMatch(m.Value) && depois.StartsWith('(')) continue;
                // Variável que já nasceu escapada: `var foto = pdzTexto(...)`.
                if (Regex.IsMatch(js, $@"\b{Regex.Escape(m.Value)}\s*=\s*(pdzTexto\w*|escapar|texto)\(")) continue;

                yield return (linha, m.Value.Trim());
            }
        }
    }

    // Os nomes das funções cujos parênteses estão abertos à esquerda desta posição.
    private static IEnumerable<string> FuncoesEmVolta(string codigo, int posicao)
    {
        var fechados = 0;
        for (var i = posicao - 1; i >= 0; i--)
        {
            if (codigo[i] == ')') fechados++;
            else if (codigo[i] == '(' && fechados-- == 0)
            {
                fechados = 0;
                yield return Regex.Match(codigo[..i], @"[\w$.]*$").Value;
            }
        }
    }

    // O script em instruções, com cada texto entre aspas trocado por '' (e guardado à parte).
    private static IEnumerable<(int Linha, string Codigo, List<string> Textos)> Instrucoes(string js)
    {
        var codigo = new System.Text.StringBuilder();
        var textos = new List<string>();
        int inicio = 0;
        char ultimo = ';';

        for (var i = 0; i < js.Length; i++)
        {
            var c = js[i];
            var proximo = i + 1 < js.Length ? js[i + 1] : '\0';

            if (c == '/' && proximo == '/') { i = Ate(js, "\n", i) - 1; continue; }
            if (c == '/' && proximo == '*') { i = Ate(js, "*/", i + 2) + 1; continue; }
            if (c == '@' && proximo == '*') { i = Ate(js, "*@", i + 2) + 1; continue; }

            if (c == '/' && "(,=:[!&|?{};+".Contains(ultimo))
            {
                // Expressão regular: pode ter aspa dentro, e ela não abre texto nenhum.
                var classe = false;
                for (i++; i < js.Length && js[i] != '\n' && (js[i] != '/' || classe); i++)
                {
                    if (js[i] == '\\') i++;
                    else if (js[i] == '[') classe = true;
                    else if (js[i] == ']') classe = false;
                }
                codigo.Append("RE"); ultimo = 'R';
                continue;
            }

            if (c is '\'' or '"' or '`')
            {
                var fim = i + 1;
                while (fim < js.Length && js[fim] != c) fim += js[fim] == '\\' ? 2 : 1;
                var texto = js[(i + 1)..Math.Min(fim, js.Length)];
                textos.Add(texto);
                codigo.Append("''");
                if (c == '`')
                    foreach (Match x in Regex.Matches(texto, @"\$\{([^}]*)\}")) codigo.Append(" + ").Append(x.Groups[1].Value);
                ultimo = '\''; i = fim;
                continue;
            }

            if (c is ';' or '{' or '}')
            {
                if (codigo.Length > 0) yield return (LinhaDe(js, inicio), codigo.ToString(), textos);
                codigo.Clear(); textos = new List<string>(); ultimo = c; inicio = i + 1;
                continue;
            }

            if (codigo.Length == 0 && char.IsWhiteSpace(c)) { inicio = i + 1; continue; }
            if (!char.IsWhiteSpace(c)) ultimo = c;
            codigo.Append(c);
        }

        if (codigo.Length > 0) yield return (LinhaDe(js, inicio), codigo.ToString(), textos);
    }

    private static int Ate(string fonte, string marca, int de) =>
        fonte.IndexOf(marca, Math.Min(de, fonte.Length), StringComparison.Ordinal) is >= 0 and var i ? i : fonte.Length;

    // ── Os arquivos ───────────────────────────────────────────────────────────────────

    private static IEnumerable<(string Nome, string Fonte)> Telas() =>
        Directory.EnumerateFiles(Pasta("Views"), "*.cshtml", SearchOption.AllDirectories)
            .Select(a => (Path.GetRelativePath(Pasta("Views"), a), SemComentarioDoRazor(File.ReadAllText(a))));

    private static IEnumerable<(string Nome, int Linha, string Fonte)> Scripts()
    {
        foreach (var (nome, fonte) in Telas())
            foreach (Match m in Regex.Matches(fonte, @"<script\b[^>]*>(.*?)</script>", RegexOptions.Singleline))
                yield return (nome, LinhaDe(fonte, m.Groups[1].Index) - 1, m.Groups[1].Value);

        foreach (var arquivo in Directory.EnumerateFiles(Pasta(Path.Combine("wwwroot", "js")), "*.js"))
            if (!arquivo.EndsWith(".min.js"))
                yield return (Path.GetFileName(arquivo), 0, File.ReadAllText(arquivo));
    }

    // Tira o comentário SEM mudar a contagem de linhas: a mensagem aponta pra linha de verdade.
    private static string SemComentarioDoRazor(string fonte) =>
        Regex.Replace(fonte, @"@\*.*?\*@", m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);

    private static int LinhaDe(string fonte, int posicao) => fonte.AsSpan(0, posicao).Count('\n') + 1;

    private static string Resumo(string comando) =>
        Regex.Replace(comando, @"\s+", " ") is var c && c.Length > 90 ? c[..90] + "…" : c;

    private static string Pasta(string dentro)
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta != null && !Directory.Exists(Path.Combine(pasta.FullName, "Padelizou", dentro)))
            pasta = pasta.Parent;
        return Path.Combine(
            pasta?.FullName ?? throw new DirectoryNotFoundException($"Padelizou/{dentro} não encontrado."),
            "Padelizou", dentro);
    }
}
