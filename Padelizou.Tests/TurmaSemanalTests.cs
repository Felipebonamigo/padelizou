using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using padelizou.Controllers;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// A TURMA QUE REPETE TODA SEMANA: O CARD DE HOJE MEXE SÓ NA AULA DE HOJE.
//
// 🐛 25/12/2026. O `TurmaId` é o MESMO em todas as semanas (Models/Aula.TurmaId, "ESTÁVEL"), e as
// ações do card filtravam só por ele. Numa turma toda terça, "Concluir" a de hoje marcava as doze
// semanas como dadas, com presença e com dinheiro recebido; "Cancelar" cancelava todas; "Apagar"
// levava embora até as que já tinham acontecido e já estavam pagas; e "Editar" o horário de uma
// semana jogava a série inteira pro mesmo dia e hora. Os testes que existiam só tinham turma de
// uma data (AcoesEmGrupoNaTurmaTests), e lá está tudo certo.
public class TurmaSemanalTests
{
    private static readonly DateTime Hoje = DateTime.Today.AddDays(1).AddHours(9);

    // Três alunos, três semanas: a passada (dada e paga), a desta semana e a próxima.
    private static (DbPadelContext Ctx, Jogador Professor, LocalAula Local) Montar()
    {
        var ctx = TestInfra.NovoContexto();
        var professor = new Jogador { Nome = "Jonatas", Login = "jonatas", Cpf = "99900000001", IsProfessor = true };
        ctx.Jogadores.Add(professor);
        ctx.SaveChanges();
        var local = new LocalAula { ProfessorId = professor.Id, Nome = "Batata Padel", PrecoPadrao = 180, Ativo = true };
        ctx.LocaisAula.Add(local);
        ctx.SaveChanges();

        var turma = Guid.NewGuid();
        foreach (var nome in new[] { "Medina", "Coello", "Lima" })
        {
            var serie = Guid.NewGuid();
            foreach (var semana in new[] { -1, 0, 1 })
                ctx.Aulas.Add(new Aula
                {
                    ProfessorId = professor.Id, LocalAulaId = local.Id, DataHora = Hoje.AddDays(7 * semana),
                    DuracaoMinutos = 60, Preco = 60, QuantidadeAlunos = 3, NomeAlunoAvulso = nome,
                    TurmaId = turma, RecorrenciaId = serie, RecorrenciaSemFim = true,
                    GoogleEventId = $"evt{semana}",
                    Status = semana < 0 ? PoliticaAula.Realizada : PoliticaAula.Confirmada,
                    PagaEm = semana < 0 ? Hoje.AddDays(-6) : null,
                });
        }
        ctx.SaveChanges();
        return (ctx, professor, local);
    }

    private static Task<List<Aula>> DaSemana(DbPadelContext ctx, int semana) =>
        ctx.Aulas.Where(a => a.DataHora == Hoje.AddDays(7 * semana)).OrderBy(a => a.Id).ToListAsync();

    private static async Task<int> UmaDeHoje(DbPadelContext ctx) => (await DaSemana(ctx, 0))[0].Id;

    [Fact]
    public async Task Concluir_e_receber_a_de_hoje_nao_encosta_na_semana_que_vem()
    {
        var (ctx, professor, _) = Montar();
        using var _ctx = ctx;

        await TestInfra.NovoAulasController(ctx, professor.Id)
            .AtualizarStatus(await UmaDeHoje(ctx), PoliticaAula.Realizada, recebido: true);

        Assert.All(await DaSemana(ctx, 0), a => { Assert.Equal(PoliticaAula.Realizada, a.Status); Assert.NotNull(a.PagaEm); });
        Assert.All(await DaSemana(ctx, 1), a => { Assert.Equal(PoliticaAula.Confirmada, a.Status); Assert.Null(a.PagaEm); });
    }

    [Fact]
    public async Task Cancelar_a_de_hoje_nao_cancela_a_semana_que_vem()
    {
        var (ctx, professor, _) = Montar();
        using var _ctx = ctx;

        await TestInfra.NovoAulasController(ctx, professor.Id).AtualizarStatus(await UmaDeHoje(ctx), PoliticaAula.Cancelada);

        Assert.All(await DaSemana(ctx, 0), a => Assert.Equal(PoliticaAula.Cancelada, a.Status));
        Assert.All(await DaSemana(ctx, 1), a => Assert.Equal(PoliticaAula.Confirmada, a.Status));
    }

    [Fact]
    public async Task Apagar_a_de_hoje_deixa_as_ja_dadas_e_as_proximas()
    {
        var (ctx, professor, _) = Montar();
        using var _ctx = ctx;
        var google = Substitute.For<IGoogleCalendarService>();

        await TestInfra.NovoAulasController(ctx, professor.Id, google).ExcluirAula(await UmaDeHoje(ctx));

        Assert.Empty(await DaSemana(ctx, 0));
        Assert.Equal(3, (await DaSemana(ctx, -1)).Count);
        Assert.Equal(3, (await DaSemana(ctx, 1)).Count);
        await google.Received(1).RemoverEventoAsync(professor.Id, "evt0");
    }

    [Fact]
    public async Task Mudar_o_horario_de_hoje_nao_arrasta_a_serie()
    {
        var (ctx, professor, local) = Montar();
        using var _ctx = ctx;
        var novo = Hoje.AddHours(3);
        var ids = (await DaSemana(ctx, 0)).Select(a => a.Id).ToList();

        await TestInfra.NovoAulasController(ctx, professor.Id).Editar(ids[0], local.Id,
            DataEHoraDoFormulario.ParaCampoDeData(novo), DataEHoraDoFormulario.ParaCampoDeHora(novo), preco: 240);

        // Só as três linhas de hoje mudaram, e o total digitado é o da sessão: 240 em três.
        var deHoje = await ctx.Aulas.Where(a => ids.Contains(a.Id)).ToListAsync();
        Assert.All(deHoje, a => { Assert.Equal(novo, a.DataHora); Assert.Equal(80, a.Preco); });
        foreach (var semana in new[] { -1, 1 })
        {
            var outras = await DaSemana(ctx, semana);
            Assert.Equal(3, outras.Count);
            Assert.All(outras, a => Assert.Equal(60, a.Preco));
        }
    }

