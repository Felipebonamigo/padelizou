using Padelizou.Models;

namespace Padelizou.Services;

// AS REGRAS DA RESERVA DE HORÁRIO (Models/ReservaDeHorario), num lugar só (10/09/2026).
//
// A reserva é a troca de horário feita numa eliminatória que ainda não nasceu. Três leitores
// obedecem a ela e precisam dizer a mesma coisa: a prévia (ProximasFasesDaChave.Agendar), o robô
// que cria a rodada (RoboDoChaveamento.AgendarNaGradeAsync) e o reencaixe que o robô faz quando
// outra categoria avança. O que os três têm em comum mora aqui — a numeração do jogo, a régua de
// validade e a aplicação ao jogo real.
public static class ReservasDeHorario
{
    // As reservas de um torneio. Pela categoria, e não por uma coluna TorneioId: a categoria é
    // obrigatória na reserva e já sabe o torneio dela. Traduzida pro SQL em ReservaDeHorarioTests.
    public static IQueryable<ReservaDeHorario> DoTorneio(DbPadelContext db, int torneioId) =>
        db.ReservasDeHorario.Where(r => r.Categoria.TorneioId == torneioId);

    // A reserva VALE se não vier antes de a fase anterior da própria categoria acabar — antes
    // disso os dois lados do jogo ainda podem estar em quadra. `abreARodada` é esse piso
    // (GradeDeJogos.AberturaDaProximaFase do último jogo da fase anterior); nulo é a categoria
    // sem fase anterior marcada, e aí não há o que esperar.
    //
    // ⚠️ É a ÚNICA régua que a reserva respeita. A barreira de posto entre categorias ela
    // atravessa de propósito: entre categorias são pessoas diferentes, e a ordem das fases é
    // preferência do torneio — o organizador que reservou é quem decide a preferência.
    // ⚠️ E NUNCA NO PASSADO (13/09/2026). Os dois furos que esta linha tinha custaram caro no
    // 2ª Etapa ER PADEL TOUR: semifinais nascidas no domingo de manhã foram parar em sábado
    // 13:00 e 13:50 — antes das próprias quartas, em slots que estavam vazios só porque o
    // torneio começou 17:10.
    //
    //   1. PISO NULO ERA SALVO-CONDUTO: `abreARodada is not DateTime` devolvia `true` sem
    //      olhar mais nada. "Não há fase anterior a esperar" nunca quis dizer "pode ser ontem".
    //   2. NÃO EXISTIA A PERGUNTA "isso já passou?".
    //
    // ⚠️ O PISO É O RELÓGIO DO TORNEIO, E NÃO `DateTime.Now` — e a diferença não é detalhe.
    // Comparar com o relógio de parede quebra todo torneio cuja grade não é "hoje": a suíte
    // inteira monta torneios em julho/2026, e quatro testes de reserva legítima caíram na
    // primeira tentativa desta correção. O que importa não é que horas são no mundo, é ATÉ ONDE
    // O TORNEIO JÁ CHEGOU — o fim do último jogo que aconteceu ou está em quadra.
    //
    // Reserva anterior a isso é reserva de um horário que o torneio já deixou pra trás.
    //
    // Nulo mantém o comportamento antigo, pra quem projeta sem torneio em andamento (a prévia
    // do sorteio, que desenha um torneio que ainda vai acontecer inteiro).
    public static bool Vale(DateTime reservado, DateTime? abreARodada, DateTime? relogioDoTorneio = null)
    {
        if (relogioDoTorneio is DateTime jaPassou && reservado < jaPassou) return false;

        return abreARodada is not DateTime abre || reservado >= abre;
    }

    // ATÉ ONDE O TORNEIO JÁ CHEGOU: o horário do último jogo que já aconteceu ou está em quadra.
    // Nulo = nada rolou ainda, e aí não há passado nenhum pra proteger.
    //
    // ⚠️ O RESOLVIDO ANTES DA HORA CONTA PELA HORA EM QUE FOI (25/12/2026): o jogo das 18h adiantado, ou
    // com W.O., às 13h30 não leva o torneio até as 18h — e, levando, toda promessa entre um e outro
    // deixava de valer. Atraso continua sem mexer em nada: vale a hora prevista.
    public static DateTime? RelogioDoTorneio(IEnumerable<Partida> jogos) =>
        jogos
            .Where(p => (p.Status == "Finalizada" || p.Status == "AoVivo") && p.HorarioPrevisto != null)
            .Select(p => (p.HorarioFimReal ?? p.HorarioInicioReal) is { } real && real < p.HorarioPrevisto
                ? real : p.HorarioPrevisto)
            .DefaultIfEmpty(null)
            .Max();

