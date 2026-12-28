using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Tests;

// A TELA DO LÁPIS FICA ABERTA ENQUANTO O JOGO ANDA (25/12/2026).
//
// Ela devolvia a situação e o placar de quando foi aberta: quem entrava no 3 x 2 pra trocar a quadra
// e salvava com o jogo em 5 x 3 punha o 3 x 2 de volta; quem abria com o jogo ainda agendado tirava
// da quadra um jogo em andamento; e escolher "Ao Vivo" num jogo encerrado o reabria sem desfazer nada
// do que o resultado tinha gerado (a fase seguinte, o Padelímetro, o campeão).
//
// A régua é a mesma do "não toquei neste lado" da Mesa e da lista ao vivo: vale o que a pessoa mudou.
public class OLapisSoGravaOQueAPessoaMudouTests
{
    private static async Task<(Torneio torneio, Partida jogo, List<Dupla> duplas, Jogador org)> MontarAsync(
        DbPadelContext ctx, string status, int? games1, int? games2, string fase = "Semifinal")
    {
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 3, status: "Fase de Grupos");
        ctx.Quadras.AddRange(
            new Quadra { TorneioId = torneio.Id, Nome = "Quadra 1" },
            new Quadra { TorneioId = torneio.Id, Nome = "Quadra 2" });

