using System.Globalization;
using Padelizou.Models;

namespace Padelizou.Services;

// QUANTA QUADRA O TORNEIO PRECISA — a conta que o organizador faz ANTES de alugar (09/09/2026).
//
// 🗣️ Pedido do Felipe, pelo Er: "eles só têm 2 quadras (…) querem uma aba que possam ver
// quantos horários teriam que locar de quadra, extra, para fechar os jogos da chave (…) uma
// previsão de quantos jogos precisaria colocar lá na sexta, e no sábado".
//
// ── POR QUE ISTO NÃO É O `PrevisaoDoTorneio` ──────────────────────────────────────────────
// São duas perguntas OPOSTAS, e é por isso que são dois serviços:
//
//   • `PrevisaoDoTorneio` responde ONDE A GRADE TERMINA. O calendário é livre: se não couber
//     no domingo, o torneio vai pra segunda. A resposta é uma DATA.
//   • Aqui o calendário é a TRAVA — o clube está alugado até domingo às 14h e ponto —, e a
//     resposta é O QUE FALTA pra caber nele: quadras, ou horários pra alugar.
//
// Uma não substitui a outra, e as duas aparecem juntas na aba: "termina domingo 20h30" ao lado
// de "mas você queria ir embora 14h — faltam 15 horários".
//
// ── A REGRA QUE NÃO PODE SER COPIADA PRA CÁ ───────────────────────────────────────────────
// ⚠️ O FORMATO DE UM DIA (quantas rodadas cabem, a que horas a última começa) continua sendo
// do MOTOR do sorteio: `GradeDeJogos.RodadasPorDia` e `GradeDeJogos.UltimoInicioDoDia`. Nada
// aqui recalcula isso. Este projeto já pagou por uma segunda cópia dessas contas — a tela de
// criação as tinha em JavaScript, com um comentário admitindo que divergir faria a tela mentir
// pro organizador (ver o cabeçalho de `PrevisaoDoTorneio`). Uma aba de planejamento que
// divergisse do sorteio seria a mesma mentira, com a quadra já alugada.
//
// O que É novo aqui, e não existe no motor, é a CAPACIDADE: rodada × quadra = vaga.
//
// ── O LIMITE POR DIA MORA SÓ AQUI ─────────────────────────────────────────────────────────
// ⚠️ O torneio tem UMA `HoraFimDoDia` pra todos os dias, e continua tendo — coluna nova seria
// migration, e migration é outro nível de cerimônia. O limite por dia é entrada de
// PLANEJAMENTO: serve pra responder "e se eu quiser ir embora domingo às 14h?", não pra
// prometer que o sorteio vai obedecer. Quem faz o sorteio caber mais cedo é ter mais quadra —
// que é exatamente o que esta conta manda comprar. A tela diz isso com todas as letras.
public static class PlanejamentoDeQuadras
{
    // Teto do laço. O prazo de um torneio é um fim de semana; 30 dias existe só pra que uma
    // data absurda vinda da URL não vire uma lista gigante.
    public const int MaximoDeDias = 30;

    /// <summary>Um dia de quadra: o que ele comporta e o que de fato entra nele.</summary>
    /// <param name="Vagas">Rodadas × quadras — o teto do dia.</param>
    /// <param name="Jogos">Quantos dos jogos do torneio caem aqui.</param>
    /// <param name="UltimoComeca">Até que horas o dia ACEITARIA jogo (o formato do dia).</param>
    /// <param name="UltimoJogoComeca">Quando o último jogo DE VERDADE entra. Nulo se o dia fica vazio.</param>
    public sealed record Dia(
        DateTime Data,
        TimeSpan Abre,
        TimeSpan Limite,
        int Rodadas,
        int Vagas,
        int Jogos,
        TimeSpan? UltimoComeca,
        TimeSpan? UltimoJogoComeca)
    {
        public int RodadasComQuadra { get; init; }
        public int QuadrasAbertas { get; init; }
        public TimeSpan? QuadrasFecham { get; init; }
    }

    public sealed record Plano
    {
        public IReadOnlyList<Dia> Dias { get; init; } = Array.Empty<Dia>();

        public int TotalDeJogos { get; init; }
        public int Quadras { get; init; }
        public int DuracaoMinutos { get; init; }

