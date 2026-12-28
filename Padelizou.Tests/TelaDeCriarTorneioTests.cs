using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 28/12/2026: *"Sim, pode fazer a tela como na maquete"*. A tela de criar torneio tinha
// 110 campos e 14 telas de celular. O que metade ou mais dos torneios de produção mexe fica à vista;
// o resto vai pra gavetas fechadas, que dizem o valor de agora.
//
// Gaveta fechada ESCONDE o que está errado dentro dela. Por isso o formulário copiado ou recusado
// precisa voltar com o que a pessoa escolheu, e não com o valor escrito no HTML.
public class TelaDeCriarTorneioTests
{
    private static readonly string Tela = TestInfra.SemComentarios(CssDoSite.View("Torneios", "Create.cshtml"));

    private static string Formulario()
    {
        var inicio = Tela.IndexOf("id=\"pdzFormCriacao\"", StringComparison.Ordinal);
        return Tela[inicio..Tela.IndexOf("</form>", inicio, StringComparison.Ordinal)];
    }

    private static string Campo(string nome) => $@"(asp-for|name)=""{nome}""";

    [Theory]
    [InlineData("Formato")]
    [InlineData("Nome")]
    [InlineData("capa")]
    [InlineData("ClubeId")]
    [InlineData("DataInicio")]
    [InlineData("DataFim")]
    [InlineData("QuantidadeQuadras")]
    [InlineData("SemHorarioPrevisto")]
    [InlineData("categoriasSelecionadas")]
    [InlineData("PermiteMultiplasCategorias")]
    [InlineData("PrecoInscricao")]
    [InlineData("FormaPagamento")]
    [InlineData("PagamentoObrigatorioNaInscricao")]
    [InlineData("PrevisaoEncerramentoInscricoes")]
    [InlineData("PermiteImpedimentos")]
    public void O_que_quase_todo_torneio_mexe_fica_a_vista(string campo)
    {
        var f = Formulario();
        var gavetas = f.IndexOf("pdz-gaveta", StringComparison.Ordinal);
        var onde = Regex.Match(f, Campo(campo));

        Assert.True(gavetas > 0, "não achei as gavetas");
        Assert.True(onde.Success && onde.Index < gavetas, $"{campo} precisa ficar antes das gavetas");
    }

    [Theory]
    [InlineData("pdzGavetaFormato", "treta", "FormatoUnico", "ContagemDeGames", "GamesFaseGrupos", "SetsSoDaFinal")]
    [InlineData("pdzGavetaAcesso", "LimiteDuplasTotal", "abrirInscricoes", "Restrito", "TimeExclusivoId", "Oculto", "ValidarPeloRankingRs")]
    [InlineData("pdzGavetaAvisos", "RecadoAosInscritos", "LinkGrupoWhatsApp")]
    [InlineData("pdzGavetaDia", "UsaCheckIn", "UsaVotacaoDeMvp", "PalpitometroEm", "QuemMarcaPlacar", "querRegistroDeResultados")]
    [InlineData("pdzGavetaQuadras", "MinutosParaTrocarDeClube")]
    [InlineData("cardCategoriaTimes", "categoriaDeTimes", "quantidadeTimes")]
    public void O_resto_mora_na_sua_gaveta_e_ela_diz_o_valor_de_agora(string gaveta, params string[] campos)
    {
        var f = Formulario();
        var inicio = f.IndexOf($"id=\"{gaveta}\"", StringComparison.Ordinal);
        Assert.True(inicio > 0, $"não achei a gaveta {gaveta}");
        var proxima = f.IndexOf("pdz-gaveta", inicio + 1, StringComparison.Ordinal);
        var dentro = f[inicio..(proxima > 0 ? proxima : f.Length)];

        Assert.Contains($"CabecaDaGaveta(\"{gaveta}\"", dentro);
        Assert.Contains($"{gaveta}:", Tela);   // a frase dela, no script
        foreach (var campo in campos) Assert.Matches(Campo(campo), dentro);
    }

    // O `value="9"` do HTML ganhava do modelo: copiar um torneio até 6 games criava um até 9.
    [Fact]
    public void Nenhum_campo_do_modelo_tem_valor_escrito_no_html()
    {
        var f = Formulario();
        foreach (Match campo in Regex.Matches(f, @"<input\b[^>]*asp-for=""(Sets|Games)\w+""[^>]*>"))
            Assert.DoesNotMatch(@"value=""\d", campo.Value);

        Assert.DoesNotMatch(@"<input\b[^>]*asp-for=""FormatoUnico""[^>]*\schecked(?!=)", f);
        Assert.DoesNotMatch(@"<input\b[^>]*name=""SemHorarioPrevisto""[^>]*\schecked(?!=)", f);
    }

