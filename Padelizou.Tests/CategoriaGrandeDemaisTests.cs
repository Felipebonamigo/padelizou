using Microsoft.AspNetCore.Mvc;
using Padelizou.Models;
using padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O mata-mata começa no máximo com 32 duplas. Com 49 numa categoria são 17 grupos e 34 classificados: a chave
// nascia com a primeira fase chamada "Final".
public class CategoriaGrandeDemaisTests
{
    [Theory]
    [InlineData(48, null, false, false)]
    [InlineData(49, null, false, true)]
    [InlineData(60, 8, false, false)]
    [InlineData(60, 17, false, true)]   // número que o sorteio ignora: volta a ser grupos de 3
    [InlineData(60, null, true, false)]
    public void Grupos_demais_sao_recusados(int duplas, int? grupos, bool todosContraTodos, bool recusa) =>
        Assert.Equal(recusa, ChaveamentoMataMata.ProblemaNosGrupos(duplas, grupos, todosContraTodos) != null);

    [Fact]
    public async Task O_sorteio_para_antes_de_gravar_e_diz_o_que_fazer()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, 49);
        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);

        Assert.IsType<RedirectToActionResult>(await controller.GerarChaves(torneio.Id));

        Assert.Contains("48 duplas", controller.TempData["Erro"]?.ToString());
        Assert.StartsWith(categoria.Nome, controller.TempData["Erro"]?.ToString());
        Assert.Empty(ctx.Partidas);
        Assert.Empty(ctx.Set<GrupoTorneio>());
    }
}