        var duplas = await ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).OrderBy(d => d.Id).ToListAsync();
        var jogo = new Partida
        {
            CategoriaId = categoria.Id, TorneioId = torneio.Id, Codigo = "J1", Fase = fase,
            Dupla1Id = duplas[0].Id, Dupla2Id = duplas[1].Id, NomeQuadra = "Quadra 1",
            Status = status, GamesDupla1 = games1, GamesDupla2 = games2,
            HorarioInicioReal = status == "Agendada" ? null : DateTime.Now.AddMinutes(-20),
        };
        if (status == "Finalizada") jogo.VencedorId = QuemVenceu.Da(jogo);
        ctx.Partidas.Add(jogo);
        await ctx.SaveChangesAsync();
        return (torneio, jogo, duplas, org);
    }

    private static PlacarVisto Visto(string status, int? games1, int? games2, string? quadra = "Quadra 1",
        int? sacando = null) =>
        new() { Status = status, Games1 = games1, Games2 = games2, Quadra = quadra, Sacando = sacando };

    private static Task<Partida> NoBancoAsync(DbPadelContext ctx, Partida jogo) =>
        ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == jogo.Id);

    // ---- a tela velha ----

    [Fact]
    public async Task Trocar_a_quadra_nao_devolve_o_placar_de_quando_a_tela_abriu()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, _, org) = await MontarAsync(ctx, "AoVivo", 5, 3);

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "AoVivo", 3, 2, "Quadra 2", null, visto: Visto("AoVivo", 3, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal((5, 3), (salvo.GamesDupla1, salvo.GamesDupla2));
        Assert.Equal("Quadra 2", salvo.NomeQuadra);
    }

    [Fact]
    public async Task Tela_aberta_com_o_jogo_agendado_nao_tira_o_jogo_da_quadra()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, _, org) = await MontarAsync(ctx, "AoVivo", 2, 1);

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "Agendada", null, null, "Quadra 2", null, visto: Visto("Agendada", null, null));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal("AoVivo", salvo.Status);
        Assert.Equal((2, 1), (salvo.GamesDupla1, salvo.GamesDupla2));
        Assert.NotNull(salvo.HorarioInicioReal);
        Assert.Equal("Quadra 2", salvo.NomeQuadra);
    }

    [Fact]
    public async Task Quem_mexe_num_lado_so_grava_esse_lado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, _, org) = await MontarAsync(ctx, "AoVivo", 3, 4);

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "AoVivo", 4, 2, "Quadra 1", null, visto: Visto("AoVivo", 3, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal((4, 4), (salvo.GamesDupla1, salvo.GamesDupla2));
    }

    [Fact]
    public async Task O_saque_e_a_quadra_que_ninguem_mexeu_ficam_como_estao()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, duplas, org) = await MontarAsync(ctx, "AoVivo", 3, 2);
        jogo.DuplaSacandoId = duplas[1].Id;   // o saque virou depois que a tela abriu
        jogo.NomeQuadra = "Quadra 2";         // e o jogo mudou de quadra
        await ctx.SaveChangesAsync();

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "AoVivo", 4, 2, "Quadra 1", null, duplaSacandoId: duplas[0].Id,
            visto: Visto("AoVivo", 3, 2, sacando: duplas[0].Id));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal(duplas[1].Id, salvo.DuplaSacandoId);
        Assert.Equal("Quadra 2", salvo.NomeQuadra);
        Assert.Equal(4, salvo.GamesDupla1);
    }

    [Fact]
    public async Task Placar_digitado_num_jogo_que_encerrou_no_meio_tempo_e_recusado()
    {
        // A pessoa achava que estava marcando um jogo em quadra. Gravar viraria uma correção de
        // resultado que ninguém pediu.
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, duplas, org) = await MontarAsync(ctx, "Finalizada", 5, 7);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        var resposta = await controller.ControlePlacar(
            jogo.Id, "AoVivo", 6, 5, "Quadra 1", null, visto: Visto("AoVivo", 5, 5));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal("Finalizada", salvo.Status);
        Assert.Equal((5, 7), (salvo.GamesDupla1, salvo.GamesDupla2));
        Assert.Equal(duplas[1].Id, salvo.VencedorId);
        Assert.Contains("encerrad", controller.TempData["Erro"]?.ToString());
        Assert.Equal("ControlePlacar", Assert.IsType<RedirectToActionResult>(resposta).ActionName);
    }

    // ---- o jogo decidido em sets ----

    private static async Task<(Partida jogo, List<Dupla> duplas, Jogador org)> EmDoisSetsAsync(DbPadelContext ctx)
    {
        var (torneio, jogo, duplas, org) = await MontarAsync(ctx, "Finalizada", 6, 2);
        (torneio.SetsFaseFinal, torneio.GamesFaseFinal) = (2, 6);
        (jogo.SetsDupla1, jogo.SetsDupla2, jogo.PlacarDosSets) = (2, 0, "6-3 6-2");
        await ctx.SaveChangesAsync();
        return (jogo, duplas, org);
    }

    [Fact]
    public async Task Inverter_os_games_de_um_jogo_decidido_em_sets_e_recusado_dizendo_como_corrigir()
    {
        // Os games da tela são só os do último set: quem venceu sai dos sets. A tela salvava o 2 x 6 e a
        // vitória continuava com quem fez 2, sem dizer nada.
        using var ctx = TestInfra.NovoContexto();
        var (jogo, duplas, org) = await EmDoisSetsAsync(ctx);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ControlePlacar(
            jogo.Id, "Finalizada", 2, 6, "Quadra 1", null, visto: Visto("Finalizada", 6, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal((6, 2), (salvo.GamesDupla1, salvo.GamesDupla2));
        Assert.Equal(duplas[0].Id, salvo.VencedorId);
        Assert.Contains("Agendada", controller.TempData["Erro"]?.ToString());
    }

    [Fact]
    public async Task Corrigir_o_ultimo_set_sem_mudar_quem_venceu_acerta_tambem_o_texto_dos_sets()
    {
        using var ctx = TestInfra.NovoContexto();
        var (jogo, duplas, org) = await EmDoisSetsAsync(ctx);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ControlePlacar(
            jogo.Id, "Finalizada", 6, 4, "Quadra 1", null, visto: Visto("Finalizada", 6, 2));

        Assert.Null(controller.TempData["Erro"]);
        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal((6, 4, "6-3 6-4"), (salvo.GamesDupla1, salvo.GamesDupla2, salvo.PlacarDosSets));
        Assert.Equal((2, 0, duplas[0].Id), (salvo.SetsDupla1, salvo.SetsDupla2, salvo.VencedorId));
    }

    // Decidido no super tie-break, o último "set" são os PONTOS, e os games da tela ficam em 0 x 0.
    [Theory]
    [InlineData(0, 0, 10, 6, "6-3 4-6 [10-6]")]
    [InlineData(6, 4, 10, 8, null)]     // games que não são de set nenhum
    [InlineData(0, 0, 8, 10, null)]     // daria o jogo pra outra dupla
    public async Task No_super_tie_break_o_que_se_corrige_sao_os_pontos(
        int games1, int games2, int pontos1, int pontos2, string? ficou)
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, jogo, duplas, org) = await MontarAsync(ctx, "Finalizada", 0, 0);
        (torneio.SetsFaseFinal, torneio.GamesFaseFinal, torneio.PontosTieBreakFinal) = (3, 6, TieBreakDoJogo.SuperTieBreak);
        (jogo.SetsDupla1, jogo.SetsDupla2, jogo.PlacarDosSets) = (2, 1, "6-3 4-6 [10-8]");
        (jogo.PontosTieBreak1, jogo.PontosTieBreak2, jogo.VencedorId) = (10, 8, duplas[0].Id);
        await ctx.SaveChangesAsync();
        var visto = Visto("Finalizada", 0, 0);
        (visto.Pontos1, visto.Pontos2) = (10, 8);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ControlePlacar(jogo.Id, "Finalizada", games1, games2, "Quadra 1", null,
            pontosTieBreak1: pontos1, pontosTieBreak2: pontos2, visto: visto);

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal(ficou == null, controller.TempData["Erro"] != null);
        Assert.Equal(ficou ?? "6-3 4-6 [10-8]", salvo.PlacarDosSets);
        Assert.Equal((0, 0), (salvo.GamesDupla1, salvo.GamesDupla2));
        Assert.Equal((10, ficou == null ? 8 : pontos2), (salvo.PontosTieBreak1, salvo.PontosTieBreak2));
        Assert.Equal(duplas[0].Id, salvo.VencedorId);
    }

    // ---- voltar atrás um jogo encerrado ----

    [Fact]
    public async Task Escolher_ao_vivo_num_jogo_encerrado_faz_o_mesmo_que_o_reabrir()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, jogo, duplas, org) = await MontarAsync(ctx, "Finalizada", 6, 2);
        await new PadelimetroService(ctx).AplicarAsync(jogo.Id);
        Assert.NotEmpty(ctx.HistoricosDePadelimetro.Where(h => h.PartidaId == jogo.Id));
        ctx.Partidas.Add(new Partida
        {
            CategoriaId = jogo.CategoriaId, TorneioId = torneio.Id, Codigo = "F1", Fase = "Final",
            Dupla1Id = duplas[0].Id, Dupla2Id = duplas[2].Id, Status = "Agendada",
        });
        await ctx.SaveChangesAsync();

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "AoVivo", 6, 2, "Quadra 1", null, visto: Visto("Finalizada", 6, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal("AoVivo", salvo.Status);
        Assert.Null(salvo.VencedorId);
        Assert.False(await ctx.Partidas.AnyAsync(p => p.Fase == "Final"));
        Assert.Empty(ctx.HistoricosDePadelimetro.Where(h => h.PartidaId == jogo.Id));
    }

    [Theory]
    [InlineData("AoVivo")]
    [InlineData("Agendada")]
    public async Task Com_a_fase_seguinte_em_quadra_o_lapis_tambem_nao_reabre(string escolhido)
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, jogo, duplas, org) = await MontarAsync(ctx, "Finalizada", 6, 2);
        ctx.Partidas.Add(new Partida
        {
            CategoriaId = jogo.CategoriaId, TorneioId = torneio.Id, Codigo = "F1", Fase = "Final",
            Dupla1Id = duplas[0].Id, Dupla2Id = duplas[2].Id, Status = "AoVivo",
        });
        await ctx.SaveChangesAsync();

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ControlePlacar(jogo.Id, escolhido, 6, 2, "Quadra 1", null, visto: Visto("Finalizada", 6, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal("Finalizada", salvo.Status);
        Assert.Equal(duplas[0].Id, salvo.VencedorId);
        Assert.NotNull(controller.TempData["Erro"]);
        Assert.True(await ctx.Partidas.AnyAsync(p => p.Fase == "Final"));
    }

    [Theory]
    [InlineData("Finalizada", 6, 2)]
    [InlineData("AoVivo", 4, 3)]
    public async Task Voltar_pra_agendada_pelo_lapis_tira_o_placar(string antes, int g1, int g2)
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, duplas, org) = await MontarAsync(ctx, antes, g1, g2);
        jogo.SetsDupla1 = 1;
        jogo.DuplaSacandoId = duplas[0].Id;
        await ctx.SaveChangesAsync();

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "Agendada", g1, g2, "Quadra 1", null, visto: Visto(antes, g1, g2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal("Agendada", salvo.Status);
        Assert.Null(salvo.GamesDupla1);
        Assert.Null(salvo.GamesDupla2);
        Assert.Null(salvo.SetsDupla1);
        Assert.Null(salvo.VencedorId);
        Assert.Null(salvo.DuplaSacandoId);
        Assert.Null(salvo.HorarioInicioReal);
    }

    // ---- finalizar sem vencedor ----

    [Theory]
    [InlineData(null, null)]
    [InlineData(4, 4)]
    [InlineData(0, 0)]
    public async Task Finalizar_em_branco_ou_empatado_pelo_lapis_e_recusado(int? g1, int? g2)
    {
        // Saía com a dupla 1 vencedora, calado. O Finalizar da lista e o da Mesa já recusavam.
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, _, org) = await MontarAsync(ctx, "AoVivo", 3, 2);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ControlePlacar(jogo.Id, "Finalizada", g1, g2, "Quadra 1", null, visto: Visto("AoVivo", 3, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal("AoVivo", salvo.Status);
        Assert.Null(salvo.VencedorId);
        Assert.NotNull(controller.TempData["Erro"]);
    }

    [Fact]
    public async Task Corrigir_um_jogo_encerrado_pra_empate_e_recusado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, duplas, org) = await MontarAsync(ctx, "Finalizada", 6, 2);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ControlePlacar(jogo.Id, "Finalizada", 6, 6, "Quadra 1", null, visto: Visto("Finalizada", 6, 2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.Equal((6, 2), (salvo.GamesDupla1, salvo.GamesDupla2));
        Assert.Equal(duplas[0].Id, salvo.VencedorId);
        Assert.NotNull(controller.TempData["Erro"]);
    }

    // ---- o W.O. ----

    [Fact]
    public async Task Trocar_a_quadra_de_um_WO_nao_apaga_o_WO()
    {
        // Sem a marca, o 6 x 0 que ninguém jogou entrava no Padelímetro como jogo de verdade.
        using var ctx = TestInfra.NovoContexto();
        var (_, jogo, duplas, org) = await MontarAsync(ctx, "AoVivo", null, null);
        await TestInfra.NovoPartidasController(ctx, org.Id).RegistrarWo(jogo.Id, duplas[1].Id);
        var wo = await NoBancoAsync(ctx, jogo);

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "Finalizada", wo.GamesDupla1, wo.GamesDupla2, "Quadra 2", null,
            visto: Visto("Finalizada", wo.GamesDupla1, wo.GamesDupla2));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.True(EncerramentoPorWo.Foi(salvo));
        Assert.Equal("Quadra 2", salvo.NomeQuadra);
        Assert.Empty(ctx.HistoricosDePadelimetro);
    }

    [Fact]
    public async Task Corrigir_o_placar_de_um_WO_vale_o_placar_novo_e_nao_o_set_do_WO()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, jogo, duplas, org) = await MontarAsync(ctx, "AoVivo", null, null);
        torneio.SetsFaseFinal = 2;      // o W.O. grava 2 x 0 em sets
        torneio.GamesFaseFinal = 6;
        await ctx.SaveChangesAsync();
        await TestInfra.NovoPartidasController(ctx, org.Id).RegistrarWo(jogo.Id, duplas[1].Id);

        await TestInfra.NovoPartidasController(ctx, org.Id).ControlePlacar(
            jogo.Id, "Finalizada", 3, 6, "Quadra 1", null, visto: Visto("Finalizada", 6, 0));

        var salvo = await NoBancoAsync(ctx, jogo);
        Assert.False(EncerramentoPorWo.Foi(salvo));
        Assert.Equal(duplas[1].Id, salvo.VencedorId);
    }

    // ---- a tela ----

    [Fact]
    public void A_tela_manda_junto_o_que_ela_mostrava()
    {
        var tela = CssDoSite.View("Partidas", "ControlePlacar.cshtml");

        foreach (var campo in typeof(PlacarVisto).GetProperties())
            Assert.Contains($"name=\"visto.{campo.Name}\"", tela);
    }
}