    // O NÚMERO de cada jogo de mata-mata dentro da fase dele ("Quartas de Final 2"), por Id —
    // a ordem em que o robô grava a rodada, e a mesma com que a prévia e a tela citam o jogo
    // ("Vencedor Quartas de Final 2"). É a chave da reserva do lado do jogo real.
    public static Dictionary<int, int> NumeroNaFase(IEnumerable<Partida> partidas) =>
        NumeroNaFase(partidas.Select(p => (p.Id, p.CategoriaId, p.Fase, p.NumeroNaFase)));

    // Os jogos de UMA fase na ORDEM DO QUADRO — a ordem oficial, que desde 13/09/2026 não é
    // mais a de criação. Os sete pontos que liam `OrderBy(p => p.Id)` passam por aqui.
    //
    // ⚠️ `daCategoria` tem que ser a categoria INTEIRA (ou ao menos a fase inteira): numerar
    // um recorte faz a Semifinal 2 virar "Semifinal 1", que é o mesmo defeito que a sobrecarga
    // de tuplas existe pra evitar.
    // Os jogos de mata-mata de uma categoria na ordem do quadro DENTRO DE CADA FASE. Serve a
    // quem compara posição a posição contra o desenho do cruzamento (o painel e a ação de
    // "Refazer como previsto"), que só olham uma fase de cada vez.
    public static List<Partida> PorNumeroNaFase(IEnumerable<Partida> jogos)
    {
        var todos = jogos as IReadOnlyCollection<Partida> ?? jogos.ToList();
        var numero = NumeroNaFase(todos);
        return todos
            .OrderBy(p => numero.TryGetValue(p.Id, out var n) ? n : int.MaxValue)
            .ThenBy(p => p.Id)
            .ToList();
    }

    public static List<Partida> NaOrdemDaFase(IEnumerable<Partida> daCategoria, string fase)
    {
        var todos = daCategoria as IReadOnlyCollection<Partida> ?? daCategoria.ToList();
        var numero = NumeroNaFase(todos);
        return todos
            .Where(p => p.Fase == fase)
            .OrderBy(p => numero.TryGetValue(p.Id, out var n) ? n : int.MaxValue)
            .ThenBy(p => p.Id)
            .ToList();
    }

    // A MESMA conta a partir só do que ela precisa (Id, categoria, fase) — 10/09/2026.
    //
    // ⚠️ Existe porque o número TEM QUE SAIR DA GRADE INTEIRA DO TORNEIO, e a tela de jogos
    // carrega uma lista já recortada (por time e por categoria isso vira SQL, antes de qualquer
    // lista existir). Numerar o recorte faz a Semifinal 2 aparecer escrita "Semifinal 1" — e a
    // prévia, que não é recortada, continuar citando "Vencedor Semifinal 2". A referência
    // apontando pro jogo errado é pior que não numerar.
    public static Dictionary<int, int> NumeroNaFase(IEnumerable<(int Id, int CategoriaId, string Fase)> jogos) =>
        NumeroNaFase(jogos.Select(j => (j.Id, j.CategoriaId, j.Fase, (int?)null)));

    // ⚠️ O NÚMERO GRAVADO MANDA, e quem não tem é numerado por Id nas sobras — 13/09/2026.
    //
    // Desde que o jogo pode nascer fora de ordem (`Partida.NumeroNaFase`), a posição por Id
    // deixou de ser a verdade. Mas o acervo inteiro tem número nulo, então a dedução antiga
    // precisa continuar valendo palavra por palavra pra quem não tem.
    //
    // ⚠️ E A FASE PODE ESTAR MISTA por uma janela só: os jogos criados ANTES desta mudança
    // (nulos) e os criados depois (numerados) na mesma fase. Isso tem conserto exato, e não
    // aproximado: o `break` de antes garantia que os sem número são os PRIMEIROS do quadro,
    // então dar a eles as menores sobras, em ordem de Id, recoloca cada um no seu lugar.
    public static Dictionary<int, int> NumeroNaFase(
        IEnumerable<(int Id, int CategoriaId, string Fase, int? Numero)> jogos) =>
        jogos
            .Where(j => ChaveamentoMataMata.EhFaseDeMataMata(j.Fase))
            .GroupBy(j => new { j.CategoriaId, j.Fase })
            .SelectMany(NumerarAFase)
            .ToDictionary(x => x.Id, x => x.Numero);

