using System.Text;

namespace Padelizou.Services;

// O CHAVEAMENTO DESENHADO À MÃO — quem cruza com quem na primeira eliminatória.
//
// 🗣️ Felipe, 10/09/2026: *"permita alterar na mao o chaveamento, como funciona a chave de cada um,
// se o primeiro passar quem enfrenta, etc (obviamente que apenas organizadores e adm do sistema
// podem fazer isso)"* — e, no mesmo fôlego: *"cuidado para nao mexer nada no que ja tem do ER hoje,
// isso é para os próximos torneios"*.
//
// ⚠️ É A SEGUNDA FRASE QUE DESENHA ESTE ARQUIVO. O cruzamento mora num campo NOVO e ANULÁVEL
// (`Categoria.CruzamentoDoMataMata`), e **null quer dizer "o motor decide" — o comportamento de
// hoje, letra por letra**. Toda categoria que já existe no banco nasce e continua null, então o Er
// não muda porque nenhum caminho de código novo passa por ele. A régua nova inteira vive atrás de
// um `if` que só abre quando alguém desenhou.
//
// ── POR QUE SÓ A PRIMEIRA RODADA (decisão do Felipe) ─────────────────────────────────────────
// Da segunda em diante o quadro é GEOMETRIA, não escolha: a lista [vencedores na ordem dos jogos,
// byes do melhor pro pior] cruzada primeiro × último, repetida até a final (AvancoDaChave). Deixar
// editar isso permitiria desenhar uma chave que não fecha. Editando a primeira, o caminho inteiro
// já muda junto — que é o "se o primeiro passar quem enfrenta" do pedido.
//
// ── O FORMATO ────────────────────────────────────────────────────────────────────────────────
// `1A×2C|1B×2D;bye:1E` — legível de propósito: quem for ler o banco às 3h da manhã de um torneio
// precisa entender sem abrir o código. A ordem dos jogos é a ordem do quadro, e é ela que decide
// as metades.
public static class CruzamentoDoMataMata
{
    // Uma vaga do quadro, por COLOCAÇÃO: "1º do Grupo A" antes de se saber quem é.
    public record Vaga(int Posicao, string Grupo)
    {
        public string Rotulo => $"{Posicao}º do Grupo {Grupo}";
        public override string ToString() => $"{Posicao}{Grupo}";
    }

    public record Confronto(Vaga Lado1, Vaga Lado2);

    public record Mapa(IReadOnlyList<Confronto> Confrontos, IReadOnlyList<Vaga> Byes)
    {
        public string Escrever()
        {
            var texto = new StringBuilder(string.Join("|", Confrontos.Select(c => $"{c.Lado1}×{c.Lado2}")));
            if (Byes.Count > 0) texto.Append(";bye:").Append(string.Join(",", Byes));
            return texto.ToString();
        }

        // Todas as vagas citadas, na ordem do quadro (jogos primeiro, byes depois) — é a ordem que
        // AvancoDaChave usa pra montar a rodada seguinte, e por isso a que decide as metades.
        public IEnumerable<Vaga> Todas => Confrontos.SelectMany(c => new[] { c.Lado1, c.Lado2 }).Concat(Byes);
    }

    /// <summary>
    /// Lê o desenho guardado. <c>null</c> = não há desenho (ou ele está corrompido), e aí quem
    /// decide é o motor de sempre — nunca uma categoria sem mata-mata.
    /// </summary>
    public static Mapa? Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;

        var partes = texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var confrontos = new List<Confronto>();
        var byes = new List<Vaga>();

        foreach (var jogo in partes[0].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var lados = jogo.Split('×', StringSplitOptions.TrimEntries);
            if (lados.Length != 2) return null;
            if (LerVaga(lados[0]) is not { } lado1 || LerVaga(lados[1]) is not { } lado2) return null;
            confrontos.Add(new Confronto(lado1, lado2));
        }

        foreach (var extra in partes.Skip(1))
        {
            if (!extra.StartsWith("bye:", StringComparison.OrdinalIgnoreCase)) return null;
            foreach (var vaga in extra[4..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (LerVaga(vaga) is not { } lida) return null;
                byes.Add(lida);
            }
        }

        if (confrontos.Count == 0) return null;
        return new Mapa(confrontos, byes);
    }

