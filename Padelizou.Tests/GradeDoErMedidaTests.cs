using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using padelizou.Models;
using Padelizou.Services;
using Xunit.Abstractions;

namespace Padelizou.Tests;

// A GRADE DO ER, MEDIDA — não afirmada.
//
// 🗣️ Felipe, 09/09/2026, no Conferir grade do Er em produção, logo depois de um "Refazer grade"
// com o build-880: *17 pontos* — 14 "jogos seguidos" (6 com ZERO horário de folga), 1 impedimento
// ("Dupla 589 joga 11/09 às 19:40, dentro do impedimento Sexta à noite"), 1 concentração e o
// retardatário. *"no botão de recalcular horarios precisa ver isso, respeitar os impedimentos e
// os jogos seguidos"*.
//
// Este arquivo monta um torneio do TAMANHO e da FORMA do Er (64 duplas em 12 categorias, cinco
// quadras em casa o fim de semana inteiro e duas alugadas só na manhã de sábado, 3ª e 4ª presas
// em casa, gente com impedimento, gente concentrada, gente em duas categorias), sorteia pelo
// caminho de verdade (GerarChaves) e passa o Conferir grade em cima. Os números aqui são o que
// a régua promete de verdade; mexer no encaixe sem medir aqui é como as três tentativas
// piores de DescansoNaGradeTests nasceram.
public class GradeDoErMedidaTests
{
    private readonly ITestOutputHelper _saida;
    public GradeDoErMedidaTests(ITestOutputHelper saida) => _saida = saida;

    private static readonly DateTime Sexta = new(2026, 9, 11, 18, 0, 0);
    private static readonly DateTime Sabado = new(2026, 9, 12);

    private static (Torneio torneio, Jogador organizador) MontarOEr(DbPadelContext ctx)
    {
        var organizador = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        ctx.Jogadores.Add(organizador);

        var er = new Clube { Nome = "Er Padel" };
        var radar = new Clube { Nome = "Radar" };
        ctx.Clubes.AddRange(er, radar);
        ctx.SaveChanges();

        var torneio = new Torneio
        {
            Nome = "2ª Etapa ER PADEL TOUR", Codigo = "EPT2",
            Status = "Chaves em Sorteio",
            ClubeId = er.Id,
            DataInicio = Sexta, DataFim = Sabado.AddDays(1),
            HoraInicioDoDia = new TimeSpan(18, 0, 0),
            HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0),
            HoraFimDoDia = new TimeSpan(23, 0, 0),
            QuantidadeQuadras = 7,
            TempoPrevistoPartidaMinutos = 50,
        };
        ctx.Torneios.Add(torneio);
        ctx.SaveChanges();

