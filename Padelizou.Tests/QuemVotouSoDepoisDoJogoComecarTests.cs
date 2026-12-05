using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 05/12/2026: *"No palpitômetro, para os jogadores, só vai mostrar quem votou em quem
// quando começar os jogos, antes disso, somente eu vejo"*. O jogo que ainda não começou guarda os
// nomes; quem vê antes é só o admin da plataforma (nem o organizador). Depois que começa, volta a
// regra de sempre — inclusive o "ocultar quem votou" do organizador.
public class QuemVotouSoDepoisDoJogoComecarTests
{
    [Theory]
    [InlineData(false, "Agendada", false, false, false)]   // jogador, antes de começar
    [InlineData(false, "Agendada", false, true, false)]    // nem o organizador antes de começar
    [InlineData(true, "Agendada", false, false, true)]     // o admin vê antes
    [InlineData(false, "AoVivo", false, false, true)]      // começou: todo mundo
    [InlineData(false, "Finalizada", false, false, true)]
    [InlineData(false, "AoVivo", true, false, false)]      // começou, mas o organizador ocultou
    [InlineData(false, "AoVivo", true, true, true)]        // ... e quem organiza continua vendo
    public void A_regra(bool admin, string status, bool ocultarDoTorneio, bool organiza, bool ve) =>
        Assert.Equal(ve, QuemVotouNoPalpitometro.PodeVer(admin, status, ocultarDoTorneio, organiza));

    private static async Task<(DbPadelContext ctx, Partida partida, Jogador org, Jogador torcedor, Jogador admin)> MontarAsync()
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 2);
        var duplas = ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).ToList();
        var partida = new Partida
        {
            TorneioId = torneio.Id, CategoriaId = categoria.Id, Dupla1Id = duplas[0].Id, Dupla2Id = duplas[1].Id,
            Status = "Agendada", Fase = FasesTorneio.FaseDeGrupos, Codigo = "P1",
        };
        ctx.Partidas.Add(partida);
        var torcedor = new Jogador { Nome = "Torcedor", Cpf = "52998224725" };
        var admin = new Jogador { Nome = "Felipe", Cpf = "11144477735", IsAdminRaiz = true };
        ctx.Jogadores.AddRange(torcedor, admin);
        await ctx.SaveChangesAsync();
        await new PalpiteService(ctx).RegistrarVotoAsync(partida.Id, torcedor.Id, duplas[0].Id, 9, 4);
        return (ctx, partida, org, torcedor, admin);
    }

    [Fact]
    public async Task Antes_de_comecar_jogador_e_organizador_nao_recebem_os_nomes_e_o_admin_recebe()
    {
        var (ctx, partida, org, torcedor, admin) = await MontarAsync();
        using var _ = ctx;

        Assert.IsType<ForbidResult>(await TestInfra.NovoPartidasController(ctx, torcedor.Id, palpites: new PalpiteService(ctx)).VerVotos(partida.Id));
        Assert.IsType<ForbidResult>(await TestInfra.NovoPartidasController(ctx, org.Id, palpites: new PalpiteService(ctx)).VerVotos(partida.Id));
        Assert.IsType<ForbidResult>(await TestInfra.NovoPartidasController(ctx, null, palpites: new PalpiteService(ctx)).VerVotos(partida.Id));
        Assert.IsType<JsonResult>(await TestInfra.NovoPartidasController(ctx, admin.Id, palpites: new PalpiteService(ctx)).VerVotos(partida.Id));
    }

    [Fact]
    public async Task Depois_que_o_jogo_comeca_o_jogador_ve()
    {
        var (ctx, partida, _, torcedor, _) = await MontarAsync();
        using var _ = ctx;
        partida.Status = "AoVivo";
        await ctx.SaveChangesAsync();

        var json = Assert.IsType<JsonResult>(await TestInfra.NovoPartidasController(ctx, torcedor.Id, palpites: new PalpiteService(ctx)).VerVotos(partida.Id));
        Assert.Equal("Torcedor", Assert.Single(Assert.IsType<VotantesPartidaVM>(json.Value).VotantesDupla1).Nome);
    }

    [Fact]
    public async Task Os_palpites_de_cada_um_nao_mostram_jogo_que_nao_comecou_pra_quem_nao_e_admin()
    {
        var (ctx, partida, org, torcedor, admin) = await MontarAsync();
        using var _ = ctx;
        int torneioId = partida.TorneioId!.Value;

        var deOutro = await TestInfra.NovoTorneiosController(ctx, org.Id).PalpitesDoPalpiteiro(torneioId, torcedor.Id);
        Assert.IsNotType<JsonResult>(deOutro);   // nada começou: não há o que mostrar

        var doAdmin = Assert.IsType<JsonResult>(await TestInfra.NovoTorneiosController(ctx, admin.Id).PalpitesDoPalpiteiro(torneioId, torcedor.Id));
        Assert.NotNull(doAdmin.Value);
    }

    [Fact]
    public void As_duas_telas_do_palpitometro_seguem_a_regra()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        foreach (var tela in new[] { "_Palpitometro.cshtml", "_JogoEmLinha.cshtml" })
        {
            var t = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
                dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", tela)));
            Assert.Contains("QuemVotouNoPalpitometro.JogoJaComecou(", t);
        }
    }
}
