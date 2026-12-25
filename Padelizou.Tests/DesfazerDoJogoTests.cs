using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// Desfazer o clique errado na Mesa. De celular, no balcão, com fila esperando, tocar no play
// do jogo de baixo ou finalizar a partida errada acontece — e não tinha volta.
//
// ⚠️ Reabrir uma finalizada é MUITO mais que trocar o status: a finalização carimba a fase do
// perdedor, move o Padelímetro dos 4 jogadores e manda o robô CRIAR A FASE SEGUINTE. Estes
// testes existem porque desfazer pela metade é pior que não desfazer.
public class DesfazerDoJogoTests
{
    // ---- Ao Vivo → Agendada ----

    [Fact]
    public async Task Play_errado_volta_pra_agendado_sem_perder_hora_nem_quadra()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        var jogo = await ctx.Partidas.FirstAsync(p => p.TorneioId == torneio.Id);
        var horaAntes = jogo.HorarioPrevisto;
        var quadraAntes = jogo.NomeQuadra;

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ColocarNoAr(jogo.Id);
        Assert.Equal("AoVivo", (await ctx.Partidas.FindAsync(jogo.Id))!.Status);

        await controller.VoltarParaAgendado(jogo.Id);

        var depois = await ctx.Partidas.FindAsync(jogo.Id);
        Assert.Equal("Agendada", depois!.Status);
        Assert.Null(depois.HorarioInicioReal);
        Assert.Equal(horaAntes, depois.HorarioPrevisto);    // a grade não se mexe
        Assert.Equal(quadraAntes, depois.NomeQuadra);
    }

    [Fact]
    public void Voltar_pra_agendado_apaga_a_contagem_do_tie_break_junto_com_o_placar()
    {
        // ⚠️ O tie-break tem que ir embora com os games (12/09/2026). Ele é contagem DE UM
        // PLACAR: um jogo tirado da quadra e chamado de novo voltaria 0 x 0 com "tie-break 7-5"
        // pendurado embaixo — número que ninguém sabe de onde veio, que é exatamente o que este
        // método existe pra evitar. Mesmo motivo do saque, que já era apagado aqui.
        var jogo = new Partida
        {
            Codigo = "AAA", Status = "AoVivo",
            GamesDupla1 = 8, GamesDupla2 = 8,
            PontosTieBreak1 = 7, PontosTieBreak2 = 5,
        };

        DesfazerDoJogo.VoltarParaAgendado(jogo);

        Assert.Null(jogo.GamesDupla1);
        Assert.Null(jogo.PontosTieBreak1);
        Assert.Null(jogo.PontosTieBreak2);
    }

    [Fact]
    public void Jogo_finalizado_nao_volta_pra_agendado_por_esse_caminho()
    {
        // Pra esse existe o REABRIR, que desfaz a cascata. Voltar direto pra agendado deixaria
        // o Padelímetro aplicado e a fase seguinte de pé.
        var jogo = new Partida { Codigo = "AAA", Status = "Finalizada" };

        var motivo = DesfazerDoJogo.MotivoParaNaoVoltarParaAgendado(jogo);

        Assert.NotNull(motivo);
        Assert.Contains("EM QUADRA", motivo);
    }

    // ---- Finalizada → Ao Vivo ----

    [Fact]
    public async Task Reabrir_desfaz_a_fase_que_aquele_resultado_gerou()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        var grupos = await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).ToListAsync();
        foreach (var jogo in grupos)
            await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, jogo, 9, 3);

        // O último jogo de grupo fez nascer a semifinal.
        var semis = await ctx.Partidas
            .Where(p => p.CategoriaId == categoria.Id && p.Fase == "Semifinal").ToListAsync();
        Assert.NotEmpty(semis);

        var ultimo = grupos.Last();
        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ReabrirPartida(ultimo.Id);

        var reaberto = await ctx.Partidas.FindAsync(ultimo.Id);
        Assert.Equal("AoVivo", reaberto!.Status);
        Assert.Null(reaberto.VencedorId);

        // A semifinal saiu de cena: ela era consequência do resultado que acabou de sumir.
        Assert.Empty(await ctx.Partidas
            .Where(p => p.CategoriaId == categoria.Id && p.Fase == "Semifinal").ToListAsync());

        // E nasce de novo ao confirmar o resultado.
        await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, reaberto, 9, 3);
        Assert.NotEmpty(await ctx.Partidas
            .Where(p => p.CategoriaId == categoria.Id && p.Fase == "Semifinal").ToListAsync());
    }

    [Fact]
    public async Task Reabrir_e_RECUSADO_se_a_fase_seguinte_ja_comecou()
    {
        // A trava que importa: apagar uma semifinal com gente na quadra seria muito pior que
        // conviver com um placar errado — que se corrige pelo lápis.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        var grupos = await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).ToListAsync();
        foreach (var jogo in grupos)
            await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, jogo, 9, 3);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);

        // Uma semifinal entra em quadra.
        var semi = await ctx.Partidas
            .FirstAsync(p => p.CategoriaId == categoria.Id && p.Fase == "Semifinal");
        await controller.ColocarNoAr(semi.Id);

        var ultimoDeGrupo = grupos.Last();
        await controller.ReabrirPartida(ultimoDeGrupo.Id);

        Assert.NotNull(controller.TempData["Erro"]);
        Assert.Equal("Finalizada", (await ctx.Partidas.FindAsync(ultimoDeGrupo.Id))!.Status);
        // E a semifinal continua de pé, com quem está jogando nela.
        Assert.Equal("AoVivo", (await ctx.Partidas.FindAsync(semi.Id))!.Status);
    }

    [Fact]
    public async Task Reabrir_a_final_devolve_o_torneio_pra_andamento_e_tira_o_campeao()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        for (int volta = 0; volta < 6; volta++)
        {
            var pendentes = await ctx.Partidas
                .Where(p => p.CategoriaId == categoria.Id && p.Status != "Finalizada").ToListAsync();
            if (pendentes.Count == 0) break;
            foreach (var jogo in pendentes)
                await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, jogo, 9, 3);
        }

        var final = await ctx.Partidas.SingleAsync(p => p.CategoriaId == categoria.Id && p.Fase == "Final");
        Assert.Equal("Finalizado", (await ctx.Torneios.FindAsync(torneio.Id))!.Status);
        Assert.Equal(1, await ctx.Duplas.CountAsync(d => d.CategoriaId == categoria.Id && d.UltimaFase == "Campeao"));

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ReabrirPartida(final.Id);

        Assert.Equal("AoVivo", (await ctx.Partidas.FindAsync(final.Id))!.Status);
        Assert.NotEqual("Finalizado", (await ctx.Torneios.FindAsync(torneio.Id))!.Status);
        Assert.Equal(0, await ctx.Duplas.CountAsync(d => d.CategoriaId == categoria.Id && d.UltimaFase == "Campeao"));
    }

    [Fact]
    public async Task Reabrir_devolve_UltimaFase_ao_PADRAO_e_nunca_a_nulo()
    {
        // ⚠️ Isto explodiu em produção no meio do torneio: eu limpava com `null` e a coluna é
        // NOT NULL no banco. O teste anterior passou porque o provedor EM MEMÓRIA não impõe
        // NOT NULL — por isso este confere o VALOR, e não só o "salvou sem erro".
        //
        // Regra pra levar adiante: campo obrigatório se "limpa" voltando ao PADRÃO do modelo
        // (aqui "Grupos" = ainda não foi eliminada), nunca pra nulo.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        foreach (var jogo in await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).ToListAsync())
            await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, jogo, 9, 3);

        var semi = await ctx.Partidas
            .FirstAsync(p => p.CategoriaId == categoria.Id && p.Fase == "Semifinal");
        await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, semi, 9, 5);

        var perdedorId = semi.VencedorId == semi.Dupla1Id ? semi.Dupla2Id : semi.Dupla1Id;
        Assert.Equal("Semifinal", (await ctx.Duplas.FindAsync(perdedorId))!.UltimaFase);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ReabrirPartida(semi.Id);

        var perdedor = await ctx.Duplas.FindAsync(perdedorId);
        Assert.NotNull(perdedor!.UltimaFase);
        Assert.Equal("Grupos", perdedor.UltimaFase);

        // E nenhuma dupla do torneio pode ficar com o campo nulo depois de qualquer desfazer.
        Assert.All(await ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).ToListAsync(),
            d => Assert.False(string.IsNullOrEmpty(d.UltimaFase)));
    }

    [Fact]
    public async Task Reabrir_desfaz_o_Padelimetro_daquele_jogo()
    {
        // O nível dos 4 jogadores volta ao que era, e a linha some do extrato — senão o
        // gráfico do perfil guardaria para sempre um jogo que não aconteceu.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        var jogo = await ctx.Partidas.FirstAsync(p => p.CategoriaId == categoria.Id);
        await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, jogo, 9, 3);

        var extrato = await ctx.HistoricosDePadelimetro.Where(h => h.PartidaId == jogo.Id).ToListAsync();
        var niveisAntes = extrato.ToDictionary(h => h.JogadorId, h => h.NivelAntes);

        var controller = TestInfra.NovoPartidasController(ctx, org.Id);
        await controller.ReabrirPartida(jogo.Id);

        Assert.Empty(await ctx.HistoricosDePadelimetro.Where(h => h.PartidaId == jogo.Id).ToListAsync());
        foreach (var (jogadorId, nivel) in niveisAntes)
            Assert.Equal(nivel, (await ctx.Jogadores.FindAsync(jogadorId))!.Padelimetro);
    }

    [Fact]
    public async Task Reabrir_nao_reescreve_a_hora_em_que_o_jogo_comecou()
    {
        // Finalizado sem querer, com os jogadores ainda em quadra: o cronômetro continua de onde estava.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        var inicio = new DateTime(2026, 9, 4, 19, 3, 0);
        var jogo = await ctx.Partidas.FirstAsync(p => p.CategoriaId == categoria.Id);
        jogo.HorarioInicioReal = inicio;
        await TestInfra.FinalizarComPlacarAsync(ctx, doTorneio, jogo, 9, 3);

        await TestInfra.NovoPartidasController(ctx, org.Id).ReabrirPartida(jogo.Id);

        var reaberto = await ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == jogo.Id);
        Assert.Equal("AoVivo", reaberto.Status);
        Assert.Equal(inicio, reaberto.HorarioInicioReal);
        Assert.Null(reaberto.HorarioFimReal);
    }

    // ---- o W.O. reaberto ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]   // em jogo de 2 sets o W.O. grava 2 x 0: o jogo já nascia "decidido"
    public async Task Reabrir_um_WO_devolve_o_jogo_sem_placar_e_vence_quem_ganhar_na_quadra(int sets)
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 3, status: "Fase de Grupos");
        (torneio.SetsFaseFinal, torneio.GamesFaseFinal) = (sets, 6);
        var duplas = await ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).OrderBy(d => d.Id).ToListAsync();
        var jogo = new Partida
        {
            CategoriaId = categoria.Id, TorneioId = torneio.Id, Codigo = "SF1", Fase = "Semifinal",
            Dupla1Id = duplas[0].Id, Dupla2Id = duplas[1].Id, Status = "Agendada",
        };
        ctx.Partidas.Add(jogo);
        await ctx.SaveChangesAsync();

        // A dupla 2 não apareceu… e chegou atrasada.
        await TestInfra.NovoPartidasController(ctx, org.Id).RegistrarWo(jogo.Id, duplas[1].Id);
        var mesa = TestInfra.NovoPartidasController(ctx, org.Id);
        await mesa.ReabrirPartida(jogo.Id);

        Assert.Contains("sem placar", mesa.TempData["Sucesso"] as string);
        var reaberto = await ctx.Partidas.SingleAsync(p => p.Id == jogo.Id);
        Assert.Equal((0, 0), (reaberto.GamesDupla1 ?? 0, reaberto.GamesDupla2 ?? 0));
        Assert.Equal((0, 0), (reaberto.SetsDupla1 ?? 0, reaberto.SetsDupla2 ?? 0));

        // Jogado de verdade, marcado pelo + do card (que só escreve games): quem ganhou é a dupla 2.
        reaberto.GamesDupla1 = 3;
        reaberto.GamesDupla2 = 6;
        if (sets == 2) reaberto.SetsDupla2 = 2;
        await ctx.SaveChangesAsync();
        await TestInfra.NovoTorneiosController(ctx, org.Id).FinalizarPartida(jogo.Id);

        Assert.Equal(duplas[1].Id, (await ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == jogo.Id)).VencedorId);
    }

    [Fact]
    public void Voltar_pra_agendado_leva_tambem_os_sets_ja_fechados()
    {
        // O jogo chamado de novo aparecia com o "6-3" da primeira tentativa.
        var jogo = new Partida { Codigo = "AAA", Status = "AoVivo", PlacarDosSets = "6-3", SetsDupla1 = 1 };

        DesfazerDoJogo.VoltarParaAgendado(jogo);

        Assert.Null(jogo.PlacarDosSets);
    }

    [Fact]
    public async Task Quem_nao_organiza_nao_desfaz_nada()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6);
        var doTorneio = TestInfra.NovoTorneiosController(ctx, org.Id);
        await doTorneio.GerarChaves(torneio.Id);

        var jogo = await ctx.Partidas.FirstAsync(p => p.TorneioId == torneio.Id);
        await TestInfra.NovoPartidasController(ctx, org.Id).ColocarNoAr(jogo.Id);

        var xereta = new Jogador { Nome = "Xereta", Cpf = "99900000095" };
        ctx.Jogadores.Add(xereta);
        await ctx.SaveChangesAsync();

        var controller = TestInfra.NovoPartidasController(ctx, xereta.Id);

        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(await controller.VoltarParaAgendado(jogo.Id));
        Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(await controller.ReabrirPartida(jogo.Id));
        Assert.Equal("AoVivo", (await ctx.Partidas.FindAsync(jogo.Id))!.Status);
    }

    // ---- a ordem das fases, que decide o que é "depois" ----

    [Fact]
    public void Fase_desconhecida_nunca_e_tratada_como_posterior()
    {
        // Fase de seed antigo não faz parte de corrente nenhuma. Apagar um jogo desses por
        // engano seria bem pior que não apagar.
        var grupo = new Partida { Codigo = "G", Fase = "Grupo A", CategoriaId = 1 };
        var esquisita = new Partida { Id = 2, Codigo = "??", Fase = "Fase Antiga", CategoriaId = 1 };

        Assert.Equal(-1, DesfazerDoJogo.OrdemDaFase("Fase Antiga"));
        Assert.Empty(DesfazerDoJogo.GeradosDepois(grupo, new[] { esquisita }));

        // Uma rodada de Americano também não vem DEPOIS de um grupo do mata-mata: os dois
        // formatos nunca convivem na mesma categoria, e nada pode apagar nada do outro.
        var americano = new Partida { Id = 3, Codigo = "AM", Fase = "Americano Rodada 1", CategoriaId = 1 };
        Assert.Empty(DesfazerDoJogo.GeradosDepois(grupo, new[] { americano }));
    }

    // 🗣️ THE LAST DANCE (14/11/2026): a Semifinal 2 da 4ª — que vem da Quartas 2 — sumiu quando
    // mexeram na Quartas 1. Desde que a fase nasce pela metade, a semi que já existe pode não ter
    // NADA a ver com o jogo reaberto. No mata-mata, o que saiu de um resultado é onde uma das
    // duplas dele aparece depois; o resto da categoria fica de pé.
    [Fact]
    public void No_mata_mata_reabrir_a_quartas_1_nao_apaga_a_semi_que_veio_da_quartas_2()
    {
        Partida J(int id, string fase, int d1, int d2, string status = "Agendada") =>
            new() { Id = id, Codigo = $"J{id}", CategoriaId = 4, Fase = fase, Dupla1Id = d1, Dupla2Id = d2, Status = status };

        var q1 = J(1, "Quartas de Final", 11, 12, "Finalizada");
        var q2 = J(2, "Quartas de Final", 21, 22, "Finalizada");
        var s2 = J(3, "Semifinal", 21, 99);            // vencedor da Q2 × quem folgou
        var daCategoria = new[] { q1, q2, s2 };

        Assert.Empty(DesfazerDoJogo.GeradosDepois(q1, daCategoria));
        Assert.Equal(new[] { s2 }, DesfazerDoJogo.GeradosDepois(q2, daCategoria));

        // E a semi da Q1, quando existe, sai — com a final que nasceu dela.
        var s1 = J(4, "Semifinal", 11, 98);
        var final = J(5, "Final", 11, 21);
        var todos = new[] { q1, q2, s2, s1, final };
        Assert.Equal(new[] { s1, final }, DesfazerDoJogo.GeradosDepois(q1, todos));

        // Com a semi da OUTRA chave já em quadra, a Q1 ainda reabre: aquele jogo não é dela.
        s2.Status = "AoVivo";
        Assert.Null(DesfazerDoJogo.MotivoParaNaoReabrir(q1, daCategoria));
    }

    [Fact]
    public void A_corrente_das_fases_vai_do_grupo_ate_a_final()
    {
        Assert.True(DesfazerDoJogo.OrdemDaFase("Grupo A") < DesfazerDoJogo.OrdemDaFase("Quartas de Final"));
        Assert.True(DesfazerDoJogo.OrdemDaFase("Quartas de Final") < DesfazerDoJogo.OrdemDaFase("Semifinal"));
        Assert.True(DesfazerDoJogo.OrdemDaFase("Semifinal") < DesfazerDoJogo.OrdemDaFase("Final"));
    }

    // ⚠️ O AMERICANO TAMBÉM TEM CORRENTE, e este arquivo não sabia (Felipe, 08/08/2026).
    // Enquanto o Americano era grupo único, tratá-lo como "fora de qualquer corrente" estava
    // certo — não havia fase seguinte. Com a divisão em grupos passou a haver: a fase de
    // grupos gera o GRUPO FINAL. Sem isto, reabrir um jogo de grupo deixava o grupo final de
    // pé, montado sobre uma classificação que tinha acabado de deixar de valer.
    [Fact]
    public void Grupo_final_do_americano_vem_DEPOIS_da_fase_de_grupos()
    {
        var deGrupo = FaseDoAmericano.RodadaDeGrupo("A", 3);
        var daFinal = FaseDoAmericano.RodadaDoGrupoFinal(1);

        Assert.True(DesfazerDoJogo.OrdemDaFase(deGrupo) < DesfazerDoJogo.OrdemDaFase(daFinal));
    }

    [Fact]
    public void Reabrir_jogo_de_grupo_apaga_o_grupo_final_que_saiu_dele()
    {
        var jogoDoGrupo = new Partida
        {
            Id = 1, Codigo = "G1", CategoriaId = 7, Status = "Finalizada",
            Fase = FaseDoAmericano.RodadaDeGrupo("A", 3),
        };
        var daFinal = new Partida
        {
            Id = 2, Codigo = "F1", CategoriaId = 7, Status = "Agendada",
            Fase = FaseDoAmericano.RodadaDoGrupoFinal(1),
        };

        var daCategoria = new[] { jogoDoGrupo, daFinal };

        Assert.Contains(daFinal, DesfazerDoJogo.GeradosDepois(jogoDoGrupo, daCategoria));
        Assert.Null(DesfazerDoJogo.MotivoParaNaoReabrir(jogoDoGrupo, daCategoria));
    }

    [Fact]
    public void Com_o_grupo_final_JA_EM_QUADRA_o_jogo_de_grupo_nao_reabre()
    {
        // A trava que já existia pro mata-mata, valendo agora pro Americano: apagar um grupo
        // final que já começou tiraria gente da quadra.
        var jogoDoGrupo = new Partida
        {
            Id = 1, Codigo = "G1", CategoriaId = 7, Status = "Finalizada",
            Fase = FaseDoAmericano.RodadaDeGrupo("A", 3),
        };
        var daFinal = new Partida
        {
            Id = 2, Codigo = "F1", CategoriaId = 7, Status = "AoVivo",
            Fase = FaseDoAmericano.RodadaDoGrupoFinal(1),
        };

        var motivo = DesfazerDoJogo.MotivoParaNaoReabrir(jogoDoGrupo, new[] { jogoDoGrupo, daFinal });

        Assert.NotNull(motivo);
        Assert.Contains("F1", motivo);
    }
}
