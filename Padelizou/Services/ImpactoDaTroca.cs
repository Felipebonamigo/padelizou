using Padelizou.Models;

namespace Padelizou.Services;

// O QUE ESTA TROCA VAI FAZER COM O CONFERIR GRADE — respondido ANTES de apertar Trocar.
//
// 🗣️ Felipe, 10/09/2026, no modal de trocar horário do Er: *"veja para avisar se o jogo q eu trocar
// altera algo do 'conferir grade', por exemplo, se vai atrapalhar o impedimento, restrição ou jogos
// seguidos"*.
//
// A conta é simples e é a única honesta: auditar a grade, aplicar a troca EM MEMÓRIA, auditar de
// novo, desfazer. O que mudou entre as duas contas é o impacto.
//
// ⚠️ A RÉGUA É A MESMA DAS OUTRAS DUAS TELAS — `AuditoriaDaGrade` pra achar e `ReparoDaGrade.Peso`
// pra separar o que é promessa (duro) do que é conforto (mole). Três lugares dizendo coisas
// diferentes sobre a mesma troca seria pior que não dizer nada: o organizador confiaria no que
// aparecesse primeiro.
public static class ImpactoDaTroca
{
    public enum Nivel
    {
        Impossivel,   // a própria troca é recusada (categoria presa em casa, jogo já começado)
        Perigo,       // cria promessa quebrada: impedimento, gente em dois jogos, quadra fechada
        Atencao,      // cria desconforto: jogos seguidos, concentração, sábado à noite
        Igual,        // nada muda no Conferir grade
        Melhora,      // some algum ponto
    }