    private static IEnumerable<(int Id, int Numero)> NumerarAFase(
        IEnumerable<(int Id, int CategoriaId, string Fase, int? Numero)> daFase)
    {
        var lista = daFase.OrderBy(j => j.Id).ToList();
        var ocupados = lista.Where(j => j.Numero is int).Select(j => j.Numero!.Value).ToHashSet();

        int proximaSobra = 1;
        foreach (var jogo in lista)
        {
            if (jogo.Numero is int gravado)
            {
                yield return (jogo.Id, gravado);
                continue;
            }

            while (ocupados.Contains(proximaSobra)) proximaSobra++;
            ocupados.Add(proximaSobra);
            yield return (jogo.Id, proximaSobra);
        }
    }

    // O resultado de aplicar as reservas aos jogos reais: quem ficou com a hora da reserva (os
    // "intocados" do encaixe que vem depois — quem foi reservado não disputa vaga, e os outros
    // desviam dele) e as reservas que MORRERAM (o jogo saiu delas; quem chama apaga).
    public sealed record Aplicacao(List<Partida> Reservados, List<ReservaDeHorario> Mortas);

    // Dá a cada jogo real sem hora que tem reserva válida o horário e a quadra dela.
    //
    // ⚠️ A RESERVA SÓ VALE ENQUANTO O JOGO ESTIVER NELA (revisão adversarial, 10/09/2026). O jogo
    // que já nasceu e está em OUTRO horário saiu da reserva por decisão de alguém — a troca de
    // horário feita depois de ele nascer —, e reaplicar a reserva no reencaixe seguinte desfazia
    // essa troca calada e punha o jogo de volta numa quadra que agora é de outro. Esse jogo segue
    // como qualquer fora de ordem, e a reserva dele morre. Quem está na hora da reserva fica onde
    // está, com a quadra que TEM (mudar de quadra depois de nascer também é decisão de alguém).
    //
    // ⚠️ A AGENDA DA PESSOA NÃO DERRUBA A RESERVA (22/11/2026). Derrubava desde 10/09 — a reserva
    // que punha alguém em duas quadras morria e o jogo ia pra grade, que o largou depois da própria
    // semifinal na Wallau. Agora o prometido fica e o organizador é avisado (ver RoboDoChaveamento).
    // A MÃO DO ORGANIZADOR VIRA A PROMESSA (22/11/2026, Wallau). 🗣️ Felipe: *"se foi movido pelo
    // organizador, não mova novamente"*. Até aqui mexer num jogo de mata-mata já nascido (hora,
    // troca, quadra) matava a reserva dele no reencaixe seguinte — e sem reserva ele virava "fora de
    // ordem" na primeira rodada que nascesse em QUALQUER categoria, e o robô o remarcava. Agora quem
    // move chama isto: a reserva do jogo passa a ser o horário e a quadra que ele tem, e `Aplicar`
    // o trata como reservado dali em diante.
    //
    // `daCategoria` são os jogos da categoria inteira (o número na fase depende da fase toda — ver
    // `NumeroNaFase`). Jogo de grupo não tem reserva (o reencaixe nunca o alcança) e fica de fora.
    public static void FixarNaMao(DbPadelContext ctx, Partida jogo, IEnumerable<Partida> daCategoria)
    {
        if (!ChaveamentoMataMata.EhFaseDeMataMata(jogo.Fase) || jogo.HorarioPrevisto is not DateTime horario) return;
        if (!NumeroNaFase(daCategoria.Where(p => p.CategoriaId == jogo.CategoriaId))
                .TryGetValue(jogo.Id, out var numero)) return;

        var reserva = ctx.ReservasDeHorario.Local.FirstOrDefault(r =>
                          r.CategoriaId == jogo.CategoriaId && r.Fase == jogo.Fase && r.Numero == numero)
                      ?? ctx.ReservasDeHorario.FirstOrDefault(r =>
                          r.CategoriaId == jogo.CategoriaId && r.Fase == jogo.Fase && r.Numero == numero);
        if (reserva == null)
        {
            reserva = new ReservaDeHorario { CategoriaId = jogo.CategoriaId, Fase = jogo.Fase, Numero = numero };
            ctx.ReservasDeHorario.Add(reserva);
        }

        reserva.Horario = horario;
        reserva.NomeQuadra = jogo.NomeQuadra;
        reserva.OrdemNoHorario = jogo.OrdemNoHorario;
    }

