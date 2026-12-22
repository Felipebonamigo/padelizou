using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 09/12/2026, print do filtro "Por categoria" do ranking: *"daqui pode tirar os DTN,
// Módulo e Finalíssima"*. Elas são da X Copa Treta, torneio RESTRITO — não dá ponto nenhum, e escolher
// uma delas no filtro mostrava a tabela vazia. A lista passa a ter só categoria que conta no ranking,
// pela MESMA régua dos pontos (EstatisticasService.CategoriaContaNoRanking).
public class FiltroDoRankingSoComCategoriaQueContaTests
{
    [Fact]
    public async Task Categoria_de_torneio_restrito_de_dtn_e_fora_do_ranking_nao_aparece_no_filtro()
    {
        using var ctx = TestInfra.NovoContexto();
        var (aberto, quarta, _) = TestInfra.MontarTorneio(ctx, 0);
        aberto.Status = "Finalizado";
        var treta = new Torneio { Nome = "X Copa Treta", Codigo = "TRETA", Status = "Finalizado", Restrito = true };
        ctx.Torneios.Add(treta);
        ctx.SaveChanges();
        ctx.Categorias.AddRange(
            new Categoria { Nome = "Módulo Preto", Codigo = "MP", TorneioId = treta.Id, DuplasNoDtnPorGrupo = 1 },
            new Categoria { Nome = "DTN Módulo Preto", Codigo = "DMP", TorneioId = treta.Id, PapelDaChave = "DTN" },
            new Categoria { Nome = "Professor e Aluno", Codigo = "PA", TorneioId = aberto.Id, ForaDoRanking = true },
            new Categoria { Nome = "DTN Avulsa", Codigo = "DA", TorneioId = aberto.Id, PapelDaChave = "DTN" });
        ctx.SaveChanges();

        var hub = await new EstatisticasService(ctx).ObterRankingHubAsync();

        Assert.Contains(quarta.Nome, hub.TodasCategorias);
        Assert.DoesNotContain("Módulo Preto", hub.TodasCategorias);
        Assert.DoesNotContain("DTN Módulo Preto", hub.TodasCategorias);
        Assert.DoesNotContain("Professor e Aluno", hub.TodasCategorias);
        Assert.DoesNotContain("DTN Avulsa", hub.TodasCategorias);
    }
}
