using Microsoft.AspNetCore.Mvc;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// A lista de jogos se atualiza sozinha, e cada volta baixava a página do torneio INTEIRA (mais de 1 MB).
// Medido em 25/12/2026: o servidor entrega 66 listas por segundo, contra 20 páginas inteiras.
public class AtualizacaoLeveDosJogosTests
{
    [Theory]
    [InlineData("Details")]
    [InlineData("Jogos")]
    public async Task A_atualizacao_recebe_so_a_lista_da_tela_que_pediu(string tela)
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, 4, status: "Fase de Grupos");

        var resposta = Assert.IsType<PartialViewResult>(await TestInfra.NovoTorneiosController(ctx, org.Id)
            .Jogos(torneio.Id, null, null, parcial: tela));

        Assert.Equal("_JogosDoTorneio", resposta.ViewName);
        Assert.Equal((tela, torneio.Id), resposta.Model);
    }

    [Fact]
    public async Task Nome_de_tela_inventado_recebe_a_pagina_normal()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, 4, status: "Fase de Grupos");

        Assert.IsType<ViewResult>(await TestInfra.NovoTorneiosController(ctx, org.Id)
            .Jogos(torneio.Id, null, null, parcial: "Outra"));
    }

    // O desvio pra página inteira, a cada volta, seria o peso de volta — e ainda deixaria um erro na tela.
    [Fact]
    public async Task Chave_em_aprovacao_nao_manda_a_atualizacao_pra_pagina_inteira()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, _) = TestInfra.MontarTorneio(ctx, 4, status: AprovacaoDeChaves.Pendente);
        var controller = TestInfra.NovoTorneiosController(ctx, 9999);

        Assert.IsType<NoContentResult>(await controller.Jogos(torneio.Id, null, null, parcial: "Details"));
        Assert.Null(controller.TempData["Erro"]);
    }

    [Fact]
    public void A_lista_diz_ao_script_onde_buscar_so_ela() =>
        Assert.Matches("id=\"jogosTabsContent\"\\s+data-atualiza=\"@Url\\.Action\\(\"Jogos\"",
            CssDoSite.View("Torneios", "_JogosDoTorneio.cshtml"));
}