    /// <summary>
    /// Se os confrontos da abertura ainda podem mudar conforme a campanha — o que a prévia avisa.
    /// </summary>
    /// <remarks>
    /// Com o cruzamento gravado (o sorteio grava desde 12/09/2026) a chave é fixa por colocação:
    /// 🗣️ Felipe, 02/12/2026, *"é muito importante que o chaveamento não mude depois de gerado"*.
    /// Depende só sem desenho (o motor monta pela campanha quando os grupos fecham) e com a folga
    /// pros melhores 1ºs — cuja marca <see cref="Ler"/> também devolve nula.
    /// </remarks>
    public static bool ConfrontosDependemDaCampanha(Models.Categoria categoria) =>
        Ler(categoria.CruzamentoDoMataMata) == null;

    // "1A" → (1, "A"). Grupo é o que vem depois do número, e vale qualquer nome (o cadastro deixa
    // renomear grupo); só não pode ser vazio.
    private static Vaga? LerVaga(string? texto)
    {
        texto = texto?.Trim();
        if (string.IsNullOrEmpty(texto) || !char.IsDigit(texto[0])) return null;

        int corte = 0;
        while (corte < texto.Length && char.IsDigit(texto[corte])) corte++;
        if (corte == texto.Length) return null;                       // só número, sem grupo

        return new Vaga(int.Parse(texto[..corte]), texto[corte..]);
    }

    /// <summary>
    /// O desenho que o MOTOR faria — o que o organizador vê ao abrir a tela.
    /// </summary>
    /// <remarks>
    /// ⚠️ Abrir o formulário e salvar sem mexer em nada tem que produzir a MESMA chave de antes.
    /// Por isso o padrão sai de <see cref="ChaveProjetada"/>, e não de uma conta paralela: a
    /// primeira visita à tela não pode mudar o torneio.
    /// </remarks>
    public static Mapa? Padrao(IReadOnlyList<string> grupos, int classificadosPorGrupo = 2,
        IReadOnlyList<int>? duplasPorGrupo = null)
    {
        var (_, confrontos, byes) = ChaveProjetada.Montar(grupos, classificadosPorGrupo, duplasPorGrupo);
        if (confrontos.Count == 0) return null;

        static Vaga Converter(ChaveProjetada.Vaga v) => new(v.Posicao, SemPrefixo(v.Grupo));

        return new Mapa(
            confrontos.Select(c => new Confronto(Converter(c.Lado1), Converter(c.Lado2))).ToList(),
            byes.Select(Converter).ToList());
    }

    /// <summary>
    /// O cruzamento que esta categoria segue: o gravado, quando ele serve pros grupos de AGORA; senão o
    /// padrão, que é o que a prévia mostra. <c>null</c> = nada previsto por colocação — todos contra todos,
    /// folga pela campanha (Services/AberturaPelaCampanha) ou categoria sem grupo.
    /// </summary>
    /// <remarks>
    /// 25/12/2026: a prévia já ignorava o desenho que não serve (grupos sorteados de novo em outro número) e
    /// mostrava o padrão; quem congela e quem cria a chave só perguntavam "tem desenho?". A chave saía
    /// diferente da prometida. A tela, o congelamento e o robô perguntam aqui.
    /// </remarks>
    public static Mapa? Previsto(Models.Categoria categoria)
    {
        if (categoria.TodosContraTodos || AberturaPelaCampanha.Ligada(categoria)) return null;

        var grupos = categoria.GruposTorneio.OrderBy(g => g.Nome).ToList();
        return Gravado(categoria)
            ?? Padrao(grupos.Select(g => g.Nome).ToList(), ClassificacaoDeGrupos.VagasPorGrupo(categoria),
                grupos.Select(g => g.Duplas.Count).ToList());
    }

    /// <summary>O desenho gravado na categoria, quando ele serve pros grupos de agora.</summary>
    public static Mapa? Gravado(Models.Categoria categoria) =>
        Ler(categoria.CruzamentoDoMataMata) is { } desenho && Conferir(desenho, VagasDe(categoria)) == null
            ? desenho : null;

