using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// As consultas novas da turma semanal viram SQL? O InMemory do resto da suíte não traduz nada — ver
// o cabeçalho de TraducaoDeConsultasDoPerfilTests.
public class TraducaoDasConsultasDaTurmaTests
{
    [Fact]
    public void As_linhas_do_card_e_as_series_que_ja_estao_no_Google_viram_SQL()
    {
        using var ctx = new DbPadelContext(new DbContextOptionsBuilder<DbPadelContext>()
            .UseNpgsql("Host=127.0.0.1;Port=59999;Database=nao_existe;Username=x;Password=x").Options);

        var aula = new Aula { ProfessorId = 1, TurmaId = Guid.NewGuid(), DataHora = new DateTime(2026, 12, 27, 9, 0, 0), Status = PoliticaAula.Confirmada };
        Assert.Contains("\"TurmaId\"", ctx.Aulas.DoMesmoCard(aula).Include(a => a.LocalAula).ToQueryString());

        aula.TurmaId = null;
        Assert.DoesNotContain("\"TurmaId\" =", ctx.Aulas.DoMesmoCard(aula).ToQueryString());

        Assert.Contains("EXISTS", SincronizacaoComOGoogle.SeriesQueJaEstaoLa(ctx, aula.DataHora).ToQueryString());
    }
}
