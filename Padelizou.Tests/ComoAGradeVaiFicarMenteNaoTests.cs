using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 02/12/2026, print do "Como essa grade vai ficar" (59 duplas, 88 jogos, 6 quadras):
// *"aqui tá mentindo, o último jogo não termina esse horário"*. A conta enfileirava os 88 jogos
// nas 6 quadras sem esperar nada — o mata-mata colado nos grupos, a final no meio do sábado —
// e prometia "sábado 14:40". Quem diz quando cada fase cai é o encaixe de verdade, o mesmo da
// Prévia por fase (Services/PreviaPorFase); o fim da tela tem que ser o dele.
public class ComoAGradeVaiFicarMenteNaoTests
{
    [Fact]
    public async Task O_fim_previsto_e_o_mesmo_da_previa_por_fase()
    {
        using var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, 16);
        t.DataInicio = new DateTime(2026, 12, 4, 18, 0, 0);
        t.DataFim = new DateTime(2026, 12, 6);
        t.HoraInicioDoDia = new TimeSpan(18, 0, 0);
        t.HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0);
        t.HoraFimDoDia = new TimeSpan(23, 0, 0);
        t.QuantidadeQuadras = 6;
        t.TempoPrevistoPartidaMinutos = 50;
        await ctx.SaveChangesAsync();

        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);
        await controller.Details(t.Id, timeFiltroId: null, categoriaFiltroIds: null);
        var prev = Assert.IsType<PrevisaoGradeVM>(controller.ViewBag.PrevisaoGrade);

        var cheio = await ctx.Torneios.Include(x => x.Categorias).ThenInclude(x => x.Duplas).FirstAsync(x => x.Id == t.Id);
        var linhas = PreviaPorFase.Montar(cheio, Enumerable.Range(1, 6).Select(i => $"Quadra {i}").ToList());
        var ultima = linhas.Where(l => l.Ate != null).OrderBy(l => l.Ate).Last();
        Assert.Equal(ultima.Ate!.Value.AddMinutes(DuracaoDaPartida.Minutos(cheio, ultima.Fase)), prev.FimPrevisto);
    }

    [Fact]
    public async Task Quando_nao_cabe_diz_quantos_jogos_ficam_sem_horario()
    {
        using var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, 16);
        t.DataInicio = new DateTime(2026, 12, 4, 18, 0, 0);
        t.DataFim = new DateTime(2026, 12, 4);   // só a sexta à noite, 1 quadra: não cabe
        t.HoraInicioDoDia = new TimeSpan(18, 0, 0);
        t.HoraFimDoDia = new TimeSpan(23, 0, 0);
        t.QuantidadeQuadras = 1;
        t.TempoPrevistoPartidaMinutos = 50;
        await ctx.SaveChangesAsync();

        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);
        await controller.Details(t.Id, timeFiltroId: null, categoriaFiltroIds: null);
        var prev = Assert.IsType<PrevisaoGradeVM>(controller.ViewBag.PrevisaoGrade);

        var cheio = await ctx.Torneios.Include(x => x.Categorias).ThenInclude(x => x.Duplas).FirstAsync(x => x.Id == t.Id);
        var semHora = PreviaPorFase.Montar(cheio, new List<string> { "Quadra 1" }).Sum(l => l.SemHorario);
        Assert.True(semHora > 0);
        Assert.Equal(semHora, prev.JogosQueNaoCabem);

        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var tela = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Details.cshtml")));
        Assert.Contains("prev.JogosQueNaoCabem", tela);
    }
}
