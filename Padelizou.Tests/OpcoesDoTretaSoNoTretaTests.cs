using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 30/11, print da gestão da 3ª Etapa EPT (torneio Oficial comum): "esse do er é no modo
// normal, por que tem essas coisas de dtn e finalíssima? essas coisas eram apenas para torneio do tipo
// que foi feito, os torneios padrões não deveriam ter sido mexidos". DTN/Finalíssima, nº de grupos e
// folga pela campanha nasceram pro Treta: só aparecem e só gravam em torneio Treta.
public class OpcoesDoTretaSoNoTretaTests
{
    [Fact]
    public void Torneio_oficial_comum_nao_e_Treta() =>
        Assert.False(TrocaDoTipoDoTorneio.EhTreta(new Torneio(), new[] { new Categoria() }));

    [Fact]
    public void Treta_pelo_DTN_numa_categoria_pela_chave_ja_montada_ou_pelo_preset()
    {
        Assert.True(TrocaDoTipoDoTorneio.EhTreta(new Torneio(), new[] { new Categoria { DuplasNoDtnPorGrupo = 1 } }));
        Assert.True(TrocaDoTipoDoTorneio.EhTreta(new Torneio(), new[] { new Categoria { PapelDaChave = ChaveDtn.Dtn } }));
        Assert.True(TrocaDoTipoDoTorneio.EhTreta(new Torneio { ForaDoRanking = true, TieBreakNaPenultima = true }, new[] { new Categoria() }));
        // Fora do ranking sozinho é torneio-festa, não Treta.
        Assert.False(TrocaDoTipoDoTorneio.EhTreta(new Torneio { ForaDoRanking = true }, new[] { new Categoria() }));
    }

    [Fact]
    public async Task Em_torneio_comum_as_tres_acoes_nao_gravam_nada()
    {
        var ctx = TestInfra.NovoContexto();
        using var _ = ctx;
        var (torneio, cat, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        ctx.ChangeTracker.Clear();
        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);

        await controller.ConfigurarDtnDaCategoria(cat.Id, 1, null);
        await TestInfra.NovoTorneiosController(ctx, org.Id).DefinirQuantidadeDeGrupos(cat.Id, 2);
        await TestInfra.NovoTorneiosController(ctx, org.Id).AberturaPelaCampanhaDaCategoria(torneio.Id, cat.Id, ligar: true);

        var salva = await ctx.Categorias.AsNoTracking().FirstAsync(c => c.Id == cat.Id);
        Assert.Equal(0, salva.DuplasNoDtnPorGrupo);
        Assert.Null(salva.QuantidadeGrupos);
        Assert.Null(salva.CruzamentoDoMataMata);
    }

    [Fact]
    public void A_gestao_so_desenha_as_opcoes_no_Treta()
    {
        var pasta = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(pasta, "Padelizou", "Views"))) pasta = Path.GetDirectoryName(pasta)!;
        var details = File.ReadAllText(Path.Combine(pasta, "Padelizou", "Views", "Torneios", "Details.cshtml"));

        Assert.Contains("bool torneioEhTreta = Padelizou.Services.TrocaDoTipoDoTorneio.EhTreta(Model, Model.Categorias)", details);
        Assert.Contains("@if (torneioEhTreta && cat.PapelDaChave == null && !cat.DeTimes && !cat.ChaveDireta)", details);
        Assert.Contains("@if (torneioEhTreta && !cat.DeTimes && !cat.ChaveDireta && cat.PapelDaChave == null", details);
        Assert.Contains("else if (torneioEhTreta && !cat.DeTimes", details);
        Assert.Contains("@if (torneioEhTreta && ViewBag.PodeAprovarChaves == true", details);
    }
}