        // Capacidade dentro do calendário planejado, e o que ela absorve.
        public int Vagas { get; init; }
        public int Alocados { get; init; }

        // Os jogos que NÃO cabem no prazo. É zero quando não há prazo: aí a grade só avança.
        public int Faltam { get; init; }
        public int Sobram { get; init; }

        // A folga que o encaixe pede pra desviar de impedimento sem dobrar ninguém — o número
        // é do motor (`GradeDeJogos.MargemDeHorarios`), não uma cópia.
        public int Margem { get; init; }
        public bool FolgaSuficiente { get; init; }

        // AS DUAS SAÍDAS DO MESMO BURACO: uma quadra a mais no fim de semana inteiro, ou
        // horários avulsos de quadra alugada. `HorariosExtras` é vaga (1 quadra × 1 rodada).
        public int QuadrasNecessarias { get; init; }
        public int HorariosExtras { get; init; }
        public int MinutosExtras { get; init; }

        public bool PrazoDefinido { get; init; }
        public DateTime? UltimoJogoComeca { get; init; }
        public DateTime? UltimoJogoTermina { get; init; }

        // Nenhum dia do calendário aceita jogo (o limite não passa da abertura). Sem isto a
        // tela mostraria uma grade vazia sem dizer por quê.
        public bool DiaSemHoraPraAcabar { get; init; }
    }

    /// <summary>
    /// O calendário do torneio dia a dia: quanto cabe, quanto entra e o que falta pra fechar
    /// dentro de <paramref name="ate"/>.
    /// </summary>
    /// <param name="ate">Último dia de quadra (o prazo). Nulo = sem prazo: a grade avança até caber.</param>
    /// <param name="limitesPorDia">Hora limite de um dia específico, vinda da tela de planejamento.</param>
    public static Plano Montar(
        DateTime inicio,
        TimeSpan aberturaDiasSeguintes,
        TimeSpan limitePadrao,
        int quadras,
        int duracaoMinutos,
        int totalDeJogos,
        DateTime? ate = null,
        IReadOnlyDictionary<DateTime, TimeSpan>? limitesPorDia = null,
        IReadOnlyDictionary<DateTime, TimeSpan>? aberturasPorDia = null)
        // N quadras sem janela: é a simulação "e se eu tivesse 4?", e é também a forma que
        // o resumo da aba usa. Vira lista pra que exista UM núcleo só — a versão por número
        // não pode ter a própria conta de vagas, senão as duas divergem no primeiro ajuste.
        => Montar(inicio, aberturaDiasSeguintes, limitePadrao,
            Enumerable.Range(1, Math.Max(1, quadras)).Select(i => new Quadra { Nome = $"Quadra {i}" }).ToList(),
            duracaoMinutos, totalDeJogos, ate, limitesPorDia, aberturasPorDia);

