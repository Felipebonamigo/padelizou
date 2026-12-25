using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using padelizou.Models;
using Padelizou.Models;
using Xunit;

namespace Padelizou.Tests;

// CADA PROFESSOR TEM A PRÓPRIA REGRA DE CANCELAMENTO, E DUAS TELAS AFIRMAVAM OUTRA.
//
// O aluno lia "menos de 24h é cobrado normalmente" de todo professor, inclusive do que não cobra
// falta nenhuma (que é o padrão da conta). E o professor, ao cancelar, lia que o aluno "deve ser
// cobrado normalmente": quem cancela é ele, e o sistema nunca cobra nesse caso (PoliticaAula).
public class PoliticaDeCancelamentoNaTelaTests
{
    [Fact]
    public async Task A_busca_de_aula_leva_a_regra_do_professor()
    {
        using var ctx = TestInfra.NovoContexto();
        var cidade = new Cidade { Nome = "Gravataí", Estado = "RS" };
        var professor = new Jogador
        {
            Nome = "Jonatas", Login = "jonatas", Cpf = "99900000001", IsProfessor = true,
            HorasMinimasCancelamento = 0,
        };
        ctx.AddRange(cidade, professor);
        await ctx.SaveChangesAsync();
        ctx.ProfessorCidades.Add(new ProfessorCidade { ProfessorId = professor.Id, CidadeId = cidade.Id });
        var local = new LocalAula { ProfessorId = professor.Id, Nome = "Batata Padel", PrecoPadrao = 110, Ativo = true };
        ctx.LocaisAula.Add(local);
        await ctx.SaveChangesAsync();
        for (int dia = 0; dia < 7; dia++)
            ctx.HorariosDisponiveis.Add(new HorarioDisponivel
            {
                ProfessorId = professor.Id, LocalAulaId = local.Id, DiaSemana = dia, HoraInicio = new TimeSpan(9, 0, 0), HoraFim = new TimeSpan(12, 0, 0), Ativo = true,
            });
        await ctx.SaveChangesAsync();

        var json = Assert.IsType<JsonResult>(await TestInfra.NovoAulasController(ctx, professor.Id).ObterOfertas(cidade.Id));

        using var dados = JsonDocument.Parse(JsonSerializer.Serialize(json.Value));
        Assert.Equal("Você pode desmarcar a qualquer momento, sem cobrança.",
            dados.RootElement.GetProperty("professores")[0].GetProperty("politica").GetString());
    }

    [Fact]
    public void Nenhuma_tela_de_aula_promete_cobranca_que_nao_existe()
    {
        Assert.DoesNotContain("são cobrados normalmente", CssDoSite.View("Aulas", "Solicitar.cshtml"));
        Assert.Contains("politica-cancelamento", CssDoSite.View("Aulas", "Solicitar.cshtml"));
        Assert.DoesNotContain("deve ser cobrado normalmente", CssDoSite.View("Aulas", "MinhaAgenda.cshtml"));
    }
}
