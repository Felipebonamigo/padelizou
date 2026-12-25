using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// A CHAVE QUE FICOU PRA TRÁS É MONTADA DEPOIS, SOZINHA.
//
// 🕳️ O INCIDENTE (ER PADEL TOUR, 12/09/2026). Duas categorias amanheceram com a fase de grupos
// TODA fechada e o mata-mata não montado — em silêncio, sem erro em lugar nenhum. A causa não
// era o chaveamento: `MontarMataMataDosGruposAsync` só roda no INSTANTE em que um jogo de grupo
// é finalizado (`EncerramentoDaPartida`), e **nada tentava de novo** se aquela chamada se
// perdesse. Bateu com os dois restarts de deploy do dia: o placar gravou, o processo morreu
// antes do robô, e a categoria ficou parada esperando um evento que não volta.
//
// ⚠️ NÃO É UM DEFEITO DE CHAVEAMENTO, É DE ENTREGA — e por isso o conserto não mexe em nenhuma
// régua: a varredura chama os MESMOS dois robôs, que já são guardados contra rodar duas vezes
// (`mataMataJaGerado` e o contador `jaCriados`). O que muda é só passar a chamá-los de novo.
//
// 🔒 SOB A MESMA TRAVA do encerramento (`UmDeCadaVezPorTorneioAsync`): a varredura e um placar
// sendo lançado na Mesa no mesmo segundo montariam a fase duas vezes, que é exatamente o buraco
// que aquela trava existe pra fechar.
public class VarreduraDaChaveTests
{
    private static async Task<(DbPadelContext Ctx, Torneio Torneio, Categoria Categoria, int OrgId)>
        TorneioComGruposFechadosAsync(int qtdDuplas = 8)
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas);
        torneio.QuantidadeQuadras = 2;
        torneio.TempoPrevistoPartidaMinutos = 30;
        ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = "Q1" });
        ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = "Q2" });
        await ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(torneio.Id);
        await TestInfra.NovoTorneiosController(ctx, org.Id).AprovarChaves(torneio.Id);

        var jogos = await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).OrderBy(p => p.Id).ToListAsync();
        for (int i = 0; i < jogos.Count; i++)
        {
            await TestInfra.FinalizarComPlacarAsync(
                ctx, TestInfra.NovoTorneiosController(ctx, org.Id), jogos[i], 9, new[] { 0, 7, 2, 5, 1, 6 }[i % 6]);
        }

        return (ctx, torneio, categoria, org.Id);
    }

    private static Task<List<Partida>> MataMataAsync(DbPadelContext ctx, int categoriaId) =>
        ctx.Partidas
            .Where(p => p.CategoriaId == categoriaId
                     && !(p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
            .OrderBy(p => p.Id)
            .ToListAsync();

    // O estado exato do ER: a chamada do robô se perdeu, então o mata-mata não existe.
    private static async Task ApagarOMataMataAsync(DbPadelContext ctx, int categoriaId)
    {
        ctx.Partidas.RemoveRange(await MataMataAsync(ctx, categoriaId));
        await ctx.SaveChangesAsync();
    }

    [Fact]
    public async Task Monta_o_mata_mata_que_a_chamada_perdida_deixou_pra_tras()
    {
        var (ctx, torneio, categoria, _) = await TorneioComGruposFechadosAsync();
        using var _ctx = ctx;

        await ApagarOMataMataAsync(ctx, categoria.Id);
        Assert.Empty(await MataMataAsync(ctx, categoria.Id));

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.NotEmpty(await MataMataAsync(ctx, categoria.Id));
    }

    // PELA METADE (25/12/2026). A abertura nasce grupo a grupo: com o processo caindo no último jogo
    // do último grupo, as quartas que já existiam ficavam, e as outras não nasciam nunca — a
    // varredura só olhava categoria sem mata-mata NENHUM.
    private static async Task<List<Partida>> PerderDuasQuartasAsync(DbPadelContext ctx, int categoriaId)
    {
        var quartas = ReservasDeHorario.PorNumeroNaFase(await MataMataAsync(ctx, categoriaId));
        Assert.Equal(4, quartas.Count);
        ctx.Partidas.RemoveRange(quartas.Skip(2));
        await ctx.SaveChangesAsync();
        return quartas;
    }

    private static IEnumerable<(int?, int, int)> Confrontos(IEnumerable<Partida> jogos) =>
        jogos.Select(p => (p.NumeroNaFase, p.Dupla1Id, p.Dupla2Id)).Order();

    [Fact]
    public async Task Completa_a_abertura_que_ficou_pela_metade()
    {
        var (ctx, torneio, categoria, _) = await TorneioComGruposFechadosAsync(12);
        using var _ctx = ctx;
        var inteira = Confrontos(await PerderDuasQuartasAsync(ctx, categoria.Id)).ToList();

        Assert.Equal(1, await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default));

        Assert.Equal(inteira, Confrontos(await MataMataAsync(ctx, categoria.Id)));
        // Em dia, não há o que dizer: o registro é de conserto, e não de cada passada.
        Assert.Equal(0, await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default));
    }

    // Quem ficou sem jogo passaria por folga, e a rodada seguinte sairia com gente demais.
    [Fact]
    public async Task Jogo_que_acaba_com_a_abertura_pela_metade_nao_da_folga_a_quem_ficou_sem_jogo()
    {
        var (ctx, torneio, categoria, orgId) = await TorneioComGruposFechadosAsync(12);
        using var _ctx = ctx;
        var inteira = await PerderDuasQuartasAsync(ctx, categoria.Id);
        var esperados = Confrontos(inteira).ToList();

        foreach (var quarta in inteira.Take(2))
            await TestInfra.FinalizarComPlacarAsync(ctx, TestInfra.NovoTorneiosController(ctx, orgId),
                (await ctx.Partidas.FindAsync(quarta.Id))!, 9, 4);

        var chave = await MataMataAsync(ctx, categoria.Id);
        Assert.Equal(esperados, Confrontos(chave.Where(p => p.Fase == inteira[0].Fase)));
        Assert.DoesNotContain(chave, p => p.Fase == "Final");
    }

    [Fact]
    public async Task Nao_monta_de_novo_o_que_ja_esta_montado()
    {
        var (ctx, torneio, categoria, _) = await TorneioComGruposFechadosAsync();
        using var _ctx = ctx;

        var antes = (await MataMataAsync(ctx, categoria.Id)).Select(p => p.Id).ToList();
        Assert.NotEmpty(antes);

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);
        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.Equal(antes, (await MataMataAsync(ctx, categoria.Id)).Select(p => p.Id).ToList());
    }

    [Fact]
    public async Task Avanca_a_fase_que_a_chamada_perdida_deixou_pra_tras()
    {
        var (ctx, torneio, categoria, orgId) = await TorneioComGruposFechadosAsync();
        using var _ctx = ctx;

        // Fecha a abertura inteira — a fase seguinte nasceria sozinha...
        var abertura = await MataMataAsync(ctx, categoria.Id);
        var faseDaAbertura = abertura[0].Fase;
        foreach (var jogo in abertura.Where(p => p.Fase == faseDaAbertura).ToList())
        {
            await TestInfra.FinalizarComPlacarAsync(
                ctx, TestInfra.NovoTorneiosController(ctx, orgId), jogo, 9, 4);
        }

        // ...e aí a chamada se perde: some com tudo que nasceu depois da abertura.
        var depois = (await MataMataAsync(ctx, categoria.Id)).Where(p => p.Fase != faseDaAbertura).ToList();
        Assert.NotEmpty(depois);
        ctx.Partidas.RemoveRange(depois);
        await ctx.SaveChangesAsync();

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.NotEmpty((await MataMataAsync(ctx, categoria.Id)).Where(p => p.Fase != faseDaAbertura));
    }

    [Fact]
    public async Task Nao_encosta_em_torneio_que_nem_sorteou()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, _) = TestInfra.MontarTorneio(ctx, qtdDuplas: 8);
        await ctx.SaveChangesAsync();

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.Empty(await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).ToListAsync());
    }
    // ⚠️ A VARREDURA NÃO PODE DEPENDER DE `Partida.TorneioId` (12/09/2026, achado no ar).
    //
    // A primeira versão consultava `p.TorneioId == torneioId`. `Partida.TorneioId` é ANULÁVEL
    // (jogo avulso não tem torneio) e `Categoria.TorneioId` é obrigatório — o próprio
    // `AprovacaoDeChaves.Publicada` já escolhe o caminho `p.Categoria.Torneio` por causa disso,
    // com o porquê escrito ao lado. Uma partida de torneio com esse campo nulo por qualquer
    // motivo sumia da varredura, e a categoria ficava travada para sempre.
    [Fact]
    public async Task Enxerga_a_partida_mesmo_sem_TorneioId_preenchido()
    {
        var (ctx, torneio, categoria, _) = await TorneioComGruposFechadosAsync();
        using var _ctx = ctx;

        await ApagarOMataMataAsync(ctx, categoria.Id);

        // O campo frouxo: a categoria continua apontando pro torneio, que é o que importa.
        foreach (var p in await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).ToListAsync())
        {
            p.TorneioId = null;
        }
        await ctx.SaveChangesAsync();

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.NotEmpty(await MataMataAsync(ctx, categoria.Id));
    }

    // ⚠️ E NÃO PODE DEPENDER DO NOME EXATO DO STATUS. A primeira versão só varria
    // `Status == "Fase de Grupos"`; qualquer outro estado de torneio em andamento (o histórico
    // "Mata-Mata", por exemplo) saía da varredura em silêncio — e "em silêncio" é o defeito
    // que esta classe inteira existe pra matar. O que se exclui é o que PRECISA ser excluído:
    // chave não publicada, torneio finalizado e torneio cancelado.
    [Fact]
    public async Task Varre_torneio_em_andamento_que_nao_se_chama_Fase_de_Grupos()
    {
        var (ctx, torneio, categoria, _) = await TorneioComGruposFechadosAsync();
        using var _ctx = ctx;

        await ApagarOMataMataAsync(ctx, categoria.Id);

        torneio.Status = "Mata-Mata";   // o status histórico que ainda existe em produção
        await ctx.SaveChangesAsync();

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.NotEmpty(await MataMataAsync(ctx, categoria.Id));
    }

    [Fact]
    public async Task Nao_varre_torneio_com_a_chave_ainda_esperando_aprovacao()
    {
        var (ctx, torneio, categoria, _) = await TorneioComGruposFechadosAsync();
        using var _ctx = ctx;

        await ApagarOMataMataAsync(ctx, categoria.Id);

        torneio.Status = AprovacaoDeChaves.Pendente;
        await ctx.SaveChangesAsync();

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        // Chave que ninguém publicou não tem mata-mata pra montar.
        Assert.Empty(await MataMataAsync(ctx, categoria.Id));
    }
}