    /// <summary>
    /// Grava o cruzamento previsto, pra que a chave de verdade não possa sair diferente do que foi prometido.
    /// </summary>
    public static void Congelar(Models.Categoria categoria)
    {
        if (Previsto(categoria) is { } desenho) categoria.CruzamentoDoMataMata = desenho.Escrever();
    }

    // As vagas que a categoria tem, pelas colocações que classificam — é contra elas que um desenho é
    // conferido. Dos grupos, e não dos jogos: o mata-mata ainda não existe.
    public static List<ChaveamentoMataMata.Classificado> VagasDe(Models.Categoria categoria) =>
        categoria.GruposTorneio
            .OrderBy(g => g.Nome)
            .SelectMany(g => Enumerable.Range(1, ClassificacaoDeGrupos.VagasPorGrupo(categoria))
                .Select(posicao => new ChaveamentoMataMata.Classificado(
                    DuplaId: 0, Grupo: g.Nome, Vitorias: 0, Saldo: 0, Posicao: posicao)))
            .ToList();

    /// <summary>
    /// Aplica o desenho: devolve a primeira fase como o motor devolveria, mas com os cruzamentos
    /// que o organizador escolheu.
    /// </summary>
    public static (string Fase, List<ChaveamentoMataMata.Confronto> Confrontos, List<int> Byes) Aplicar(
        Mapa mapa, IReadOnlyCollection<ChaveamentoMataMata.Classificado> classificados)
    {
        int IdDa(Vaga vaga) => IdDaVaga(vaga, classificados)!.Value;

        return (
            NomeDaAbertura(mapa),
            mapa.Confrontos.Select(c => new ChaveamentoMataMata.Confronto(IdDa(c.Lado1), IdDa(c.Lado2))).ToList(),
            mapa.Byes.Select(IdDa).ToList());
    }

    /// <summary>
    /// Como se chama a fase de abertura que este desenho produz — pelo tamanho do QUADRO, que é
    /// a régua de sempre (com bye a fase tem menos jogos do que o nome promete).
    /// </summary>
    public static string NomeDaAbertura(Mapa mapa) =>
        ChaveamentoMataMata.NomeFase(ChaveamentoMataMata.MenorPotenciaDe2APartirDe(
            mapa.Confrontos.Count * 2 + mapa.Byes.Count));

    /// <summary>
    /// A dupla que ocupa esta vaga, ou <c>null</c> se ela ainda não tem dono.
    /// </summary>
    /// <remarks>
    /// ⚠️ O `null` é o que faz o AVANÇO PARCIAL DOS GRUPOS existir (11/09/2026): o robô chama isto
    /// com a classificação dos grupos que JÁ FECHARAM, e a vaga de um grupo que ainda está em
    /// quadra volta vazia. O jogo nasce quando as duas vagas dele respondem — e não quando o
    /// último grupo da categoria acaba. Quem resolve vaga passa por aqui, e só por aqui: o
    /// casamento (colocação + grupo, com ou sem o prefixo "Grupo ") escrito em dois lugares é
    /// a cópia de regra que este projeto já pagou caro pra não ter.
    /// </remarks>
    public static int? IdDaVaga(Vaga vaga, IReadOnlyCollection<ChaveamentoMataMata.Classificado> classificados)
    {
        foreach (var c in classificados)
            if (c.Posicao == vaga.Posicao && SemPrefixo(c.Grupo) == vaga.Grupo)
                return c.DuplaId;

        return null;
    }

