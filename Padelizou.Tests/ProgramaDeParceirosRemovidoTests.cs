using System.Reflection;
using Padelizou.Models;
using Padelizou.Services;
using padelizou.Controllers;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 22/12/2026: "não existe mais isso de parceiro, pode remover também". O programa de
// parceiro COMERCIAL (quem trazia cliente ganhava % da comissão) saiu inteiro: indicações,
// extrato de comissão, repasses e a permissão própria. Em produção as três coisas estavam
// zeradas (infra/sql/leitura/programa-de-parceiros-tem-dado.sql).
//
// ⚠️ NÃO confundir com o "procurar parceiro de jogo" (AvisoParceiro/CandidaturaParceiro) nem com
// o parceiro do Ranking (IsParceiroRanking) — esses continuam, e o último teste prende isso.
//
// Os nomes vão em texto, não em typeof(), de propósito: o teste precisa compilar sem as classes.
public class ProgramaDeParceirosRemovidoTests
{
    [Theory]
    [InlineData("LeadComercial")]
    [InlineData("RepasseAoParceiro")]
    public void A_tabela_do_programa_nao_existe_mais(string entidade)
    {
        using var ctx = TestInfra.NovoContexto();
        Assert.DoesNotContain(ctx.Model.GetEntityTypes(), e => e.ClrType.Name == entidade);
    }

    [Fact]
    public void Jogador_nao_tem_mais_a_flag_de_parceiro_comercial()
    {
        Assert.Null(typeof(Jogador).GetProperty("IsParceiroComercial"));
    }

    [Theory]
    [InlineData("Leads")]
    [InlineData("Comissoes")]
    [InlineData("RegistrarRepasse")]
    [InlineData("AdicionarParceiroComercial")]
    public void A_tela_e_a_acao_sairam_do_painel(string acao)
    {
        Assert.Null(typeof(AdminController).GetMethod(acao, BindingFlags.Public | BindingFlags.Instance));
        Assert.DoesNotContain(PainelAdminAgrupado.Grupos.SelectMany(g => g.Abas), a => a.Action == acao);
    }

    [Fact]
    public void Procurar_parceiro_de_jogo_e_parceiro_do_ranking_continuam()
    {
        using var ctx = TestInfra.NovoContexto();
        var nomes = ctx.Model.GetEntityTypes().Select(e => e.ClrType.Name).ToList();
        Assert.Contains("AvisoParceiro", nomes);
        Assert.Contains("CandidaturaParceiro", nomes);
        Assert.NotNull(typeof(Jogador).GetProperty("IsParceiroRanking"));
    }
}