    /// <summary>
    /// O calendário com as quadras DE VERDADE: cada uma rende só as rodadas em que está aberta.
    /// </summary>
    // 🗣️ Felipe (09/09/2026): "adicionar aqui nessa tela uma ou mais quadras, para calcular
    // corretamente (…) quais horarios elas irão receber (de que horas até que horas, cada
    // quadra)". Uma quadra alugada das 8h às 14h de sábado NÃO é uma quadra inteira: rende 8
    // rodadas num dia e zero nos outros. Contá-la inteira prometeria 40 vagas onde existem 8.
    //
    // ⚠️ QUEM DIZ SE A QUADRA ESTÁ ABERTA É O `SedesDoTorneio` — o mesmo objeto que o sorteio
    // consulta (VagasDaGrade / GradeDeJogos.Encaixar). Nada aqui lê `DisponivelDe/Ate` na mão:
    // a regra da janela (meio aberta, [De, Ate)) existe num lugar só, e é por isso que o que
    // esta tela promete é o que a grade entrega.
    public static Plano Montar(
        DateTime inicio,
        TimeSpan aberturaDiasSeguintes,
        TimeSpan limitePadrao,
        IReadOnlyList<Quadra> quadras,
        int duracaoMinutos,
        int totalDeJogos,
        DateTime? ate = null,
        IReadOnlyDictionary<DateTime, TimeSpan>? limitesPorDia = null,
        // A abertura PRÓPRIA de um dia (11/11/2026 — Services/HorarioDoDia). Ausente, vale a de
        // sempre: a do 1º dia ou a dos demais.
        IReadOnlyDictionary<DateTime, TimeSpan>? aberturasPorDia = null)
    {
        // Mesma normalização do motor (0 vira 50): torneio com o tempo zerado existe, e sem
        // ela a divisão por duração estouraria — ver GradeDeJogos.Horarios.
        int quantasQuadras = Math.Max(1, quadras.Count);
        duracaoMinutos = duracaoMinutos > 0 ? duracaoMinutos : 50;
        totalDeJogos = Math.Max(0, totalDeJogos);

        // O clube principal é irrelevante pra pergunta que se faz aqui ("quantas estão abertas
        // às 13h50?"), e a folga entre clubes também. Só a janela importa — e ela vale com um
        // clube ou com dois (ver JanelaDeQuadraNoClubeUnicoTests).
        var sedes = SedesDoTorneio.Montar(clubePrincipalId: 0, minutosParaTrocarDeClube: 0,
            quadras, Array.Empty<Categoria>());

        var dias = new List<Dia>();
        int restantes = totalDeJogos;
        int vagas = 0, rodadasTotais = 0;
        DateTime? ultimoJogo = null;

        for (int i = 0; i < MaximoDeDias; i++)
        {
            var data = inicio.Date.AddDays(i);

            // Sem prazo, o laço para quando os jogos acabam. Com prazo, ele varre o calendário
            // inteiro — os dias vazios do fim são capacidade que sobra, e é justamente ela que
            // o organizador olha pra decidir se dá pra ir embora mais cedo.
            if (ate == null)
            {
                if (restantes <= 0) break;
            }
            else if (data > ate.Value.Date)
            {
                break;
            }

            var abre = aberturasPorDia != null && aberturasPorDia.TryGetValue(data, out var abreProprio)
                ? abreProprio
                : i == 0 ? inicio.TimeOfDay : aberturaDiasSeguintes;
            var limite = limitesPorDia != null && limitesPorDia.TryGetValue(data, out var proprio)
                ? proprio
                : limitePadrao;

            // Nulo é dia que não aceita jogo nenhum — o limite não passa da abertura. É a
            // guarda do próprio motor, e aqui ela ganha um segundo uso legítimo: é assim que o
            // organizador diz "domingo eu não jogo".
            //
            // ⚠️ O DIA VAZIO CONTINUA NA LISTA, e isso é requisito de tela, não capricho: é na
            // linha do dia que o organizador digita a hora de fechar. Sumir com a linha de
            // domingo no instante em que ele escreve "domingo eu não jogo" tiraria da tela o
            // único campo capaz de desfazer aquilo.
            var rodadas = GradeDeJogos.RodadasPorDia(abre, limite, duracaoMinutos) ?? 0;

            // Rodada a rodada, porque a capacidade de cada uma depende de quem está aberta
            // naquele minuto — a quadra alugada entra às 8h e sai às 14h. As quadras enchem
            // antes de o relógio andar (regra do GradeDeJogos.Horarios), então o último jogo
            // do dia é a última rodada em que alguém entrou.
            int vagasDoDia = 0, jogosDoDia = 0;
            TimeSpan? ultimoJogoDoDia = null;
            // QUANTAS QUADRAS ABREM NO DIA, e até quando (02/12/2026): é o que a tela do Dia a dia
            // mostra ao lado das rodadas — sem isso, o domingo do 3ª Etapa EPT dizia "19 rodadas" e
            // cabiam 30 jogos em 2 quadras, sem dizer que elas fechavam às 19h40.
            int rodadasComQuadra = 0, maisAbertas = 0;
            TimeSpan? ultimaRodadaAberta = null;
            for (int r = 0; r < rodadas; r++)
            {
                var hora = abre + TimeSpan.FromMinutes(r * duracaoMinutos);

                // Nulo = nenhuma quadra tem janela → todas abertas. Limitado ao número de
                // quadras pelo MESMO motivo de VagasDaGrade: é ele que manda em quantas vagas
                // cada rodada tem.
                int abertas = Math.Min(sedes.QuadrasAbertasEm(data.Add(hora)) ?? quantasQuadras, quantasQuadras);
                vagasDoDia += abertas;
                if (abertas > 0)
                {
                    rodadasComQuadra++;
                    ultimaRodadaAberta = hora;
                    maisAbertas = Math.Max(maisAbertas, abertas);
                }

                int entram = Math.Min(abertas, Math.Max(restantes, 0));
                if (entram == 0) continue;

                jogosDoDia += entram;
                restantes -= entram;
                ultimoJogoDoDia = hora;
            }

            dias.Add(new Dia(
                data, abre, limite, rodadas, vagasDoDia, jogosDoDia,
                GradeDeJogos.UltimoInicioDoDia(abre, limite, duracaoMinutos),
                ultimoJogoDoDia)
            {
                RodadasComQuadra = rodadasComQuadra,
                QuadrasAbertas = maisAbertas,
                // Só quando as quadras fecham ANTES do último horário do dia — é o que precisa de aviso.
                QuadrasFecham = rodadasComQuadra > 0 && ultimaRodadaAberta is TimeSpan fecham
                                && rodadas > 0 && fecham < abre + TimeSpan.FromMinutes((rodadas - 1) * duracaoMinutos)
                    ? fecham : null,
            });

            vagas += vagasDoDia;
            rodadasTotais += rodadas;

            if (ultimoJogoDoDia != null) ultimoJogo = data.Add(ultimoJogoDoDia.Value);
        }

        int alocados = totalDeJogos - Math.Max(restantes, 0);
        int faltam = Math.Max(restantes, 0);
        int margem = GradeDeJogos.MargemDeHorarios(quantasQuadras);

        // ⚠️ QUANTAS QUADRAS FECHARIAM O PRAZO: rodada NÃO depende de quadra — quem manda no
        // número de rodadas é o relógio (abertura, limite, duração). Quadra só multiplica as
        // vagas de cada rodada. Por isso a resposta é uma divisão, e não uma busca.
        //
        // Sem prazo não há o que fechar: a grade avança sozinha, e responder um número aqui
        // seria inventar uma cobrança que ninguém fez.
        //
        // ⚠️ COM JOGO FALTANDO, A CONTA PARTE DAS QUADRAS DE VERDADE (02/12/2026). A divisão supunha toda
        // quadra aberta o calendário inteiro; com janela (as do 3ª Etapa EPT fecham domingo 19h40) a
        // tela dizia "Faltam 4 jogos" e "2 quadras — 0 a mais" lado a lado. O que falta, dividido pelo
        // que uma quadra a mais (o fim de semana todo) rende, é quantas a mais.
        int quadrasNecessarias = ate == null || rodadasTotais <= 0
            ? quantasQuadras
            : restantes > 0
                ? quantasQuadras + (restantes + rodadasTotais - 1) / rodadasTotais
                : (totalDeJogos + rodadasTotais - 1) / rodadasTotais;

        return new Plano
        {
            Dias = dias,
            TotalDeJogos = totalDeJogos,
            Quadras = quantasQuadras,
            DuracaoMinutos = duracaoMinutos,
            Vagas = vagas,
            Alocados = alocados,
            Faltam = faltam,
            Sobram = Math.Max(vagas - totalDeJogos, 0),
            Margem = margem,
            FolgaSuficiente = vagas - totalDeJogos >= margem,
            QuadrasNecessarias = quadrasNecessarias,
            HorariosExtras = faltam,
            MinutosExtras = faltam * duracaoMinutos,
            PrazoDefinido = ate != null,
            UltimoJogoComeca = ultimoJogo,
            UltimoJogoTermina = ultimoJogo?.AddMinutes(duracaoMinutos),
            DiaSemHoraPraAcabar = dias.Count == 0 || dias.TrueForAll(d => d.Rodadas == 0),
        };
    }