    /// <summary>
    /// O motivo pra NÃO usar o desenho, ou <c>null</c> se ele serve. Desenho que não serve é
    /// descartado e o motor decide — nunca uma categoria sem mata-mata.
    /// </summary>
    public static string? Conferir(Mapa mapa, IReadOnlyCollection<ChaveamentoMataMata.Classificado> classificados)
    {
        var todas = mapa.Todas.ToList();

        var repetida = todas.GroupBy(v => v.ToString()).FirstOrDefault(g => g.Count() > 1);
        if (repetida != null)
            return $"A mesma vaga ({repetida.First().Rotulo}) aparece mais de uma vez.";

        var doTorneio = classificados
            .Select(c => new Vaga(c.Posicao, SemPrefixo(c.Grupo)).ToString())
            .ToHashSet();

        var inventada = todas.FirstOrDefault(v => !doTorneio.Contains(v.ToString()));
        if (inventada != null)
            return $"{inventada.Rotulo} não existe nesta categoria.";

        var deFora = doTorneio.Except(todas.Select(v => v.ToString())).ToList();
        if (deFora.Count > 0)
            return $"{deFora.Count} vaga(s) que classificam ficaram de fora do desenho.";

        // E precisa FECHAR (25/12/2026): a rodada seguinte junta os vencedores e quem passou direto, e só
        // fecha com 2, 4, 8… lugares. Com 3, um dos vencedores sumia do torneio.
        int quadro = ChaveamentoMataMata.MenorPotenciaDe2APartirDe(todas.Count);
        if ((mapa.Confrontos.Count + mapa.Byes.Count) * 2 != quadro)
        {
            int jogos = todas.Count - quadro / 2;
            return $"Assim a chave não fecha. Com {todas.Count} classificadas, a primeira rodada precisa ter "
                 + $"{jogos} {(jogos == 1 ? "jogo" : "jogos")} e {quadro - todas.Count} passando direto.";
        }

        return null;
    }

    /// <summary>
    /// O que está torto no desenho mas o organizador pode querer assim.
    /// </summary>
    /// <remarks>
    /// 🗣️ Decisão do Felipe (10/09/2026): *avisa e deixa passar*. A régua de metades — dois do
    /// mesmo grupo só se reencontram na FINAL — é convenção forte, e o motor a persegue sozinho
    /// (ChaveamentoMataMata.Semear); mas em categoria pequena às vezes não há como evitar, e às
    /// vezes ele QUER o cruzamento. Mesma postura do Conferir grade: conta, não proíbe.
    /// </remarks>
    public static List<string> Avisos(Mapa mapa, IReadOnlyCollection<ChaveamentoMataMata.Classificado> classificados)
    {
        var avisos = new List<string>();
        var todas = mapa.Todas.ToList();
        int vagas = mapa.Confrontos.Count + mapa.Byes.Count;

        // A metade de cada vaga: as duas de um jogo dividem o lado do jogo; o bye tem o lado dele.
        var metadePorVaga = new Dictionary<string, int>();
        for (int i = 0; i < mapa.Confrontos.Count; i++)
        {
            int lado = ChaveamentoMataMata.LadoDaVaga(vagas,
                ChaveamentoMataMata.PosicaoDoVencedor(mapa.Confrontos.Count, mapa.Byes.Count, i));
            metadePorVaga[mapa.Confrontos[i].Lado1.ToString()] = lado;
            metadePorVaga[mapa.Confrontos[i].Lado2.ToString()] = lado;
        }
        for (int b = 0; b < mapa.Byes.Count; b++)
            metadePorVaga[mapa.Byes[b].ToString()] = ChaveamentoMataMata.LadoDaVaga(vagas,
                ChaveamentoMataMata.PosicaoDaFolga(mapa.Confrontos.Count, mapa.Byes.Count, b));

        foreach (var doGrupo in todas.GroupBy(v => v.Grupo).Where(g => g.Count() > 1))
        {
            var metades = doGrupo.Select(v => metadePorVaga.GetValueOrDefault(v.ToString(), -1)).Distinct().ToList();
            if (metades.Count == 1)
            {
                avisos.Add($"Grupo {doGrupo.Key}: {string.Join(" e ", doGrupo.Select(v => v.Rotulo))} "
                         + "caem na mesma metade da chave — eles se reencontram antes da final.");
            }
        }

        return avisos;
    }

    // Os grupos chegam ora como "Grupo A", ora como "A" (o desenho guarda a letra). Uma régua só,
    // aqui, pra que os dois lados sempre se reconheçam.
    private static string SemPrefixo(string grupo) =>
        grupo.StartsWith("Grupo ", StringComparison.OrdinalIgnoreCase) ? grupo["Grupo ".Length..] : grupo;
}