    public sealed record Resultado(Nivel Grau, string Texto)
    {
        public IReadOnlyList<string> Piorou { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> Melhorou { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// O que muda no Conferir grade se <paramref name="a"/> e <paramref name="b"/> trocarem de
    /// slot. Não altera a grade: a troca é aplicada e desfeita.
    /// </summary>
    public static Resultado Avaliar(Torneio torneio, IList<Partida> jogos,
        IReadOnlyCollection<Dupla> duplas, SedesDoTorneio sedes, Partida? a, Partida? b)
    {
        if (TrocaDeHorario.MotivoParaNaoTrocar(a, b, torneio.Id, sedes) is { } motivo)
            return new Resultado(Nivel.Impossivel, motivo);

        var antes = AuditoriaDaGrade.Conferir(torneio, jogos.ToList(), duplas, sedes);

        TrocaDeHorario.Trocar(a!, b!);
        var depois = AuditoriaDaGrade.Conferir(torneio, jogos.ToList(), duplas, sedes);
        TrocaDeHorario.Trocar(a!, b!);          // desfaz: prever não mexe na grade

        return Comparar(antes, depois);
    }

    /// <summary>
    /// A comparação com o TEXTO de cada achado: além do grau e da contagem, quais achados a
    /// mexida cria (<see cref="Resultado.Piorou"/>) e quais ela desfaz (<see cref="Resultado.Melhorou"/>).
    /// </summary>
    // 🗣️ Felipe, 03/12/2026, no torneio 32: *"quando aparecer, coloca a explicação do que piorou e
    // por causa de quem"*. "piora: Impedimento (+1)" mandava caçar o achado novo no Conferir grade;
    // a auditoria já escreve quem e onde, e aqui só se separa o que é novo do que sumiu.
    //
    // ⚠️ TOTAL IGUAL NÃO É "NADA MUDA". A troca que desfaz um par colado e cria outro deixa a
    // contagem igual — mas quem vai jogar sem descanso mudou, e dizer "nada muda" ali é mentir.
    public static Resultado Comparar(IReadOnlyCollection<AuditoriaDaGrade.Achado> antes,
        IReadOnlyCollection<AuditoriaDaGrade.Achado> depois)
    {
        var resultado = Comparar(Contar(antes), Contar(depois));
        var piorou = Sobra(depois, antes);
        var melhorou = Sobra(antes, depois);

        var texto = resultado.Grau == Nivel.Igual && (piorou.Count > 0 || melhorou.Count > 0)
            ? "O total do Conferir grade fica igual, mas muda quem é afetado."
            : resultado.Texto;

        return resultado with { Texto = texto, Piorou = piorou, Melhorou = melhorou };
    }

    // Os achados de `de` que não estão em `menos` — contados um a um, porque o mesmo texto pode
    // aparecer duas vezes e só uma delas ser nova. Só os que pesam: o mesmo corte de `Contar`.
    //
    // ⚠️ A COMPARAÇÃO IGNORA DATA E HORA. O jogo que a troca move leva o achado dele junto
    // ("Jogo retardatário: … está 10/10 às 09:00" vira "… às 14:00"): é o MESMO problema, no mesmo
    // jogo e com a mesma gente, e listá-lo como piora E melhora ao mesmo tempo seria ruído. Quem
    // muda de pessoa (outro nome, outro jogo) continua aparecendo — é o que o Felipe pediu pra ver.
    private static List<string> Sobra(IEnumerable<AuditoriaDaGrade.Achado> de,
        IEnumerable<AuditoriaDaGrade.Achado> menos)
    {
        static string Linha(AuditoriaDaGrade.Achado a) => $"{a.Regra}: {a.Descricao}";
        static string Chave(AuditoriaDaGrade.Achado a) => SemDataNemHora.Replace(Linha(a), "#");

        var jaHavia = menos.Where(a => ReparoDaGrade.Peso(a.Regra) > 0)
            .GroupBy(Chave).ToDictionary(g => g.Key, g => g.Count());

        var sobra = new List<string>();
        foreach (var achado in de.Where(a => ReparoDaGrade.Peso(a.Regra) > 0)
                     .OrderByDescending(a => ReparoDaGrade.Peso(a.Regra)))
        {
            var chave = Chave(achado);
            if (jaHavia.TryGetValue(chave, out var n) && n > 0) { jaHavia[chave] = n - 1; continue; }
            sobra.Add(Linha(achado));
        }
        return sobra;
    }

    private static readonly System.Text.RegularExpressions.Regex SemDataNemHora =
        new(@"\d{2}/\d{2}|\d{2}:\d{2}", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// O que mudou entre duas contagens de <see cref="Contar"/>. Serve pra qualquer mexida na
    /// grade, não só a troca de slot: a troca de duplas de grupo usa a mesma resposta.
    /// </summary>
    public static Resultado Comparar(IReadOnlyDictionary<string, int> antes,
        IReadOnlyDictionary<string, int> depois)
    {
        var piorou = new List<string>();
        var melhorou = new List<string>();
        bool duroPiorou = false;

        foreach (var regra in antes.Keys.Union(depois.Keys).OrderByDescending(ReparoDaGrade.Peso))
        {
            int delta = depois.GetValueOrDefault(regra) - antes.GetValueOrDefault(regra);
            if (delta == 0) continue;

            if (delta > 0)
            {
                piorou.Add($"{regra} (+{delta})");
                if (ReparoDaGrade.EhDuro(regra)) duroPiorou = true;
            }
            else
            {
                melhorou.Add($"{regra} ({delta})");
            }
        }

        if (piorou.Count == 0 && melhorou.Count == 0)
            return new Resultado(Nivel.Igual, "Nada muda no Conferir grade.");

        var partes = new List<string>();
        if (piorou.Count > 0) partes.Add("piora: " + string.Join(", ", piorou));
        if (melhorou.Count > 0) partes.Add("melhora: " + string.Join(", ", melhorou));
        var texto = string.Join(" · ", partes);

        if (duroPiorou)
            return new Resultado(Nivel.Perigo, texto);

        if (piorou.Count > 0)
            return new Resultado(Nivel.Atencao, texto);

        return new Resultado(Nivel.Melhora, texto);
    }

    /// <summary>
    /// Quantos achados de cada regra, ignorando os que não pesam (o cadastro em conflito, que
    /// nenhuma troca de horário resolve — ver <see cref="ReparoDaGrade"/>).
    /// </summary>
    public static Dictionary<string, int> Contar(Torneio torneio, IList<Partida> jogos,
        IReadOnlyCollection<Dupla> duplas, SedesDoTorneio sedes) =>
        Contar(AuditoriaDaGrade.Conferir(torneio, jogos.ToList(), duplas, sedes));

    /// <summary>A mesma contagem, sobre achados já auditados — pra quem também precisa do texto deles.</summary>
    public static Dictionary<string, int> Contar(IEnumerable<AuditoriaDaGrade.Achado> achados) =>
        achados
            .Where(a => ReparoDaGrade.Peso(a.Regra) > 0)
            .GroupBy(a => a.Regra)
            .ToDictionary(g => g.Key, g => g.Count());

    /// <summary>
    /// Os conflitos de PESSOA (alguém em dois jogos ao mesmo tempo) que a mexida criou, com o texto
    /// da auditoria — que diz quem e em quais jogos. A contagem sozinha ("+1") mandaria o
    /// organizador procurar o conflito na lista.
    /// </summary>
    public static List<string> ConflitosDePessoaNovos(IEnumerable<AuditoriaDaGrade.Achado> antes,
        IEnumerable<AuditoriaDaGrade.Achado> depois)
    {
        var jaHavia = antes.Where(a => a.Regra == AuditoriaDaGrade.PessoaEmDoisJogos)
            .Select(a => a.Descricao).ToHashSet();
        return depois.Where(a => a.Regra == AuditoriaDaGrade.PessoaEmDoisJogos && !jaHavia.Contains(a.Descricao))
            .Select(a => a.Descricao).ToList();
    }
}