    // `d-block` é !important e vencia o `display: none`: as dicas dos três formatos saíam juntas.
    [Fact]
    public void So_a_dica_do_formato_escolhido_aparece() =>
        Assert.DoesNotMatch(@"d-block[^>]*id=""dica|id=""dica[^>]*d-block", Tela);

    [Theory]
    [InlineData("Categoria Open Masculino", "Masculina", "Open")]
    [InlineData("4ª Categoria Feminina", "Feminina", "4ª")]
    [InlineData("Categoria Iniciantes Masculina", "Masculina", "Iniciantes")]
    [InlineData("Categoria Masculina B", "Masculina", "B")]
    [InlineData("Categoria Mista A", "Mista", "A")]
    [InlineData("Categoria Casais", "Casal", "Casais")]
    public void O_botao_da_categoria_nao_repete_o_titulo_do_grupo(string nome, string tipo, string esperado) =>
        Assert.Equal(esperado, CategoriaNaTela.NoGrupo(nome, tipo));

    [Fact]
    public async Task Torneio_novo_nasce_por_ordem_e_ate_nove_games()
    {
        using var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.Add(Organizador());
        await ctx.SaveChangesAsync();

        var view = Assert.IsType<ViewResult>(await TestInfra.NovoTorneiosController(ctx, 1).Create(copiarDe: null));
        var novo = Assert.IsType<Torneio>(view.Model);

        Assert.True(novo.SemHorarioPrevisto);
        Assert.True(novo.FormatoUnico);
        Assert.Equal((1, 9), (novo.SetsFaseGrupos, novo.GamesFaseGrupos));
        Assert.Equal((1, 9), (novo.SetsFaseMataMata, novo.GamesFaseMataMata));
        Assert.Equal((3, 6), (novo.SetsFaseFinal, novo.GamesFaseFinal));
    }

    [Fact]
    public async Task Recusa_devolve_a_tela_como_a_pessoa_deixou()
    {
        using var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.Add(Organizador());
        await ctx.SaveChangesAsync();

        var view = Assert.IsType<ViewResult>(await TestInfra.NovoTorneiosController(ctx, 1).Create(
            new Torneio { Nome = new string('x', 200), Formato = "Padrao", FormaPagamento = "Externo", DataInicio = DateTime.Today.AddDays(20) },
            [7], null, ["Central"], null, new Dictionary<int, int?> { [7] = 12, [8] = null },
            categoriaDeTimes: true, nomeCategoriaTimes: "Clubes", quantidadeTimes: 6, treta: true, finalSeparada: true,
            quadrasPreferidas: ["7:0"], clubesDoTorneio: [5], clubesCategorias: ["7:5"], querRegistroDeResultados: true, observacoesRegistro: "Longe"));

        Assert.NotNull(view.ViewData["Erro"]);
        Assert.Equal(true, view.ViewData["PodeCriarOficial"]);   // sem isto, o Oficial voltava travado
        Assert.Equal(12, Assert.Contains(7, Assert.IsType<Dictionary<int, int>>(view.ViewData["LimitesCopiados"])));
        Assert.Equal(["Central"], Assert.IsType<List<string>>(view.ViewData["NomesDeQuadraCopiados"]));
        Assert.Equal(6, Assert.IsType<Padelizou.ViewModels.CategoriaDeTimesCopiadaVM>(view.ViewData["CategoriaDeTimesCopiada"]).Quantidade);
        Assert.Equal(true, view.ViewData["Treta"]);
        Assert.Equal(true, view.ViewData["FinalSeparada"]);
        Assert.Equal(["7:0"], Assert.IsType<string[]>(view.ViewData["QuadrasPreferidas"]));
        Assert.Equal(5, Assert.IsType<Dictionary<int, int>>(view.ViewData["SedesDeCategoriaCopiadas"])[7]);
        Assert.Equal("Longe", view.ViewData["ObservacoesRegistro"]);
        Assert.Equal(true, view.ViewData["QuerRegistro"]);
    }

    private static Jogador Organizador() => new()
    { Id = 1, Nome = "Organiza", Email = "o@teste.com", Cpf = "00000000001", IsOrganizadorTorneio = true };
}