    // A TERCEIRA SAÍDA DO "FALTAM" (02/12/2026, mockup aprovado pelo Felipe): em vez de alugar horário
    // avulso ou outra quadra, ficar mais tempo com as que já fecham cedo no ÚLTIMO dia. Quantas quadras
    // fecham antes do expediente daquele dia e até que horas precisariam ficar pra caber o que falta —
    // nulo quando não falta nada, ou quando nem até o fim do expediente daria.
    public static (int Quadras, TimeSpan Ate)? EstenderUltimoDia(Plano plano, IReadOnlyList<Quadra> quadras, int duracaoMinutos)
    {
        if (plano.Faltam <= 0 || !plano.PrazoDefinido) return null;
        var ultimo = plano.Dias.LastOrDefault(d => d.Rodadas > 0);
        if (ultimo == null) return null;

        var fimDoExpediente = ultimo.UltimoComeca ?? ultimo.Limite;
        // As horas em que fecham, das que fecham antes do expediente acabar naquele dia.
        var fechamCedo = quadras
            .SelectMany(q => q.DisponivelAte is DateTime fecha && fecha.Date == ultimo.Data.Date
                             && fecha.TimeOfDay < fimDoExpediente
                ? new[] { fecha.TimeOfDay } : Array.Empty<TimeSpan>())
            .ToList();
        if (fechamCedo.Count == 0) return null;

        int duracao = duracaoMinutos > 0 ? duracaoMinutos : 50;
        int rodadasAMais = (plano.Faltam + fechamCedo.Count - 1) / fechamCedo.Count;
        var ate = fechamCedo.Max() + TimeSpan.FromMinutes(rodadasAMais * duracao);
        return ate <= fimDoExpediente ? (fechamCedo.Count, ate) : null;
    }

