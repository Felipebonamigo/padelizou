using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// A PRÉVIA POR FASE, ANTES DO SORTEIO (30/11/2026).
// 🗣️ Mila (Er Padel), no WhatsApp: *"na 4ª categoria, como tem 16 duplas vai ter oitavas — se as
// oitavas vão ser no sábado à noite ou vai cair domingo de manhã"*. O Planejamento dizia quantos
// jogos cabem por DIA; a pergunta é em que dia cai cada FASE de cada categoria.
// A prévia passa pelo MESMO encaixe do sorteio (LevasDaGrade): jogos fictícios com o tamanho real
// das categorias, e a grade de verdade decide a hora.
public class PreviaPorFaseTests
{
    private static readonly DateTime Sabado = new(2026, 12, 5, 8, 0, 0);

    private static Torneio Torneio(int quadras, params (string Nome, int Duplas, bool ChaveDireta)[] categorias)
    {
        var t = new Torneio
        {
            Id = 1, Nome = "Er", Codigo = "EPT",
            DataInicio = Sabado, DataFim = Sabado.Date.AddDays(1),
            QuantidadeQuadras = quadras,
            TempoPrevistoPartidaMinutos = 60,
            HoraInicioDoDia = new TimeSpan(8, 0, 0),
            HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0),
            HoraFimDoDia = new TimeSpan(22, 0, 0),
        };
        int id = 1, jogador = 1;
        foreach (var (nome, duplas, direta) in categorias)
        {
            var c = new Categoria { Id = id++, Nome = nome, Codigo = nome, ChaveDireta = direta, Torneio = t };
            for (int i = 0; i < duplas; i++)
                c.Duplas.Add(new Dupla { Id = id * 100 + i, Jogador1Id = jogador++, Jogador2Id = jogador++, Categoria = c });
            t.Categorias.Add(c);
        }
        return t;
    }

    private static List<string> Quadras(int n) => Enumerable.Range(1, n).Select(i => $"Quadra {i}").ToList();

    [Fact]
    public void Dezesseis_duplas_dao_14_de_grupo_e_oitavas_de_4_ate_a_final()
    {
        var previa = PreviaPorFase.Montar(Torneio(2, ("4ª", 16, false)), Quadras(2));

        Assert.Equal(
            new[] { ("Grupos", 14), ("Oitavas de Final", 4), ("Quartas de Final", 4), ("Semifinal", 2), ("Final", 1) },
            previa.Select(l => (l.Fase, l.Jogos)).ToArray());
        Assert.All(previa, l => Assert.Equal("4ª", l.Categoria));
    }

    [Fact]
    public void Cada_fase_comeca_depois_que_a_anterior_da_categoria_termina()
    {
        var previa = PreviaPorFase.Montar(Torneio(2, ("4ª", 16, false)), Quadras(2));

        Assert.All(previa, l => Assert.NotNull(l.De));
        for (int i = 1; i < previa.Count; i++)
            Assert.True(previa[i].De > previa[i - 1].Ate,
                $"{previa[i].Fase} ({previa[i].De}) começa antes de {previa[i - 1].Fase} acabar ({previa[i - 1].Ate}).");
    }

    [Fact]
    public void As_finais_sao_os_ultimos_jogos_do_torneio()
    {
        var previa = PreviaPorFase.Montar(Torneio(3, ("4ª", 16, false), ("Iniciante", 8, false)), Quadras(3));

        var ultimoGrupo = previa.Where(l => l.Fase == "Grupos").Max(l => l.Ate);
        Assert.All(previa.Where(l => l.Fase != "Grupos"), l => Assert.True(l.De >= ultimoGrupo,
            $"{l.Categoria} · {l.Fase} começa antes do fim da fase de grupos do torneio."));
        var primeiraFinal = previa.Where(l => l.Fase == "Final").Min(l => l.De);
        Assert.All(previa.Where(l => l.Fase != "Final"), l => Assert.True(l.Ate <= primeiraFinal));
    }

    [Fact]
    public void Chave_direta_entra_pelo_mata_mata_com_os_byes_fora_da_conta()
    {
        var previa = PreviaPorFase.Montar(Torneio(2, ("Mista", 6, true)), Quadras(2));

        Assert.Equal(
            new[] { ("Quartas de Final", 2), ("Semifinal", 2), ("Final", 1) },
            previa.Select(l => (l.Fase, l.Jogos)).ToArray());
    }

    [Fact]
    public void Lista_de_espera_nao_entra_na_conta()
    {
        var t = Torneio(2, ("4ª", 7, false));
        t.Categorias.First().Duplas.First().EmListaDeEspera = true;   // 6 na chave: 2 grupos de 3

        var previa = PreviaPorFase.Montar(t, Quadras(2));

        Assert.Equal(("Grupos", 6), (previa[0].Fase, previa[0].Jogos));
    }

    [Fact]
    public void A_tela_do_planejamento_mostra_a_previa_antes_do_sorteio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var raiz = dir?.FullName ?? throw new DirectoryNotFoundException();
        var view = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(raiz, "Padelizou", "Views", "Torneios", "Planejamento.cshtml")));
        var controller = File.ReadAllText(Path.Combine(raiz, "Padelizou", "Controllers", "TorneiosController.Planejamento.cs"));

        Assert.Contains("Model.PreviaPorFase", view);
        Assert.Contains("PreviaPorFase.Montar(", controller);
    }

    // 🗣️ Felipe, com o print da 3ª Etapa (27 linhas): *"coloque um botão filtro que vem minimizado,
    // que possa filtrar por categoria, por dia e por fase"*.
    [Fact]
    public void A_previa_tem_filtro_recolhido_por_categoria_dia_e_fase()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var view = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Planejamento.cshtml")));

        int i = view.IndexOf("<details class=\"pdz-filtro-previa", StringComparison.Ordinal);
        Assert.True(i >= 0, "não achei o filtro da prévia");
        Assert.DoesNotContain(" open", view.Substring(i, view.IndexOf('>', i) - i));
        foreach (var campo in new[] { "data-filtro=\"categoria\"", "data-filtro=\"dia\"", "data-filtro=\"fase\"" })
            Assert.Contains(campo, view);
        Assert.Contains("data-dias=", view);
    }
}
