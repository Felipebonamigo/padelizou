using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// RÉPLICA EXATA DO TORNEIO 32 (3ª Etapa EPT, Er Padel), lida de produção em 03/12/2026 pelo
// infra/sql/leitura/replica-do-torneio-32.sql — só ids, flags de impedimento, horários do
// organizador e os confrontos de grupo do sorteio; nenhum dado pessoal.
// 🗣️ Felipe, depois do Refazer grade com o #516: *"as 20:30 e 21:21 só tem um jogo, esta errado,
// nao pode, outra coisa, por que tem semis antes de jogo de chave?"*. Os 88 jogos cabiam (90
// vagas), mas a prévia desligava a ordem entre categorias pra caber e o plano B só contava jogo
// fora do horário: semifinal no sábado 17:10 com jogo de grupo no sábado 23:00 e no domingo.
public class Torneio32ReplicaTests(Xunit.Abstractions.ITestOutputHelper saida)
{
    static readonly DateTime Sexta = new(2026, 12, 4);

    [Fact]
    public async Task Refazer_grade_do_torneio_32_cabe_em_ordem_e_sem_quadra_parada()
    {
        var ctx = TestInfra.NovoContexto();
        var org = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        ctx.Jogadores.Add(org);
        ctx.Clubes.Add(new Clube { Id = 8, Nome = "Er Padel" });
        ctx.Clubes.Add(new Clube { Id = 7, Nome = "Radar" });
        var t = new Torneio
        {
            Id = 32, Nome = "Réplica 32", Codigo = "R32", Status = "Chaves em Aprovação", ClubeId = 8,
            DataInicio = Sexta, DataFim = Sexta.AddDays(2),
            HoraInicioDoDia = new TimeSpan(18, 0, 0), HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0),
            HoraFimDoDia = new TimeSpan(23, 0, 0), QuantidadeQuadras = 6, TempoPrevistoPartidaMinutos = 50,
            MinutosParaTrocarDeClube = 30, TamanhoGrupo = 3, ClassificadosPorGrupo = 2,
        };
        ctx.Torneios.Add(t);
        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = 32, JogadorId = org.Id, Jogador = org });
        foreach (var (id, nome) in new[] { (131, "3ª Categoria Masculina"), (132, "4ª Categoria Masculina"),
            (133, "5ª Categoria Masculina"), (134, "6ª Categoria Masculina"), (135, "7ª Categoria Masculina"),
            (137, "3ª Categoria Feminina"), (139, "5ª Categoria Feminina"), (140, "6ª Categoria Feminina") })
            ctx.Categorias.Add(new Categoria { Id = id, Nome = nome, Codigo = $"C{id}", TorneioId = 32 });
        var ate = Sexta.AddDays(2).AddHours(19).AddMinutes(40);
        ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = "Arena Nclass", DisponivelDe = Sexta.AddHours(18), DisponivelAte = ate });
        ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = "Arena Loja 7", DisponivelDe = Sexta.AddHours(18), DisponivelAte = ate });
        var sabado = Sexta.AddDays(1);
        for (int r = 1; r <= 3; r++)
            ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = $"Radar {r}", ClubeId = 7,
                DisponivelDe = sabado.AddHours(10).AddMinutes(30), DisponivelAte = sabado.AddHours(11).AddMinutes(40) });
        ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = "Radar 4", ClubeId = 7,
            DisponivelDe = sabado.AddHours(9).AddMinutes(40), DisponivelAte = sabado.AddHours(10).AddMinutes(30) });

        int n = 1;
        foreach (var d in Duplas)
        {
            var j1 = TestInfra.NovoJogador(n++); var j2 = TestInfra.NovoJogador(n++);
            ctx.Jogadores.AddRange(j1, j2);
            ctx.Duplas.Add(new Dupla { Id = d.Id, CategoriaId = d.Cat, Jogador1 = j1, Jogador2 = j2,
                ImpedimentoSextaNoite = d.SexN, ImpedimentoSabadoManha = d.SabM, ImpedimentoSabadoTarde = d.SabT,
                ConcentrarJogosEm = (TurnoDeConcentracao?)d.Concentrar });
        }
        foreach (var h in Horarios)
            ctx.Add(new HorarioDaDupla { DuplaId = h.Dupla, PodeJogar = h.Pode,
                Inicio = DateTime.Parse(h.Inicio), Fim = DateTime.Parse(h.Fim) });
        int codigo = 1;
        foreach (var j in Jogos)
            ctx.Partidas.Add(new Partida { Codigo = $"R{codigo++}", TorneioId = 32, CategoriaId = j.Cat, Fase = j.Fase,
                Dupla1Id = j.D1, Dupla2Id = j.D2, Status = "Agendada" });
        await ctx.SaveChangesAsync();
        // Os grupos saem dos confrontos: quem joga no "Grupo X" da categoria está nele.
        foreach (var g in Jogos.GroupBy(j => (j.Cat, j.Fase)))
        {
            var ids = g.SelectMany(j => new[] { j.D1, j.D2 }).ToHashSet();
            ctx.Add(new padelizou.Models.GrupoTorneio { CategoriaId = g.Key.Cat, Nome = g.Key.Fase,
                Duplas = ctx.Duplas.Local.Where(d => ids.Contains(d.Id)).ToList() });
        }
        await ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(ctx, org.Id).RefazerGrade(32);

        ctx.ChangeTracker.Clear();
        var reais = ctx.Partidas.AsNoTracking().Where(p => p.TorneioId == 32).ToList();
        var previstos = (await new RoboDoChaveamento(ctx, TestInfra.EstatisticasFalsas())
            .ProjetarProximasFasesAsync(32, reais)).Jogos;
        var grade = reais.Select(p => (Rotulo: $"{p.CategoriaId} {p.Fase}", p.Fase, Hora: p.HorarioPrevisto))
            .Concat(previstos.Select(j => (Rotulo: $"{j.Categoria} {j.FaseNumerada}", j.Fase, Hora: j.Horario)))
            .OrderBy(x => x.Hora).ToList();
        string Mapa() => string.Join("\n", grade.GroupBy(x => x.Hora)
            .Select(g => $"{g.Key:ddd HH:mm}: {string.Join(" · ", g.Select(x => x.Rotulo))}"));

        saida.WriteLine(Mapa());
        var duplas = ctx.Duplas.AsNoTracking().Include(d => d.HorariosDoOrganizador).ToList();
        var noImpedimento = AuditoriaDaGrade.Conferir(ctx.Torneios.AsNoTracking().Include(x => x.Categorias).Single(x => x.Id == 32),
                reais, duplas, SedesDoTorneio.Nenhuma)
            .Where(a => a.Regra == AuditoriaDaGrade.Impedimento).ToList();
        saida.WriteLine($"\n{noImpedimento.Count} jogos dentro de impedimento (o Conferir grade mostra):");
        foreach (var a in noImpedimento) saida.WriteLine("  " + a.Descricao);

        // 1. Todo jogo com hora, dentro do horário permitido (domingo 19:40).
        Assert.True(grade.All(x => x.Hora != null && x.Hora <= ate), "fora do horário:\n" + Mapa());

        // 2. Nenhuma eliminatória antes de jogo de grupo; nenhuma final antes de semifinal.
        var ultimoGrupo = grade.Where(x => FasesTorneio.EhFaseDeGrupos(x.Fase)).Max(x => x.Hora);
        var mataMataAntes = grade.Where(x => !FasesTorneio.EhFaseDeGrupos(x.Fase) && x.Hora <= ultimoGrupo).ToList();
        Assert.True(mataMataAntes.Count == 0, $"eliminatória antes do último jogo de grupo ({ultimoGrupo:ddd HH:mm}):\n" + Mapa());
        var ultimaSemi = grade.Where(x => x.Fase == "Semifinal").Max(x => x.Hora);
        Assert.True(grade.Where(x => x.Fase == "Final").All(x => x.Hora > ultimaSemi), "final antes de semifinal:\n" + Mapa());

        // 3. Sábado sem quadra parada: das 08:00 até o último jogo do sábado, as duas Arenas cheias.
        var doSabado = grade.Where(x => x.Hora!.Value.Date == sabado).ToList();
        var buracos = doSabado.GroupBy(x => x.Hora).Where(g => g.Count() < 2).Select(g => $"{g.Key:HH:mm}").ToList();
        for (var h = sabado.AddHours(8); h <= doSabado.Max(x => x.Hora); h = h.AddMinutes(50))
            if (!doSabado.Any(x => x.Hora == h)) buracos.Add($"{h:HH:mm} (vazio)");
        Assert.True(buracos.Count == 0, "sábado com quadra parada às " + string.Join(", ", buracos) + "\n" + Mapa());
    }

    // 🗣️ Felipe, 03/12/2026: *"eu havia solicitado para evitar os impedimentos, como critério, por
    // que manteve impedimentos mesmo após o sorteio?"*. O jogo 1091 × 1122 (5ª M, Grupo B) não
    // tinha horário: a 1091 não joga sexta, a 1122 não joga sábado, e os grupos acabam antes do
    // mata-mata de sábado à noite. Com os grupos REAIS do sorteio, o ajuste de agora
    // (Services/GruposSemConflito) separa as duas — e nenhum grupo do torneio fica com par sem
    // horário em comum.
    [Fact]
    public async Task Os_grupos_do_torneio_32_ficariam_sem_par_sem_horario()
    {
        var ctx = TestInfra.NovoContexto();
        var t = new Torneio
        {
            Id = 32, Nome = "Réplica 32", Codigo = "R32", ClubeId = 8,
            DataInicio = Sexta, DataFim = Sexta.AddDays(2),
            HoraInicioDoDia = new TimeSpan(18, 0, 0), HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0),
            HoraFimDoDia = new TimeSpan(23, 0, 0), QuantidadeQuadras = 6, TempoPrevistoPartidaMinutos = 50,
        };
        ctx.Torneios.Add(t);
        ctx.Clubes.Add(new Clube { Id = 8, Nome = "Er Padel" });
        ctx.Clubes.Add(new Clube { Id = 7, Nome = "Radar" });
        var ate = Sexta.AddDays(2).AddHours(19).AddMinutes(40);
        ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = "Arena Nclass", DisponivelDe = Sexta.AddHours(18), DisponivelAte = ate });
        ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = "Arena Loja 7", DisponivelDe = Sexta.AddHours(18), DisponivelAte = ate });
        var sabado = Sexta.AddDays(1);
        for (int r = 1; r <= 3; r++)
            ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = $"Radar {r}", ClubeId = 7,
                DisponivelDe = sabado.AddHours(10).AddMinutes(30), DisponivelAte = sabado.AddHours(11).AddMinutes(40) });
        ctx.Quadras.Add(new Quadra { TorneioId = 32, Nome = "Radar 4", ClubeId = 7,
            DisponivelDe = sabado.AddHours(9).AddMinutes(40), DisponivelAte = sabado.AddHours(10).AddMinutes(30) });
        await ctx.SaveChangesAsync();
        var sedes = await new RoboDoChaveamento(ctx, TestInfra.EstatisticasFalsas()).SedesAsync(32);

        var duplas = Duplas.ToDictionary(d => d.Id, d => new Dupla
        {
            Id = d.Id, CategoriaId = d.Cat, ImpedimentoSextaNoite = d.SexN, ImpedimentoSabadoManha = d.SabM,
            ImpedimentoSabadoTarde = d.SabT, ConcentrarJogosEm = (TurnoDeConcentracao?)d.Concentrar,
        });
        foreach (var h in Horarios)
            duplas[h.Dupla].HorariosDoOrganizador.Add(new HorarioDaDupla
                { PodeJogar = h.Pode, Inicio = DateTime.Parse(h.Inicio), Fim = DateTime.Parse(h.Fim) });

        // 36 jogos de mata-mata no 32: os grupos vão até onde eles ainda cabem depois.
        var horarios = GruposSemConflito.HorariosDaFaseDeGrupos(t, 36, sedes);
        Assert.NotNull(horarios);
        Assert.True(horarios!.Last() < Sexta.AddDays(2), $"a fase de grupos foi até {horarios.Last():ddd HH:mm}");
        var custo = GruposSemConflito.Custo(t, horarios);

        // Os grupos do sorteio, cada dupla na posição em que o sorteio a pôs: o jogo é gerado
        // com a de posição MENOR como Dupla1, então a posição é quantas vezes ela é Dupla1.
        var trocas = new List<string>();
        var semHorario = new List<string>();
        var grupoDa = new Dictionary<int, string>();
        foreach (var categoria in Jogos.GroupBy(j => j.Cat))
        {
            var grupos = categoria.GroupBy(j => j.Fase).OrderBy(g => g.Key)
                .Select(g => g.SelectMany(j => new[] { j.D1, j.D2 }).Distinct()
                    .OrderByDescending(id => g.Count(j => j.D1 == id))
                    .Select(id => duplas[id]).ToList())
                .ToList();
            int primeiro = grupos.TakeWhile(g => g.Count == 2).Count();

            var ajuste = GruposSemConflito.Ajustar(grupos, primeiro, custo);
            trocas.AddRange(ajuste.Trocas.Select(x => $"{categoria.Key}: {x.Saiu.Id} ⇄ {x.Entrou.Id}"));
            semHorario.AddRange(ajuste.SemHorarioComum.Select(x => $"{categoria.Key}: {x.A.Id} × {x.B.Id}"));
            for (int g = 0; g < grupos.Count; g++)
                foreach (var d in grupos[g]) grupoDa[d.Id] = $"{categoria.Key}-{g}";
        }
        saida.WriteLine("Trocas: " + string.Join(" · ", trocas));

        Assert.NotEqual(grupoDa[1091], grupoDa[1122]);
        Assert.True(semHorario.Count == 0, "par sem horário em comum: " + string.Join(", ", semHorario));
    }

    // (Id, CategoriaId, SextaNoite, SabadoManha, SabadoTarde, ConcentrarJogosEm)
    static readonly (int Id, int Cat, bool SexN, bool SabM, bool SabT, int? Concentrar)[] Duplas =
    {
        (1089, 132, true, false, false, null),
        (1090, 133, false, false, false, null),
        (1091, 133, true, false, false, null),
        (1092, 132, false, false, false, null),
        (1094, 134, false, false, false, null),
        (1096, 134, false, false, false, null),
        (1097, 140, true, false, false, null),
        (1098, 132, true, false, false, null),
        (1099, 132, false, false, false, null),
        (1103, 132, true, false, false, null),
        (1104, 137, false, true, false, null),
        (1105, 137, false, false, false, null),
        (1109, 140, false, false, false, null),
        (1110, 132, true, false, false, null),
        (1112, 133, false, false, false, null),
        (1114, 139, false, false, false, null),
        (1117, 133, false, false, false, null),
        (1119, 134, false, true, false, null),
        (1120, 133, false, false, false, null),
        (1121, 133, false, true, false, null),
        (1122, 133, false, true, false, null),
        (1124, 134, false, false, false, null),
        (1130, 132, false, false, false, null),
        (1131, 132, true, false, false, null),
        (1144, 131, false, false, false, null),
        (1148, 132, false, false, false, 1),
        (1149, 135, false, false, false, null),
        (1151, 135, true, false, false, null),
        (1165, 140, true, false, false, null),
        (1169, 140, false, false, true, null),
        (1175, 139, false, false, false, null),
        (1176, 135, false, false, false, null),
        (1178, 132, true, false, false, null),
        (1179, 139, true, false, false, null),
        (1180, 131, false, false, false, null),
        (1181, 131, false, false, false, null),
        (1182, 132, true, false, false, null),
        (1184, 132, true, false, false, null),
        (1217, 132, true, false, false, null),
        (1219, 139, true, false, false, null),
        (1228, 133, false, false, false, null),
        (1238, 135, false, false, false, null),
        (1250, 137, false, true, false, null),
        (1251, 134, false, true, false, null),
        (1252, 137, false, false, false, null),
        (1254, 134, false, false, false, null),
        (1255, 139, true, false, false, null),
        (1256, 133, false, true, false, null),
        (1257, 135, false, false, false, null),
        (1258, 134, false, true, false, null),
        (1259, 131, false, true, false, null),
        (1260, 131, false, false, false, null),
        (1261, 139, false, false, false, null),
        (1262, 133, false, false, false, null),
        (1263, 133, false, false, true, null),
        (1264, 140, true, false, false, null),
        (1265, 135, false, false, false, null),
        (1266, 131, false, true, false, null),
        (1267, 137, false, true, false, 1),
    };

    // HorarioDaDupla do organizador: (Dupla, PodeJogar, Inicio, Fim)
    static readonly (int Dupla, bool Pode, string Inicio, string Fim)[] Horarios =
    {
        (1114, false, "2026-12-05 15:30:00", "2026-12-05 23:00:00"),
        (1121, false, "2026-12-06 08:00:00", "2026-12-06 12:00:00"),
        (1122, false, "2026-12-05 00:00:00", "2026-12-06 00:00:00"),
        (1169, false, "2026-12-05 13:00:00", "2026-12-05 23:50:00"),
        (1175, false, "2026-12-05 13:00:00", "2026-12-05 23:50:00"),
        (1176, true, "2026-12-04 20:00:00", "2026-12-05 00:00:00"),
        (1184, true, "2026-12-04 18:00:00", "2026-12-04 19:00:00"),
        (1219, false, "2026-12-06 14:00:00", "2026-12-06 17:00:00"),
        (1250, false, "2026-12-05 00:00:00", "2026-12-06 00:00:00"),
        (1252, true, "2026-12-04 18:50:00", "2026-12-05 00:00:00"),
        (1252, false, "2026-12-05 00:00:00", "2026-12-06 00:00:00"),
        (1255, false, "2026-12-05 16:00:00", "2026-12-05 19:00:00"),
        (1258, false, "2026-12-05 08:00:00", "2026-12-05 23:50:00"),
        (1263, false, "2026-12-05 13:00:00", "2026-12-05 23:50:00"),
        (1266, true, "2026-12-04 00:00:00", "2026-12-05 00:00:00"),
        (1266, false, "2026-12-05 08:00:00", "2026-12-05 17:30:00"),
        (1267, true, "2026-12-04 18:00:00", "2026-12-04 21:00:00"),
        (1267, false, "2026-12-05 00:00:00", "2026-12-06 00:00:00"),
    };

    // Os 52 jogos de grupo do sorteio: (Categoria, Fase, Dupla1, Dupla2)
    static readonly (int Cat, string Fase, int D1, int D2)[] Jogos =
    {
        (131, "Grupo A", 1259, 1181),
        (131, "Grupo B", 1260, 1144),
        (132, "Grupo A", 1182, 1089),
        (132, "Grupo B", 1098, 1110),
        (132, "Grupo C", 1130, 1217),
        (132, "Grupo D", 1092, 1184),
        (132, "Grupo E", 1103, 1148),
        (133, "Grupo A", 1121, 1090),
        (133, "Grupo B", 1091, 1122),
        (133, "Grupo C", 1228, 1263),
        (133, "Grupo D", 1256, 1120),
        (134, "Grupo A", 1096, 1094),
        (134, "Grupo B", 1124, 1119),
        (131, "Grupo A", 1259, 1266),
        (131, "Grupo B", 1260, 1180),
        (132, "Grupo C", 1130, 1131),
        (132, "Grupo D", 1092, 1178),
        (132, "Grupo E", 1103, 1099),
        (133, "Grupo B", 1091, 1262),
        (133, "Grupo C", 1228, 1117),
        (133, "Grupo D", 1256, 1112),
        (131, "Grupo A", 1181, 1266),
        (131, "Grupo B", 1144, 1180),
        (132, "Grupo C", 1217, 1131),
        (132, "Grupo D", 1184, 1178),
        (132, "Grupo E", 1148, 1099),
        (133, "Grupo B", 1122, 1262),
        (133, "Grupo C", 1263, 1117),
        (133, "Grupo D", 1120, 1112),
        (134, "Grupo C", 1258, 1251),
        (135, "Grupo A", 1238, 1257),
        (135, "Grupo B", 1265, 1151),
        (137, "Grupo A", 1267, 1105),
        (137, "Grupo B", 1252, 1104),
        (139, "Grupo A", 1219, 1261),
        (139, "Grupo B", 1114, 1255),
        (140, "Grupo A", 1097, 1264),
        (140, "Grupo B", 1109, 1169),
        (134, "Grupo C", 1258, 1254),
        (135, "Grupo A", 1238, 1149),
        (135, "Grupo B", 1265, 1176),
        (137, "Grupo B", 1252, 1250),
        (139, "Grupo A", 1219, 1175),
        (139, "Grupo B", 1114, 1179),
        (140, "Grupo B", 1109, 1165),
        (134, "Grupo C", 1251, 1254),
        (135, "Grupo A", 1257, 1149),
        (135, "Grupo B", 1151, 1176),
        (137, "Grupo B", 1104, 1250),
        (139, "Grupo A", 1261, 1175),
        (139, "Grupo B", 1255, 1179),
        (140, "Grupo B", 1169, 1165),
    };}