    // Quantos jogos ESTA quadra comporta no calendário planejado — a coluna "Rende" da tela.
    public static int VagasDaQuadra(DateTime inicio, TimeSpan aberturaDiasSeguintes, TimeSpan limitePadrao,
        Quadra quadra, int duracaoMinutos, DateTime ate,
        IReadOnlyDictionary<DateTime, TimeSpan>? limitesPorDia = null,
        IReadOnlyDictionary<DateTime, TimeSpan>? aberturasPorDia = null) =>
        // A MESMA conta do plano, com esta quadra sozinha: o "Rende" da linha e o "Cabem" do Dia a dia
        // não podem discordar. (ContagemDeQuadrasDoPlanejamentoTests, 02/12/2026)
        VagasDaQuadraPorDia(inicio, aberturaDiasSeguintes, limitePadrao, quadra, duracaoMinutos, ate,
            limitesPorDia, aberturasPorDia).Sum();

    // O mesmo, dia a dia — o "7 · 19 · 15" embaixo do "Rende" da quadra.
    public static List<int> VagasDaQuadraPorDia(DateTime inicio, TimeSpan aberturaDiasSeguintes, TimeSpan limitePadrao,
        Quadra quadra, int duracaoMinutos, DateTime ate,
        IReadOnlyDictionary<DateTime, TimeSpan>? limitesPorDia = null,
        IReadOnlyDictionary<DateTime, TimeSpan>? aberturasPorDia = null) =>
        // ⚠️ A JANELA DAS SEDES É CHAVEADA PELO NOME (SedesDoTorneio.Montar descarta quadra sem nome),
        // e a quadra que ainda vai ser adicionada não tem nome — o "+N jogos" dela saía com a janela
        // jogada fora (+45 onde a janela rende 41, 02/12/2026). Aqui ela é a única da conta, então
        // um nome fixo basta.
        Montar(inicio, aberturaDiasSeguintes, limitePadrao,
            new[] { new Quadra { Nome = "quadra da conta", DisponivelDe = quadra.DisponivelDe, DisponivelAte = quadra.DisponivelAte } },
            duracaoMinutos, totalDeJogos: 0, ate: ate, limitesPorDia: limitesPorDia, aberturasPorDia: aberturasPorDia)
            .Dias.Select(d => d.Vagas).ToList();

    /// <summary>A linha "adicionar quadra" já preenchida, a partir do que o torneio tem.</summary>
    public sealed record ProximaQuadra(string Nome, int? ClubeId, DateTime? De, DateTime? Ate);