    public static Aplicacao Aplicar(IEnumerable<Partida> jogos, Func<Partida, int> numeroDe,
        IReadOnlyCollection<ReservaDeHorario> reservas, Func<Partida, DateTime?> abreARodadaDe,
        DateTime? relogioDoTorneio = null)
    {
        var reservados = new List<Partida>();
        var mortas = new List<ReservaDeHorario>();
        if (reservas.Count == 0) return new Aplicacao(reservados, mortas);

        var porChave = reservas.ToDictionary(r => (r.CategoriaId, r.Fase, r.Numero));

        foreach (var jogo in jogos)
        {
            if (!porChave.TryGetValue((jogo.CategoriaId, jogo.Fase, numeroDe(jogo)), out var reserva)) continue;

            if (jogo.HorarioPrevisto is DateTime atual && atual != reserva.Horario)
            {
                mortas.Add(reserva);
                continue;
            }

            // ⚠️ O JOGO QUE JÁ ESTÁ NA HORA DA RESERVA FICA, MESMO ATRASADO (22/11/2026). A régua de
            // validade (fase anterior / relógio do torneio) existe pra reserva virar horário de jogo
            // NOVO. Aplicada a quem já nasceu nela, o jogo que atrasou e ainda não entrou em quadra
            // perdia a reserva e o robô o remarcava sozinho — 🗣️ *"se foi movido pelo organizador,
            // não mova novamente"*. Quem está na reserva é reservado, ponto.
            if (jogo.HorarioPrevisto == null
                && !Vale(reserva.Horario, abreARodadaDe(jogo), relogioDoTorneio)) continue;

            if (jogo.HorarioPrevisto == null)
            {
                // A pessoa em outro jogo no mesmo minuto NÃO derruba a reserva (22/11/2026): o
                // prometido fica, e o organizador é avisado na aba Jogos. Ver RoboDoChaveamento.
                jogo.HorarioPrevisto = reserva.Horario;
                jogo.NomeQuadra = reserva.NomeQuadra;
                // A POSIÇÃO DENTRO DO HORÁRIO VEM JUNTO (10/09/2026, Services/OrdemNoHorario): a
                // fila que o organizador montou na prévia sumiria no instante em que o jogo passa
                // a existir — e ele nasceria no fim do horário, sem nada na tela explicando.
                jogo.OrdemNoHorario = reserva.OrdemNoHorario;
            }

            reservados.Add(jogo);
        }

        return new Aplicacao(reservados, mortas);
    }

    // Quem reservou ESTE slot (hora + quadra) entre os jogos que ainda vão nascer — o dono que o
    // "mudar de quadra" precisa enxergar (revisão adversarial, 10/09/2026): olhando só os jogos
    // reais, a quadra reservada parecia livre, o jogo real ia pra lá e a final nascia em cima dele.
    public static ReservaDeHorario? QuemReservou(IEnumerable<ReservaDeHorario> reservas,
        ISet<(int CategoriaId, string Fase, int Numero)> jogosQueExistem, DateTime? horario, string? quadra) =>
        horario == null || quadra == null
            ? null
            : reservas.FirstOrDefault(r => !JaNasceu(jogosQueExistem, r)
                                        && r.Horario == horario && r.NomeQuadra == quadra);

    // As reservas que a prévia NÃO CONSEGUIU HONRAR: o jogo previsto delas não saiu no horário
    // reservado (a fase anterior passou dele) — ou nem saiu. Depois de uma troca de horário, são
    // as reservas que a troca matou (revisão adversarial, 10/09/2026): sem isto elas ficavam no
    // banco, prévia e robô as ignoravam, e o organizador só descobria olhando.
    public static List<ReservaDeHorario> QueNaoValemMais(IEnumerable<ReservaDeHorario> reservas,
        ISet<(int CategoriaId, string Fase, int Numero)> jogosQueExistem,
        IReadOnlyList<ProximasFasesDaChave.JogoQueVem> projetados) =>
        reservas
            .Where(r => !JaNasceu(jogosQueExistem, r)
                     && !projetados.Any(j => j.CategoriaId == r.CategoriaId && j.Fase == r.Fase
                                          && j.Numero == r.Numero && j.Horario == r.Horario))
            .ToList();

