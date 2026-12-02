using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// 🗣️ Felipe, 02/12/2026, torneio 32 (Er): *"por que nao coube todos? se estava previsto? se o
// problema era apenas impedimento, coloca dentro do impedimento e depois tentamos arrumar na mao
// o que nao deu. nao pode ficar a quadra sem jogo algum horario"*. Sábado à noite com quadra
// parada e o mata-mata estourando o domingo porque um grupo de impedidos no sábado foi todo pro
// domingo. O mata-mata que não cabe não fica mais sem hora (vai pra depois do limite), e por isso
// a SubidaDosGrupos — que só olhava "sem hora" — não disparava mais. Agora dispara também quando
// algum jogo passa do último horário permitido.
public class SubidaDosGruposTests
{
    [Fact]
    public async Task Grupo_de_impedidos_sobe_pra_vaga_livre_do_sabado_se_o_domingo_estoura()
    {
        var sabado = new DateTime(2026, 11, 14);
        var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, 12);
        torneio.DataInicio = sabado;
        torneio.DataFim = sabado.AddDays(1);
        torneio.HoraInicioDoDia = new TimeSpan(13, 0, 0);
        torneio.HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0);
        torneio.HoraFimDoDia = new TimeSpan(17, 10, 0);
        // Sábado 13:00–17:10 (6 rodadas) + domingo 08:00–10:30 (4 rodadas), 2 quadras = 20 vagas
        // pra 19 jogos (4 grupos de 3 = 12, quartas 4, semis 2, final 1).
        torneio.HorariosPorDia = $"{sabado.AddDays(1):yyyy-MM-dd}=08:00-10:30";
        torneio.QuantidadeQuadras = 2;
        torneio.TempoPrevistoPartidaMinutos = 50;
        ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = "Quadra A" });
        ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = "Quadra B" });
        await ctx.SaveChangesAsync();
        await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(torneio.Id);

        // Um grupo inteiro não pode sábado à tarde: sem subida, os 3 jogos dele vão pro domingo
        // e o mata-mata estoura o último horário (domingo 10:30).
        var umJogo = ctx.Partidas.First(p => p.TorneioId == torneio.Id && p.Fase.StartsWith("Grupo"));
        var doGrupo = ctx.Partidas.Where(p => p.TorneioId == torneio.Id && p.Fase == umJogo.Fase).AsEnumerable()
            .SelectMany(p => new[] { p.Dupla1Id, p.Dupla2Id }).Distinct().ToList();
        foreach (var d in ctx.Duplas.Where(d => doGrupo.Contains(d.Id))) d.ImpedimentoSabadoTarde = true;
        await ctx.SaveChangesAsync();
        await TestInfra.NovoTorneiosController(ctx, org.Id).RefazerGrade(torneio.Id);

        ctx.ChangeTracker.Clear();
        var partidas = ctx.Partidas.AsNoTracking().Where(p => p.TorneioId == torneio.Id).ToList();
        var projecao = await new RoboDoChaveamento(ctx, TestInfra.EstatisticasFalsas())
            .ProjetarProximasFasesAsync(torneio.Id, partidas);
        var limite = sabado.AddDays(1).AddHours(10).AddMinutes(30);

        Assert.All(partidas, p => Assert.NotNull(p.HorarioPrevisto));
        var fora = projecao.Jogos.Where(j => j.Horario == null || j.Horario > limite).ToList();
        Assert.True(fora.Count == 0, "estourou o domingo com quadra parada no sábado: "
            + string.Join(", ", fora.Select(j => $"{j.FaseNumerada} {j.Horario:ddd HH:mm}"))
            + " | sábado: " + string.Join(", ", partidas.Where(p => p.HorarioPrevisto!.Value.Date == sabado)
                .OrderBy(p => p.HorarioPrevisto).Select(p => $"{p.HorarioPrevisto:HH:mm}")));
    }
}
