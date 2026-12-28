using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 25/12/2026 — na MESMA tela, o topo avisava "Ainda não está na lista de torneios: falta a
// aprovação do Padelizou" e o cartão Divulgação respondia "Este torneio está visível: aparece na
// lista de torneios, na página inicial e no Google". O cartão só olhava o `Oculto`.
//
// A régua de quem aparece é PermissaoDeOrganizador.ApareceNaDescoberta: aprovado, não oculto e
// não fechado (restrito ou de time).
public class DivulgacaoDizSeJaEstaNaListaTests
{
    private static Torneio Novo(bool aprovado = true, bool oculto = false, bool restrito = false, int? time = null) => new()
    {
        Nome = "Copa", AprovadoEm = aprovado ? new DateTime(2026, 12, 1) : null, Oculto = oculto, Restrito = restrito, TimeExclusivoId = time,
    };

    [Fact]
    public void Aprovado_e_aberto_aparece_na_lista() =>
        Assert.Contains("aparece na lista de torneios", VisibilidadeDoTorneio.Divulgacao(Novo()));

    [Fact]
    public void Esperando_aprovacao_nao_promete_a_lista()
    {
        var texto = VisibilidadeDoTorneio.Divulgacao(Novo(aprovado: false));

        Assert.DoesNotContain("aparece na lista de torneios", texto);
        Assert.Contains("aprovação do Padelizou", texto);
        Assert.Contains("link", texto); // o que já funciona
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, 7)]
    public void Torneio_fechado_nao_promete_a_lista(bool restrito, int? time)
    {
        var texto = VisibilidadeDoTorneio.Divulgacao(Novo(restrito: restrito, time: time));

        Assert.DoesNotContain("aparece na lista de torneios", texto);
        Assert.Contains("link", texto);
    }

    [Fact]
    public void Oculto_continua_dizendo_que_esta_oculto() =>
        Assert.Equal(VisibilidadeDoTorneio.AvisoDeOculto, VisibilidadeDoTorneio.Divulgacao(Novo(oculto: true, aprovado: false)));

    [Fact]
    public void A_tela_usa_esta_regua()
    {
        var view = CssDoSite.View("Torneios", "Details.cshtml");
        Assert.Contains("VisibilidadeDoTorneio.Divulgacao(Model)", view);
        Assert.DoesNotContain("Este torneio está <strong>visível</strong>", view);
    }
}
