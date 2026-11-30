using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O MATA-MATA PREVISTO NO HORÁRIO EM QUE UMA DUPLA QUE PODE CHEGAR NELE NÃO PODE JOGAR (30/11/2026).
// 🗣️ Felipe: *"a parte de impedimentos [...] tem q cuidar também para os possíveis mata-mata"* —
// *"nesse primeiro momento não pode ter horário livre na quadra, apenas avise naquele botão de
// conferir a grade"*. A grade NÃO muda; o Conferir a grade avisa.
public class ImpedimentoNaPreviaTests
{
    private static readonly DateTime Sabado20h = new(2026, 12, 5, 20, 0, 0);

    private static EliminatoriasNoMesmoHorario.Jogo Previsto(string rotulo, DateTime quando, bool real = false) =>
        new("4ª", rotulo, quando, TimeSpan.FromMinutes(60), real);

    private static ImpedimentoNaPrevia.Dupla Dupla(params EliminatoriasNoMesmoHorario.Jogo[] jogos) =>
        new("Camila Lopes / Isabella Rigon", "Não joga sábado à noite",
            new[] { (Sabado20h.AddHours(-2), Sabado20h.AddHours(4)) }, jogos);

    [Fact]
    public void Avisa_o_jogo_previsto_dentro_do_impedimento_de_quem_pode_chegar_nele()
    {
        var avisos = ImpedimentoNaPrevia.Possiveis(new[] { Dupla(Previsto("Quartas de Final 1", Sabado20h)) });

        var aviso = Assert.Single(avisos);
        Assert.Contains("Camila Lopes / Isabella Rigon", aviso);
        Assert.Contains("Quartas de Final 1 da 4ª", aviso);
        Assert.Contains("05/12 20:00", aviso);
        Assert.Contains("Não joga sábado à noite", aviso);
    }

    [Fact]
    public void Jogo_previsto_fora_do_impedimento_nao_avisa()
    {
        Assert.Empty(ImpedimentoNaPrevia.Possiveis(new[] { Dupla(Previsto("Semifinal 1", Sabado20h.AddDays(1).AddHours(-10))) }));
    }

    [Fact]
    public void Jogo_real_nao_entra_porque_o_conferir_ja_aponta_como_impedimento()
    {
        Assert.Empty(ImpedimentoNaPrevia.Possiveis(new[] { Dupla(Previsto("Quartas de Final 1", Sabado20h, real: true)) }));
    }

    [Fact]
    public void O_conferir_a_grade_mostra_o_aviso()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var raiz = dir?.FullName ?? throw new DirectoryNotFoundException();
        var view = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(raiz, "Padelizou", "Views", "Torneios", "ConferirGrade.cshtml")));
        var controller = File.ReadAllText(Path.Combine(raiz, "Padelizou", "Controllers", "TorneiosController.Chaves.cs"));

        Assert.Contains("_ImpedimentoNaPrevia", view);
        Assert.Contains("ViewBag.ImpedimentoNaPrevia = ", controller);
    }
}
