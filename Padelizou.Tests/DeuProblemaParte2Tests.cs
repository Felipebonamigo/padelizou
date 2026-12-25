using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// "DEU PROBLEMA?" — parte 2 (23/12/2026): resolver de uma vez o que a parte 1 fazia jogo a jogo.
// 🗣️ Felipe, sobre quem desiste no meio: *"Manter os jogos feitos"* — W.O. só nos que faltam.
public class DeuProblemaParte2Tests
{
    private static readonly DateTime Dia = new(2027, 1, 24);

    private static (DbPadelContext ctx, Torneio t, Categoria c, Jogador org, List<Dupla> d) Montar(params string[] quadras)
    {
        var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, 6, "Fase de Grupos");
        t.TempoPrevistoPartidaMinutos = 50;
        t.QuantidadeQuadras = Math.Max(1, quadras.Length);
        foreach (var q in quadras) ctx.Quadras.Add(new Quadra { TorneioId = t.Id, Nome = q });
        ctx.SaveChanges();
        return (ctx, t, c, org, ctx.Duplas.OrderBy(x => x.Id).ToList());
    }

    private static Partida Jogo(DbPadelContext ctx, Categoria c, Dupla a, Dupla b, string status, DateTime hora,
        string? quadra = null, string fase = "Grupo A")
    {
        var p = new Partida
        {
            TorneioId = c.TorneioId, CategoriaId = c.Id, Dupla1Id = a.Id, Dupla2Id = b.Id, Status = status,
            HorarioPrevisto = hora, NomeQuadra = quadra, Fase = fase, Codigo = Guid.NewGuid().ToString()[..6],
        };
        ctx.Partidas.Add(p);
        ctx.SaveChanges();
        return p;
    }

    // ── DESISTÊNCIA ──────────────────────────────────────────────────────────────────────
    [Fact]
    public async Task Quem_desiste_leva_wo_so_nos_jogos_que_faltam()
    {
        var (ctx, _, c, org, d) = Montar();
        var feito = Jogo(ctx, c, d[0], d[1], "Finalizada", Dia.AddHours(9));
        (feito.GamesDupla1, feito.GamesDupla2, feito.VencedorId) = (6, 2, d[0].Id);
        var emQuadra = Jogo(ctx, c, d[2], d[0], "AoVivo", Dia.AddHours(10));
        var falta = Jogo(ctx, c, d[0], d[3], "Agendada", Dia.AddHours(11));
        var alheio = Jogo(ctx, c, d[1], d[2], "Agendada", Dia.AddHours(12));

        await TestInfra.NovoPartidasController(ctx, org.Id).RegistrarWoEmTodos(d[0].Id);

        ctx.ChangeTracker.Clear();
        var agora = ctx.Partidas.ToDictionary(p => p.Id);
        Assert.Equal((6, 2, d[0].Id), (agora[feito.Id].GamesDupla1, agora[feito.Id].GamesDupla2, agora[feito.Id].VencedorId));
        Assert.False(EncerramentoPorWo.Foi(agora[feito.Id]));
        Assert.True(EncerramentoPorWo.Foi(agora[emQuadra.Id]));
        Assert.Equal(d[2].Id, agora[emQuadra.Id].VencedorId);
        Assert.True(EncerramentoPorWo.Foi(agora[falta.Id]));
        Assert.Equal(d[3].Id, agora[falta.Id].VencedorId);
        Assert.Equal("Agendada", agora[alheio.Id].Status);
    }

    [Fact]
    public async Task Desistencia_no_mata_mata_carimba_a_fase_em_que_a_dupla_caiu()
    {
        var (ctx, _, c, org, d) = Montar();
        Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9), fase: "Semifinal");
        Jogo(ctx, c, d[2], d[3], "Agendada", Dia.AddHours(9), fase: "Semifinal");
        await TestInfra.NovoPartidasController(ctx, org.Id).RegistrarWoEmTodos(d[0].Id);
        Assert.Equal("Semifinal", ctx.Duplas.AsNoTracking().Single(x => x.Id == d[0].Id).UltimaFase);
    }

    [Fact]
    public async Task Wo_em_todos_e_so_de_quem_controla_o_torneio()
    {
        var (ctx, _, c, _, d) = Montar();
        var falta = Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9));
        Assert.IsType<ForbidResult>(await TestInfra.NovoPartidasController(ctx, d[1].Jogador1Id).RegistrarWoEmTodos(d[0].Id));
        Assert.IsType<NotFoundResult>(await TestInfra.NovoPartidasController(ctx, d[1].Jogador1Id).RegistrarWoEmTodos(9999));
        Assert.Equal("Agendada", ctx.Partidas.AsNoTracking().Single(p => p.Id == falta.Id).Status);
    }

    // ── CHUVA ────────────────────────────────────────────────────────────────────────────
    // Empurrar três de uma vez tem que dar a MESMA grade de empurrar três vezes — nos dois modos, com
    // a virada do dia no meio (é onde um salto direto de 2h30 poria dois jogos na mesma abertura).
    [Theory]
    [InlineData("esticar")]
    [InlineData("proximoDia")]
    public async Task Empurrar_tres_de_uma_vez_e_igual_a_empurrar_tres_vezes(string modo)
    {
        async Task<List<DateTime?>> Rodar(int[] vezes)
        {
            var (ctx, t, c, org, d) = Montar("Quadra 1");
            (t.DataInicio, t.DataFim) = (Dia, Dia.AddDays(2));
            (t.HoraInicioDoDia, t.HoraInicioDiasSeguintes, t.HoraFimDoDia) =
                (new TimeSpan(8, 0, 0), new TimeSpan(8, 0, 0), new TimeSpan(18, 0, 0));
            for (int i = 0; i < 5; i++) Jogo(ctx, c, d[i], d[i + 1], "Agendada", Dia.AddHours(14).AddMinutes(50 * i), "Quadra 1");
            ctx.ReservasDeHorario.Add(new ReservaDeHorario { CategoriaId = c.Id, Fase = "Final", Numero = 1,
                Horario = Dia.AddDays(1).AddHours(8), NomeQuadra = "Quadra 1" });
            await ctx.SaveChangesAsync();
            foreach (var v in vezes)
            {
                var corte = ctx.Partidas.AsNoTracking().Min(p => p.HorarioPrevisto) ?? Dia;
                await TestInfra.NovoTorneiosController(ctx, org.Id).InserirHorario(t.Id, corte.Date, corte.TimeOfDay, "meio", modo, vezes: v);
            }
            return ctx.Partidas.AsNoTracking().OrderBy(p => p.Id).Select(p => p.HorarioPrevisto).ToList()
                .Append(ctx.ReservasDeHorario.AsNoTracking().Single().Horario).ToList();
        }

        var deUmaVez = await Rodar([3]);
        Assert.Equal(await Rodar([1, 1, 1]), deUmaVez);
        Assert.NotEqual(Dia.AddHours(14), deUmaVez[0]);
        Assert.Equal(deUmaVez.Count, deUmaVez.Distinct().Count());
    }

    // 🕳️ Visto no app: quem desiste de manhã deixa W.O. nos horários da tarde, e "já tem jogo encerrado
    // dali em diante" travava a chuva do dia inteiro. O W.O. não foi jogado: não ocupa horário. Nem o
    // jogo das 16h adiantado, que acabou às 9h30 (25/12/2026).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Jogo_da_tarde_resolvido_de_manha_nao_impede_de_empurrar_os_outros(bool porWo)
    {
        var (ctx, t, c, org, d) = Montar();
        var wo = Jogo(ctx, c, d[0], d[1], "Finalizada", Dia.AddHours(16));
        if (porWo) wo.MotivoDoEncerramento = EncerramentoPorWo.Motivo;
        else wo.HorarioFimReal = Dia.AddHours(9).AddMinutes(30);
        var falta = Jogo(ctx, c, d[2], d[3], "Agendada", Dia.AddHours(10));
        ctx.SaveChanges();

        Assert.Equal([TimeSpan.FromHours(10)], DeuProblema.ParaEmpurrar([wo, falta], Dia)?.Horas ?? []);
        await TestInfra.NovoTorneiosController(ctx, org.Id).InserirHorario(t.Id, Dia, TimeSpan.FromHours(10), "meio", "esticar");

        ctx.ChangeTracker.Clear();
        Assert.Equal(Dia.AddHours(10).AddMinutes(50), ctx.Partidas.Single(p => p.Id == falta.Id).HorarioPrevisto);
        Assert.Equal(Dia.AddHours(16), ctx.Partidas.Single(p => p.Id == wo.Id).HorarioPrevisto);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(DeuProblema.MaximoDeEmpurroes + 1)]
    public async Task Empurrao_fora_do_limite_nao_muda_nada(int vezes)
    {
        var (ctx, t, c, org, d) = Montar();
        Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9));
        await TestInfra.NovoTorneiosController(ctx, org.Id).InserirHorario(t.Id, Dia, TimeSpan.FromHours(9), "meio", "esticar", vezes: vezes);
        Assert.Equal(Dia.AddHours(9), ctx.Partidas.AsNoTracking().Single().HorarioPrevisto);
    }

    [Theory]
    [InlineData(50, "50 minutos")]
    [InlineData(60, "1h")]
    [InlineData(100, "1h40")]
    [InlineData(125, "2h05")]
    public void O_tempo_sai_como_a_pessoa_fala(int minutos, string texto) => Assert.Equal(texto, DeuProblema.Tempo(minutos));

    // ── QUADRA PARADA ────────────────────────────────────────────────────────────────────
    [Fact]
    public async Task Quadra_parada_passa_os_jogos_pra_quem_esta_livre_e_deixa_o_que_nao_cabe()
    {
        var (ctx, t, c, org, d) = Montar("Q1", "Q2", "Q3");
        var cabe = Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9), "Q2");
        var naQ1 = Jogo(ctx, c, d[2], d[3], "Agendada", Dia.AddHours(9), "Q1");
        var naoCabe = Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(11), "Q2");
        Jogo(ctx, c, d[2], d[3], "Agendada", Dia.AddHours(11), "Q1");
        // Desencontrada em 20 min: ainda em quadra às 11h, então a Q3 não está livre.
        Jogo(ctx, c, d[4], d[5], "Agendada", Dia.AddHours(10).AddMinutes(40), "Q3");
        var feito = Jogo(ctx, c, d[0], d[1], "Finalizada", Dia.AddHours(8), "Q2");
        var emQuadra = Jogo(ctx, c, d[0], d[1], "AoVivo", Dia.AddHours(8).AddMinutes(10), "Q2");

        await TestInfra.NovoTorneiosController(ctx, org.Id).EsvaziarQuadra(t.Id, "Q2");

        ctx.ChangeTracker.Clear();
        string? Quadra(Partida p) => ctx.Partidas.AsNoTracking().Single(x => x.Id == p.Id).NomeQuadra;
        Assert.Equal("Q3", Quadra(cabe));
        Assert.Equal("Q1", Quadra(naQ1));
        Assert.Equal("Q2", Quadra(naoCabe));
        Assert.Equal("Q2", Quadra(feito));
        Assert.Equal("Q2", Quadra(emQuadra));
        Assert.Equal(Dia.AddHours(9), ctx.Partidas.AsNoTracking().Single(x => x.Id == cabe.Id).HorarioPrevisto);
    }

    // A eliminatória que ainda vai nascer também sai da quadra parada — e a reserva dela ocupa a outra.
    [Fact]
    public async Task Quadra_parada_leva_junto_o_jogo_previsto_e_respeita_a_reserva_dos_outros()
    {
        var (ctx, t, c, org, d) = Montar("Q1", "Q2", "Q3");
        var jogo = Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9), "Q2");
        ctx.ReservasDeHorario.AddRange(
            new ReservaDeHorario { CategoriaId = c.Id, Fase = "Semifinal", Numero = 1, Horario = Dia.AddHours(9), NomeQuadra = "Q1" },
            new ReservaDeHorario { CategoriaId = c.Id, Fase = "Final", Numero = 1, Horario = Dia.AddHours(15), NomeQuadra = "Q2" });
        ctx.SaveChanges();

        await TestInfra.NovoTorneiosController(ctx, org.Id).EsvaziarQuadra(t.Id, "Q2");

        ctx.ChangeTracker.Clear();
        Assert.Equal("Q3", ctx.Partidas.Single(p => p.Id == jogo.Id).NomeQuadra);
        Assert.Equal("Q1", ctx.ReservasDeHorario.Single(r => r.Fase == "Semifinal").NomeQuadra);
        Assert.NotEqual("Q2", ctx.ReservasDeHorario.Single(r => r.Fase == "Final").NomeQuadra);
    }

    // Mandar o jogo pro outro clube sozinho é decisão que ninguém tomou.
    [Fact]
    public async Task Quadra_parada_nao_manda_jogo_pra_outro_clube()
    {
        var (ctx, t, c, org, d) = Montar();
        var (casa, fora) = (new Clube { Nome = "Casa" }, new Clube { Nome = "Fora" });
        ctx.Clubes.AddRange(casa, fora); ctx.SaveChanges();
        t.ClubeId = casa.Id;
        ctx.Quadras.AddRange(new Quadra { TorneioId = t.Id, Nome = "Q1", ClubeId = casa.Id },
            new Quadra { TorneioId = t.Id, Nome = "R1", ClubeId = fora.Id });
        t.QuantidadeQuadras = 2;
        var jogo = Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9), "Q1");
        await TestInfra.NovoTorneiosController(ctx, org.Id).EsvaziarQuadra(t.Id, "Q1");
        Assert.Equal("Q1", ctx.Partidas.AsNoTracking().Single(p => p.Id == jogo.Id).NomeQuadra);
    }

    [Fact]
    public async Task Esvaziar_quadra_e_so_de_quem_opera_o_dia()
    {
        var (ctx, t, c, _, d) = Montar("Q1", "Q2");
        var jogo = Jogo(ctx, c, d[0], d[1], "Agendada", Dia.AddHours(9), "Q1");
        Assert.IsType<ForbidResult>(await TestInfra.NovoTorneiosController(ctx, d[0].Jogador1Id).EsvaziarQuadra(t.Id, "Q1"));
        Assert.Equal("Q1", ctx.Partidas.AsNoTracking().Single(p => p.Id == jogo.Id).NomeQuadra);
    }
}