    // Como a mensagem chama o jogo de uma reserva: "3ª Feminina · Final", "4ª Masculina · Semifinal 2".
    public static string Rotulo(ReservaDeHorario reserva, string? categoria) =>
        $"{categoria ?? $"categoria {reserva.CategoriaId}"} · " +
        (reserva.Fase == "Final" ? reserva.Fase : $"{reserva.Fase} {reserva.Numero}");

    // OS JOGOS DE MATA-MATA QUE JÁ EXISTEM, por (categoria, fase, NÚMERO) — 14/11/2026.
    //
    // 🕳️ Era por (categoria, fase), na premissa "uma fase nasce inteira". Não nasce desde que o
    // jogo pode nascer fora de ordem: no THE LAST DANCE a Semifinal 1 da 5ª nasceu com a Quartas 2
    // ainda em quadra, e a reserva da Semifinal 2 passou a ser lida como consumida — a prévia a
    // ignorava e a troca ⇄ entre as duas semis era recusada culpando a "fase anterior"
    // (ReservaNaFaseQueNasceuPelaMetadeTests).
    public static HashSet<(int CategoriaId, string Fase, int Numero)> JogosQueExistem(IEnumerable<Partida> jogos)
    {
        var lista = jogos as IReadOnlyCollection<Partida> ?? jogos.ToList();
        var numero = NumeroNaFase(lista);
        return lista.Where(p => numero.ContainsKey(p.Id))
            .Select(p => (p.CategoriaId, p.Fase, numero[p.Id]))
            .ToHashSet();
    }

    public static bool JaNasceu(ISet<(int CategoriaId, string Fase, int Numero)> jogosQueExistem, ReservaDeHorario r) =>
        jogosQueExistem.Contains((r.CategoriaId, r.Fase, r.Numero));

    // As reservas de jogos que AINDA VÃO NASCER, na forma de jogos marcados — pra que o encaixe
    // dos outros não ocupe o slot delas enquanto o jogo não existe.
    //
    // 🕳️ Sem isto: a Final da A está reservada pras 22h na Quadra Central; a Semifinal da B nasce
    // antes e o encaixe, que só enxerga o banco, a põe justamente às 22h na Quadra Central. Quando
    // a Final da A nasce, são dois jogos na mesma quadra no mesmo minuto. A prévia já reserva o
    // slot antes de qualquer cadeia passar por ele; o encaixe de verdade precisa da mesma coisa.
    //
    // `jogosQueExistem` é por JOGO (ver JogosQueExistem): a reserva de um jogo que já existe foi
    // consumida e não toma quadra de ninguém; a do jogo-irmão que ainda não nasceu continua valendo.
    //
    // ⚠️ SÃO OBJETOS DE MEMÓRIA, NUNCA DO CONTEXTO: entram só como `jaMarcados` do encaixe e não
    // podem ser adicionados nem salvos. As duplas ficam em zero de propósito — `Ocupantes(0)` vira
    // a "pessoa 0", que não existe (pessoa de verdade tem Id positivo; dupla sem gente vira o
    // negativo do Id dela), então o fantasma bloqueia a QUADRA e a VAGA do horário, e ninguém.
    public static List<Partida> AindaPorNascer(IEnumerable<ReservaDeHorario> reservas,
        ISet<(int CategoriaId, string Fase, int Numero)> jogosQueExistem,
        Func<int, string, DateTime?> abreARodadaDe) =>
        reservas
            .Where(r => !JaNasceu(jogosQueExistem, r)
                     && Vale(r.Horario, abreARodadaDe(r.CategoriaId, r.Fase)))
            .Select(r => new Partida
            {
                CategoriaId = r.CategoriaId,
                Fase = r.Fase,
                Status = "Agendada",
                Codigo = "reserva",
                HorarioPrevisto = r.Horario,
                NomeQuadra = r.NomeQuadra,
            })
            .ToList();
}