    /// <summary>
    /// O que sugerir na linha de adicionar: o nome seguindo a numeração da última quadra, e o
    /// MESMO local e janela dela.
    /// </summary>
    // 🗣️ Felipe: "deixe essa tela mais fácil de preencher (…) quando adicionar um novo, colocar
    // a data próxima, coisas assim". Quem cadastra a Radar 2 acabou de cadastrar a Radar 1, no
    // mesmo lugar e no mesmo horário — herdar os três campos é o que transforma quatro
    // preenchimentos em zero.
    //
    // ⚠️ O NOME SUGERIDO NÃO PODE COLIDIR com nenhum já existente: nome é identidade
    // (Services/NomeDeQuadraUnico), e entregar de bandeja um nome que o próprio salvamento
    // recusa seria a tela empurrando o organizador pro erro.
    public static ProximaQuadra SugerirProximaQuadra(IReadOnlyList<Quadra> quadras)
    {
        var ultima = quadras.Count > 0 ? quadras[^1] : null;
        if (ultima == null) return new ProximaQuadra("Quadra 1", null, null, null);

        var usados = quadras.Select(q => (q.Nome ?? "").Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new ProximaQuadra(
            ProximoNomeLivre(ultima.Nome ?? "", usados),
            ultima.ClubeId, ultima.DisponivelDe, ultima.DisponivelAte);
    }

    // "Radar 1" → "Radar 2"; "Central" → "Central 2". Se o resultado já existe, segue somando
    // — dois cliques em "adicionar" sem recarregar a página não podem propor o mesmo nome.
    private static string ProximoNomeLivre(string ultimo, ISet<string> usados)
    {
        var nome = ultimo.Trim();

        // O número do FIM, se houver: "Arena Loja 7" vira "Arena Loja 8", e o 7 do meio de um
        // nome qualquer não é tocado.
        int corte = nome.Length;
        while (corte > 0 && char.IsAsciiDigit(nome[corte - 1])) corte--;

        // ⚠️ A LETRA VEM ANTES DO NÚMERO, porque é o nome que o sistema dá sozinho: o `Create`
        // batiza as quadras de "Quadra A".."Quadra Z". Num torneio que nunca renomeou nada, a
        // última é "Quadra B" e a sugestão certa é "Quadra C" — não "Quadra B 2".
        if (corte == nome.Length && nome.Length >= 2 && nome[^1] is >= 'A' and < 'Z' && nome[^2] == ' ')
        {
            var comLetra = nome[..^1] + (char)(nome[^1] + 1);
            if (!usados.Contains(comLetra)) return comLetra;
        }

        string prefixo;
        int proximo;
        if (corte < nome.Length && int.TryParse(nome[corte..], out var numero))
        {
            prefixo = nome[..corte];
            proximo = numero + 1;
        }
        else
        {
            prefixo = nome + " ";
            proximo = 2;
        }

        // Teto de segurança: o torneio tem no máximo 26 quadras, então o laço não passa disso
        // na prática — o limite existe pra nunca virar laço infinito por dado inesperado.
        for (int tentativa = 0; tentativa < 100; tentativa++)
        {
            var candidato = prefixo + (proximo + tentativa);
            if (!usados.Contains(candidato)) return candidato;
        }

        return prefixo + (proximo + 100);
    }

    /// <summary>
    /// Lê os limites por dia da tela, no formato <c>yyyy-MM-dd=HH:mm</c> separados por <c>;</c>.
    /// </summary>
    // Uma string só, e não um par de vetores, porque ela atravessa uma URL de GET: vetor
    // paralelo que chega meio preenchido casaria o dia de um com a hora de outro, em silêncio.
    // Entrada ilegível é IGNORADA em vez de estourar — o valor vem do navegador, e derrubar a
    // tela de planejamento por causa de um caractere trocado seria trocar informação por erro.
    public static IReadOnlyDictionary<DateTime, TimeSpan> LerLimites(string? texto)
    {
        var limites = new Dictionary<DateTime, TimeSpan>();
        if (string.IsNullOrWhiteSpace(texto)) return limites;

        foreach (var pedaco in texto.Split([';', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            var partes = pedaco.Split('=');
            if (partes.Length != 2) continue;

            if (!DateTime.TryParseExact(partes[0].Trim(), "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia))
                continue;

            if (!TimeSpan.TryParseExact(partes[1].Trim(), [@"hh\:mm", @"h\:mm", @"hh\:mm\:ss", @"h\:mm\:ss"],
                    CultureInfo.InvariantCulture, out var hora))
                continue;

            limites[dia.Date] = hora;
        }

        return limites;
    }
}
