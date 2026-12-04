using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 04/12/2026, print do Controle da Partida: *"esse botão tem q vir já marcado"* — o
// "Usar este link em todos os próximos jogos desta quadra". A câmera cobre a quadra o dia todo.
//
// ⚠️ MARCADA POR PADRÃO, ELA VIAJA EM TODO "SALVAR" — inclusive no jogo sem link. O servidor
// copiava o link VAZIO pros próximos jogos da quadra e apagava a câmera de todos. Agora link
// vazio não se espalha.
public class LinkDaQuadraMarcadoTests
{
    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Partidas", "ControlePlacar.cshtml")));
    }

    [Fact]
    public void A_caixa_vem_marcada()
    {
        var t = Tela();
        int i = t.IndexOf("id=\"aplicarLinkNaQuadra\"", StringComparison.Ordinal);
        int ini = t.LastIndexOf("<input", i, StringComparison.Ordinal);
        Assert.Contains(" checked", t[ini..t.IndexOf('>', i)]);
    }

    [Fact]
    public async Task Salvar_sem_link_com_a_caixa_marcada_nao_apaga_a_camera_dos_proximos_jogos()
    {
        using var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, 4);
        var d = await ctx.Duplas.Where(x => x.CategoriaId == c.Id).OrderBy(x => x.Id).ToListAsync();
        var agora = TestInfra.NovoJogo(ctx, c, d[0], d[1]);
        var depois = TestInfra.NovoJogo(ctx, c, d[2], d[3], horario: new DateTime(2026, 9, 12, 9, 0, 0));
        agora.NomeQuadra = depois.NomeQuadra = "Quadra 1";
        depois.LinkTransmissao = "https://youtube.com/camera-da-quadra-1";
        await ctx.SaveChangesAsync();

        await TestInfra.NovoPartidasController(ctx, org.Id)
            .ControlePlacar(agora.Id, "Agendada", 0, 0, "Quadra 1", linkTransmissao: null, aplicarLinkNaQuadra: true);

        Assert.Equal("https://youtube.com/camera-da-quadra-1",
            (await ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == depois.Id)).LinkTransmissao);
    }

    [Fact]
    public async Task Com_link_a_caixa_marcada_continua_levando_o_link_pros_proximos()
    {
        using var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, 4);
        var d = await ctx.Duplas.Where(x => x.CategoriaId == c.Id).OrderBy(x => x.Id).ToListAsync();
        var agora = TestInfra.NovoJogo(ctx, c, d[0], d[1]);
        var depois = TestInfra.NovoJogo(ctx, c, d[2], d[3], horario: new DateTime(2026, 9, 12, 9, 0, 0));
        agora.NomeQuadra = depois.NomeQuadra = "Quadra 1";
        await ctx.SaveChangesAsync();

        await TestInfra.NovoPartidasController(ctx, org.Id)
            .ControlePlacar(agora.Id, "Agendada", 0, 0, "Quadra 1", "https://youtube.com/nova", aplicarLinkNaQuadra: true);

        Assert.Equal("https://youtube.com/nova",
            (await ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == depois.Id)).LinkTransmissao);
    }
}
