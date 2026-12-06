using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 06/12/2026, 3ª Etapa EPT: a Quartas 3 da 5ª masculina foi posta à mão no Radar 1 (outro
// clube) pelo Controle da Partida — *"esse jogo é fora do Er, é lá no Radar mesmo"* —, e no banco ficou
// "Radar 1" com o clube do Er. A tela trocava o NOME da quadra e deixava o clube de antes; a troca de
// horários e o inserir horário já levavam o clube junto. Clube errado deixa a folga pra trocar de
// clube (e o "onde é o jogo") olhando o lugar errado.
public class TrocarQuadraLevaOClubeTests
{
    [Fact]
    public async Task Trocar_a_quadra_pelo_controle_da_partida_leva_o_clube_da_quadra()
    {
        using var ctx = TestInfra.NovoContexto();
        var (t, c, org) = TestInfra.MontarTorneio(ctx, 2);
        var er = new Clube { Nome = "Er Padel" };
        var radar = new Clube { Nome = "Radar" };
        ctx.Clubes.AddRange(er, radar);
        await ctx.SaveChangesAsync();
        t.ClubeId = er.Id;
        ctx.Quadras.AddRange(
            new Quadra { TorneioId = t.Id, Nome = "Arena Nclass", ClubeId = er.Id },
            new Quadra { TorneioId = t.Id, Nome = "Radar 1", ClubeId = radar.Id });
        var d = await ctx.Duplas.Where(x => x.CategoriaId == c.Id).OrderBy(x => x.Id).ToListAsync();
        var jogo = TestInfra.NovoJogo(ctx, c, d[0], d[1]);
        jogo.NomeQuadra = "Arena Nclass";
        jogo.ClubeId = er.Id;
        await ctx.SaveChangesAsync();

        await TestInfra.NovoPartidasController(ctx, org.Id)
            .ControlePlacar(jogo.Id, "Agendada", 0, 0, "Radar 1", null);

        var salvo = await ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == jogo.Id);
        Assert.Equal("Radar 1", salvo.NomeQuadra);
        Assert.Equal(radar.Id, salvo.ClubeId);
    }
}