        for (int i = 1; i <= 5; i++)
            ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = $"Arena {i}", ClubeId = er.Id });
        for (int i = 1; i <= 2; i++)
            ctx.Quadras.Add(new Quadra
            {
                TorneioId = torneio.Id, Nome = $"Radar {i}", ClubeId = radar.Id,
                DisponivelDe = Sabado.AddHours(8), DisponivelAte = Sabado.AddHours(12).AddMinutes(10),
            });

        // 64 duplas em 12 categorias — a forma do Er (3ª e 4ª são as fortes, e ficam em casa).
        var tamanhos = new (string Nome, int Duplas, bool PresaEmCasa)[]
        {
            ("3ª Masculina", 8, true), ("4ª Masculina", 8, true), ("5ª Masculina", 8, false),
            ("6ª Masculina", 8, false), ("7ª Masculina", 4, false),
            ("3ª Feminina", 4, true), ("4ª Feminina", 4, true), ("5ª Feminina", 4, false),
            ("6ª Feminina", 4, false), ("7ª Feminina", 4, false),
            ("Mista A", 4, false), ("Mista B", 4, false),
        };

        var categorias = tamanhos.Select((t, i) => new Categoria
        {
            Nome = t.Nome, Codigo = $"C{i}", Torneio = torneio, PodeJogarNaSedeExtra = !t.PresaEmCasa,
        }).ToList();
        ctx.Categorias.AddRange(categorias);
        ctx.SaveChanges();
        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = organizador.Id });

        int proximo = 1;
        var duplas = new List<Dupla>();
        var jogadores = new List<Jogador>();
        for (int c = 0; c < categorias.Count; c++)
        {
            for (int i = 0; i < tamanhos[c].Duplas; i++)
            {
                var j1 = TestInfra.NovoJogador(proximo++);
                var j2 = TestInfra.NovoJogador(proximo++);
                jogadores.AddRange(new[] { j1, j2 });
                ctx.Jogadores.AddRange(j1, j2);
                duplas.Add(new Dupla { Categoria = categorias[c], Jogador1 = j1, Jogador2 = j2 });
            }
        }

        // Gente em DUAS categorias (3ª Masculina e Mista): é por PESSOA que o descanso conta.
        for (int i = 0; i < 4; i++)
            duplas[64 - 8 + i].Jogador1 = duplas[i].Jogador1;

        // Impedimentos e concentrações, como no Er.
        duplas[10].ImpedimentoSextaNoite = true;
        duplas[21].ImpedimentoSextaNoite = true;
        duplas[33].ImpedimentoSextaNoite = true;
        duplas[45].ImpedimentoSabadoManha = true;
        duplas[50].ImpedimentoSabadoManha = true;
        duplas[55].ImpedimentoSabadoTarde = true;
        duplas[3].ConcentrarJogosEm = TurnoDeConcentracao.SextaNoite;
        duplas[17].ConcentrarJogosEm = TurnoDeConcentracao.SextaNoite;
        duplas[26].ConcentrarJogosEm = TurnoDeConcentracao.SextaNoite;
        duplas[40].ConcentrarJogosEm = TurnoDeConcentracao.SextaNoite;
        duplas[36].ConcentrarJogosEm = TurnoDeConcentracao.SabadoManha;
        duplas[58].ConcentrarJogosEm = TurnoDeConcentracao.SabadoManha;

        ctx.Duplas.AddRange(duplas);
        ctx.SaveChanges();

        return (torneio, organizador);
    }

    private static List<AuditoriaDaGrade.Achado> _ultimosAchados = new();

    private static async Task<Dictionary<string, int>> ConferirAsync(DbPadelContext ctx, int torneioId)
    {
        var torneio = await ctx.Torneios
            .Include(t => t.Categorias).ThenInclude(c => c.Duplas).ThenInclude(d => d.Jogador1)
            .Include(t => t.Categorias).ThenInclude(c => c.Duplas).ThenInclude(d => d.Jogador2)
            .FirstAsync(t => t.Id == torneioId);
        var jogos = await ctx.Partidas.Where(p => p.TorneioId == torneioId).ToListAsync();
        var duplas = torneio.Categorias.SelectMany(c => c.Duplas).ToList();
        var sedes = await SedesDoTorneio.CarregarAsync(ctx, torneioId);

        var achados = AuditoriaDaGrade.Conferir(torneio, jogos, duplas, sedes);
        _ultimosAchados = achados;
        return achados.GroupBy(a => a.Regra).ToDictionary(g => g.Key, g => g.Count());
    }

    private void Relatar(string rotulo, Dictionary<string, int> contagem, int jogos)
    {
        _saida.WriteLine($"{rotulo}: {jogos} jogos; " + string.Join(", ", contagem.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
        foreach (var a in _ultimosAchados.Where(a => a.Regra != AuditoriaDaGrade.JogosSeguidos || true))
            _saida.WriteLine($"   {rotulo} · {a.Regra}: {a.Descricao}");
    }

    // Quatro sorteios, porque o sorteio é aleatório e um só mede sorte. Os números de baixo são
    // o TOTAL dos quatro — e o Refazer grade de cada um.
    [Fact]
    public async Task O_sorteio_e_o_refazer_do_Er_respeitam_impedimento_concentracao_e_descanso()
    {
        var total = new Dictionary<string, int>();
        int zeroDeFolga = 0, conflitos = 0, jogos = 0;

        void Somar(Dictionary<string, int> contagem)
        {
            foreach (var (regra, n) in contagem) total[regra] = total.GetValueOrDefault(regra) + n;
            zeroDeFolga += _ultimosAchados.Count(a => a.Regra == AuditoriaDaGrade.JogosSeguidos && a.Descricao.Contains("— 0 horário"));
        }

        for (int rodada = 1; rodada <= 4; rodada++)
        {
            using var ctx = TestInfra.NovoContexto();
            var (torneio, org) = MontarOEr(ctx);
            var controller = TestInfra.NovoTorneiosController(ctx, org.Id);

            await controller.GerarChaves(torneio.Id);
            jogos = await ctx.Partidas.CountAsync(p => p.TorneioId == torneio.Id);
            var sorteio = await ConferirAsync(ctx, torneio.Id);
            Relatar($"Sorteio {rodada}", sorteio, jogos);
            Somar(sorteio);

            await controller.RefazerGrade(torneio.Id);
            var refeito = await ConferirAsync(ctx, torneio.Id);
            Relatar($"Refazer {rodada}", refeito, jogos);
            Somar(refeito);
        }

        _saida.WriteLine("TOTAL (8 grades): " + string.Join(", ", total.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))
                         + $"; zero de folga={zeroDeFolga}");

        int impedimento = total.GetValueOrDefault(AuditoriaDaGrade.Impedimento);
        int concentracao = total.GetValueOrDefault(AuditoriaDaGrade.Concentracao);
        conflitos = total.GetValueOrDefault(AuditoriaDaGrade.RestricoesEmConflito);

        Assert.Equal(0, total.GetValueOrDefault(AuditoriaDaGrade.PessoaEmDoisJogos));
        Assert.Equal(0, total.GetValueOrDefault(AuditoriaDaGrade.SemHorario));
        Assert.Equal(0, total.GetValueOrDefault(AuditoriaDaGrade.QuadraFechada));
        // Toda violação de impedimento ou concentração tem que ser um jogo que NÃO TEM horário
        // possível — e aí a tela diz isso. Violação sem conflito é defeito do motor.
        Assert.True(impedimento + concentracao <= 2 * conflitos,
            $"violações sem conflito que as explique: impedimento={impedimento}, concentração={concentracao}, conflitos={conflitos}");
        // O DESCANSO, MEDIDO EM 10/09/2026 (4 sorteios + 4 refazeres, 44 jogos cada):
        //   • sem "quem descansou entra antes": sorteio 11-14 seguidos por grade, refazer 8-13;
        //     88 no total, 49 com ZERO horário de folga.
        //   • com a preferência (limiar cheio de 2 horários): sorteio 3-4, refazer 6-9; 46 no
        //     total, 24 com zero de folga.
        //   • com um degrau intermediário ("pelo menos 1 de folga"): 51 no total e a guarda do
        //     Americano (DescansoNaGradeTests) quebrou — descartado.
        //   • e com o Refazer lendo os jogos POR ID (a fila do sorteio, ver
        //     Refazer_grade_sem_nada_mudado_reproduz_a_grade_do_sorteio): sorteio 2-3, refazer
        //     IGUAL ao sorteio; 20 no total, 10 com zero de folga. Era esse o "Refazer sai pior".
        // Estes tetos são "não piora o que foi medido", com folga pra sorte do sorteio.
        Assert.True(total.GetValueOrDefault(AuditoriaDaGrade.JogosSeguidos) <= 40,
            $"jogos seguidos demais nas 8 grades: {total.GetValueOrDefault(AuditoriaDaGrade.JogosSeguidos)} (medido: 20 com tudo, 88 sem nada)");
        Assert.True(zeroDeFolga <= 20,
            $"jogos com ZERO horário de folga nas 8 grades: {zeroDeFolga} (medido: 10 com tudo, 49 sem nada)");
    }

    // 🕳️ A CAUSA DO "REFAZER SAI PIOR QUE O SORTEIO" (10/09/2026, medido quatro vezes antes de
    // achar): o sorteio grava os jogos NA ORDEM DA FILA (OrdemDaFila → AddRange → Ids crescentes),
    // e o Refazer lia `_context.Partidas.Where(...)` SEM ORDER BY — o banco devolve na ordem que
    // quiser (o InMemory devolvia de trás pra frente; o Postgres, depois de um UPDATE em cada
    // linha, na ordem do heap). A fila chegava embaralhada, e a intercalação que dá o descanso
    // trabalhava em cima de outra ordem. Mesmas entradas, mesmo motor, grade diferente.
    //
    // A régua: com NADA mudado entre o sorteio e o Refazer, a grade tem que sair IGUAL.
    [Fact]
    public async Task Refazer_grade_sem_nada_mudado_reproduz_a_grade_do_sorteio()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, org) = MontarOEr(ctx);
        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);

        await controller.GerarChaves(torneio.Id);
        var doSorteio = await ctx.Partidas.Where(p => p.TorneioId == torneio.Id).AsNoTracking()
            .ToDictionaryAsync(p => p.Id, p => (p.HorarioPrevisto, p.NomeQuadra));

        await controller.RefazerGrade(torneio.Id);
        var doRefazer = await ctx.Partidas.Where(p => p.TorneioId == torneio.Id).AsNoTracking()
            .ToDictionaryAsync(p => p.Id, p => (p.HorarioPrevisto, p.NomeQuadra));

        var mudaram = doSorteio.Where(par => doRefazer[par.Key].HorarioPrevisto != par.Value.HorarioPrevisto)
            .Select(par => $"#{par.Key}: {par.Value.HorarioPrevisto:dd HH:mm} → {doRefazer[par.Key].HorarioPrevisto:dd HH:mm}")
            .ToList();

        Assert.True(mudaram.Count == 0,
            $"nada mudou entre o sorteio e o Refazer, e {mudaram.Count} de {doSorteio.Count} jogos trocaram de horário: "
            + string.Join(", ", mudaram.Take(6)));
    }

    // 🕳️ O SORTEIO FURAVA O IMPEDIMENTO À TOA (22/12/2026, ~1 em 30 sorteios do Er; derrubou o CI
    // duas vezes). O plano B de SubirGruposSeFaltarHorarioAsync refaz a grade SEM o impedimento quando
    // há jogo fora do horário ou fora de ordem — e a nota contava como "fora de ordem" a quarta de
    // final no MESMO horário do último jogo de grupo, que LevasDaGrade permite de propósito (quadra
    // vazia não). Trocava 6 dessas por 4 e pagava com o impedimento de uma dupla.
    //
    // Este é um sorteio que furava de verdade, confronto por confronto, na ordem em que foi gravado.
    [Fact]
    public async Task Refazer_nao_fura_impedimento_so_porque_a_eliminatoria_divide_o_horario_com_o_ultimo_grupo()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, org) = MontarOEr(ctx);
        torneio.Status = AprovacaoDeChaves.Pendente;
        foreach (var j in SorteioQueFurava)
        {
            ctx.Partidas.Add(new Partida { Codigo = j.Codigo, TorneioId = torneio.Id, CategoriaId = j.Cat,
                Fase = j.Fase, Dupla1Id = j.D1, Dupla2Id = j.D2, Status = "Agendada" });
            await ctx.SaveChangesAsync();   // um por vez: o Id é a ordem da fila
        }
        foreach (var g in SorteioQueFurava.GroupBy(j => (j.Cat, j.Fase)))
        {
            var ids = g.SelectMany(j => new[] { j.D1, j.D2 }).ToHashSet();
            ctx.Add(new padelizou.Models.GrupoTorneio { CategoriaId = g.Key.Cat, Nome = g.Key.Fase,
                Duplas = ctx.Duplas.Local.Where(d => ids.Contains(d.Id)).ToList() });
        }
        await ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(ctx, org.Id).RefazerGrade(torneio.Id);
        var achados = await ConferirAsync(ctx, torneio.Id);

        Assert.DoesNotContain(AuditoriaDaGrade.SemHorario, achados.Keys);
        Assert.True(!achados.ContainsKey(AuditoriaDaGrade.Impedimento), string.Join("\n",
            _ultimosAchados.Where(a => a.Regra == AuditoriaDaGrade.Impedimento).Select(a => a.Descricao)));
    }

    private static readonly (int Cat, string Fase, int D1, int D2, string Codigo)[] SorteioQueFurava =
    {
        (1, "Grupo A", 6, 3, "2EC6FB"),  (1, "Grupo B", 7, 1, "EAC788"),  (1, "Grupo C", 5, 4, "8524E1"),
        (2, "Grupo A", 12, 15, "A5E8B1"),  (2, "Grupo B", 16, 9, "439024"),  (2, "Grupo C", 11, 14, "6EC975"),
        (3, "Grupo A", 24, 22, "DCE685"),  (3, "Grupo B", 18, 21, "9EC675"),  (3, "Grupo C", 23, 20, "6468B0"),
        (4, "Grupo A", 31, 25, "768BD4"),  (4, "Grupo B", 32, 27, "C6649D"),  (4, "Grupo C", 26, 28, "C0A633"),
        (5, "Grupo A", 36, 35, "CB6878"),  (5, "Grupo B", 34, 33, "8EDE2B"),  (6, "Grupo A", 37, 40, "17C786"),
        (1, "Grupo B", 7, 8, "257DE7"),  (1, "Grupo C", 5, 2, "C07148"),  (2, "Grupo B", 16, 13, "813D3B"),
        (2, "Grupo C", 11, 10, "AE97AF"),  (3, "Grupo B", 18, 17, "76B718"),  (3, "Grupo C", 23, 19, "4C6A27"),
        (4, "Grupo B", 32, 29, "16A46E"),  (4, "Grupo C", 26, 30, "B33478"),  (1, "Grupo B", 1, 8, "F1B037"),
        (1, "Grupo C", 4, 2, "825BA0"),  (2, "Grupo B", 9, 13, "56D0F5"),  (2, "Grupo C", 14, 10, "664FE2"),
        (3, "Grupo B", 21, 17, "E3EEA7"),  (3, "Grupo C", 20, 19, "0D4BA3"),  (4, "Grupo B", 27, 29, "8D3F56"),
        (4, "Grupo C", 28, 30, "1ED434"),  (6, "Grupo B", 38, 39, "F93131"),  (7, "Grupo A", 43, 41, "E39696"),
        (7, "Grupo B", 44, 42, "D9C4BC"),  (8, "Grupo A", 47, 46, "F49211"),  (8, "Grupo B", 48, 45, "2793E2"),
        (9, "Grupo A", 51, 50, "D44087"),  (9, "Grupo B", 52, 49, "F92DA4"),  (10, "Grupo A", 55, 54, "BC432E"),
        (10, "Grupo B", 53, 56, "B7EE96"),  (11, "Grupo A", 59, 57, "CDA8E2"),  (11, "Grupo B", 58, 60, "4F3397"),
        (12, "Grupo A", 61, 64, "25FF28"),  (12, "Grupo B", 62, 63, "B9D8ED"),
    };
}