    [Fact]
    public async Task A_tela_de_editar_mostra_o_total_da_aula_e_nao_da_serie()
    {
        var (ctx, professor, _) = Montar();
        using var _ctx = ctx;

        var view = Assert.IsType<ViewResult>(
            await TestInfra.NovoAulasController(ctx, professor.Id).Editar(await UmaDeHoje(ctx)));

        Assert.Equal(180, Assert.IsType<Aula>(view.Model).Preco);
    }

    [Fact]
    public async Task Levar_a_de_hoje_pro_horario_da_semana_que_vem_e_conflito()
    {
        var (ctx, professor, local) = Montar();
        using var _ctx = ctx;
        var controller = TestInfra.NovoAulasController(ctx, professor.Id);
        var semanaQueVem = Hoje.AddDays(7);

        await controller.Editar(await UmaDeHoje(ctx), local.Id, DataEHoraDoFormulario.ParaCampoDeData(semanaQueVem),
            DataEHoraDoFormulario.ParaCampoDeHora(semanaQueVem), preco: 180);

        Assert.NotNull(controller.TempData["Erro"]);
        Assert.Equal(3, (await DaSemana(ctx, 0)).Count);
    }

    [Fact]
    public async Task Desfazer_a_baixa_de_uma_semana_nao_apaga_a_das_outras()
    {
        var (ctx, professor, _) = Montar();
        using var _ctx = ctx;
        foreach (var a in await DaSemana(ctx, 0)) { a.Status = PoliticaAula.Realizada; a.PagaEm = Hoje; }
        await ctx.SaveChangesAsync();

        await TestInfra.NovoAulasController(ctx, professor.Id).MarcarRecebida(await UmaDeHoje(ctx), recebida: false);

        Assert.All(await DaSemana(ctx, 0), a => Assert.Null(a.PagaEm));
        Assert.All(await DaSemana(ctx, -1), a => Assert.NotNull(a.PagaEm));
    }

    [Fact]
    public async Task A_agenda_do_mes_mostra_uma_aula_por_semana()
    {
        var (ctx, _, _) = Montar();
        using var _ctx = ctx;

        var cards = AgendaDeTurma.Colapsar(await ctx.Aulas.ToListAsync());

        Assert.Equal(new[] { Hoje.AddDays(-7), Hoje, Hoje.AddDays(7) }, cards.Select(c => c.DataHora));
        Assert.All(cards, c => { Assert.Equal(180, c.Preco); Assert.Equal("Medina, Coello e Lima", c.NomeCompletoAluno); });
    }

    // ── A Google Agenda ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Sincronizar_a_turma_manda_um_evento_por_aula_com_os_tres_nomes()
    {
        var (ctx, professor, _) = Montar();
        using var _ctx = ctx;
        foreach (var a in ctx.Aulas) a.GoogleEventId = null;
        await ctx.SaveChangesAsync();
        var google = Substitute.For<IGoogleCalendarService>();
        google.EstaConectadoAsync(professor.Id).Returns(true);
        var titulos = new List<string?>();
        google.CriarEventoAsync(Arg.Do<Aula>(a => titulos.Add(a.NomeAlunoAvulso))).Returns(_ => "novo" + titulos.Count);

        await TestInfra.NovoAulasController(ctx, professor.Id, google).SincronizarGoogle();

        Assert.Equal(new[] { "Medina, Coello e Lima", "Medina, Coello e Lima" }, titulos);
        Assert.Single((await DaSemana(ctx, 0)).Select(a => a.GoogleEventId).Distinct());
        Assert.NotEqual((await DaSemana(ctx, 0))[0].GoogleEventId, (await DaSemana(ctx, 1))[0].GoogleEventId);
    }

    // A semana nova que o renovador cria nascia fora do Google, e o professor tinha que voltar
    // toda semana no botão "Sincronizar". Série que nunca esteve lá continua fora: mandar por
    // conta própria seria convidar aluno pra evento que o professor não pediu.
    [Fact]
    public async Task A_semana_nova_vai_pro_Google_so_se_a_serie_ja_estava_la()
    {
        var (ctx, professor, local) = Montar();
        using var _ctx = ctx;
        foreach (var a in await DaSemana(ctx, 1)) a.GoogleEventId = null;
        ctx.Aulas.Add(new Aula
        {
            ProfessorId = professor.Id, LocalAulaId = local.Id, DataHora = Hoje.AddDays(2), Preco = 100,
            NomeAlunoAvulso = "Fora do Google", RecorrenciaId = Guid.NewGuid(), RecorrenciaSemFim = true,
            Status = PoliticaAula.Confirmada,
        });
        await ctx.SaveChangesAsync();
        var google = Substitute.For<IGoogleCalendarService>();
        google.EstaConectadoAsync(professor.Id).Returns(true);
        google.CriarEventoAsync(Arg.Any<Aula>()).Returns("evt-da-nova");

        await SincronizacaoComOGoogle.CompletarSeriesAsync(ctx, google,
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, DateTime.Now);

        Assert.All(await DaSemana(ctx, 1), a => Assert.Equal("evt-da-nova", a.GoogleEventId));
        await google.Received(1).CriarEventoAsync(Arg.Any<Aula>());
    }
}
