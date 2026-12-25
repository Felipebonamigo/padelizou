using Microsoft.EntityFrameworkCore;
using NSubstitute;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O BOTÃO DO CARD DA TURMA MEXE EM QUEM O CARD MOSTRA.
//
// 🐛 25/12/2026. O aluno da turma desmarca sozinho e só a linha dele vira "Cancelada", mas o card
// continuava um só: o status era o da primeira linha e o preço, a soma das três. Se quem desmarcou
// era o primeiro da lista, a aula inteira aparecia "Cancelada" e o professor perdia os botões dos
// outros dois; se era outro, o nome e o dinheiro dele continuavam lá. E o evento da Google Agenda,
// que é um só pra turma, saía pra todo mundo quando um ia pra reposição.
public class OCardDaTurmaTests
{
    private static readonly DateTime Quando = DateTime.Today.AddDays(2).AddHours(9);

    // Medina e Coello têm conta; Lima é avulso.
    private static (DbPadelContext Ctx, Jogador Professor, LocalAula Local, List<Aula> Turma) Montar(DateTime? quando = null)
    {
        var ctx = TestInfra.NovoContexto();
        var professor = new Jogador { Nome = "Jonatas", Login = "jonatas", Cpf = "99900000001", IsProfessor = true };
        var medina = new Jogador { Nome = "Medina", Login = "medina", Cpf = "99900000002" };
        var coello = new Jogador { Nome = "Coello", Login = "coello", Cpf = "99900000003" };
        ctx.Jogadores.AddRange(professor, medina, coello);
        ctx.SaveChanges();
        var local = new LocalAula { ProfessorId = professor.Id, Nome = "Batata Padel", PrecoPadrao = 180, Ativo = true };
        ctx.LocaisAula.Add(local);
        ctx.SaveChanges();

        var turmaId = Guid.NewGuid();
        var turma = new List<Aula>();
        foreach (var (nome, conta) in new[] { ("Medina", (int?)medina.Id), ("Coello", coello.Id), ("Lima", null) })
        {
            var linha = new Aula
            {
                ProfessorId = professor.Id, LocalAulaId = local.Id, DataHora = quando ?? Quando, DuracaoMinutos = 60,
                Preco = 60, QuantidadeAlunos = 3, NomeAlunoAvulso = nome, AlunoId = conta, TurmaId = turmaId,
                GoogleEventId = "evt-turma", Status = PoliticaAula.Confirmada,
            };
            ctx.Aulas.Add(linha);
            ctx.SaveChanges();
            turma.Add(linha);
        }
        return (ctx, professor, local, turma);
    }

    [Fact]
    public void Quem_desmarcou_vira_um_card_a_parte()
    {
        var (ctx, _, _, turma) = Montar();
        using var _ctx = ctx;
        turma[0].Status = PoliticaAula.Cancelada;

        var cards = AgendaDeTurma.Colapsar(turma);

        var dePe = Assert.Single(cards, c => c.Status == PoliticaAula.Confirmada);
        Assert.Equal("Coello e Lima", dePe.NomeCompletoAluno);
        Assert.Equal(120, dePe.Preco);
        var desmarcado = Assert.Single(cards, c => c.Status == PoliticaAula.Cancelada);
        Assert.Equal("Medina", desmarcado.NomeCompletoAluno);
        Assert.Equal(60, desmarcado.Preco);
    }

    [Fact]
    public async Task Receber_a_falta_de_um_nao_da_baixa_nos_outros()
    {
        var (ctx, professor, _, turma) = Montar();
        using var _ctx = ctx;
        turma[0].Status = PoliticaAula.Cancelada;
        turma[0].CobrarMesmoFaltando = true;   // desmarcou fora do prazo do professor
        foreach (var a in turma.Skip(1)) a.Status = PoliticaAula.Realizada;
        await ctx.SaveChangesAsync();

        await TestInfra.NovoAulasController(ctx, professor.Id).MarcarRecebida(turma[0].Id, recebida: true);

        Assert.NotNull(turma[0].PagaEm);
        Assert.All(turma.Skip(1), a => Assert.Null(a.PagaEm));
    }

    [Fact]
    public async Task Editar_a_aula_nao_leva_quem_ja_desmarcou()
    {
        var (ctx, professor, local, turma) = Montar();
        using var _ctx = ctx;
        turma[0].Status = PoliticaAula.Cancelada;
        await ctx.SaveChangesAsync();
        var novo = Quando.AddHours(2);

        await TestInfra.NovoAulasController(ctx, professor.Id).Editar(turma[1].Id, local.Id,
            DataEHoraDoFormulario.ParaCampoDeData(novo), DataEHoraDoFormulario.ParaCampoDeHora(novo), preco: 160);

        Assert.All(turma.Skip(1), a => { Assert.Equal(novo, a.DataHora); Assert.Equal(80, a.Preco); });
        Assert.Equal(Quando, turma[0].DataHora);
        Assert.Equal(60, turma[0].Preco);
    }

    // ── O evento da Google Agenda é da AULA ──────────────────────────────────────────────────

    [Fact]
    public async Task Apagar_a_linha_de_quem_desmarcou_deixa_a_aula_dos_outros_no_Google()
    {
        var (ctx, professor, _, turma) = Montar();
        using var _ctx = ctx;
        turma[0].Status = PoliticaAula.Cancelada;
        await ctx.SaveChangesAsync();
        var google = Substitute.For<IGoogleCalendarService>();

        await TestInfra.NovoAulasController(ctx, professor.Id, google).ExcluirAula(turma[0].Id);

        Assert.Equal(2, await ctx.Aulas.CountAsync());
        await google.DidNotReceiveWithAnyArgs().RemoverEventoAsync(default, default!);
    }

    [Fact]
    public async Task Um_que_vai_recuperar_nao_tira_a_aula_dos_outros_do_Google()
    {
        var (ctx, professor, _, turma) = Montar();
        using var _ctx = ctx;
        var google = Substitute.For<IGoogleCalendarService>();

        await TestInfra.NovoAulasController(ctx, professor.Id, google).MarcarParaRecuperar(turma[0].Id);

        Assert.Equal(PoliticaAula.ARecuperar, turma[0].Status);
        await google.DidNotReceiveWithAnyArgs().RemoverEventoAsync(default, default!);
    }

    [Fact]
    public async Task O_ultimo_aluno_a_desmarcar_tira_a_aula_do_Google()
    {
        var (ctx, professor, _, turma) = Montar();
        using var _ctx = ctx;
        turma[2].Status = PoliticaAula.Cancelada;
        await ctx.SaveChangesAsync();
        var google = Substitute.For<IGoogleCalendarService>();

        await TestInfra.NovoAulasController(ctx, turma[0].AlunoId!.Value, google).CancelarComoAluno(turma[0].Id);
        await google.DidNotReceiveWithAnyArgs().RemoverEventoAsync(default, default!);

        await TestInfra.NovoAulasController(ctx, turma[1].AlunoId!.Value, google).CancelarComoAluno(turma[1].Id);
        await google.Received(1).RemoverEventoAsync(professor.Id, "evt-turma");
    }

    [Fact]
    public async Task Quem_entrou_atrasado_na_semana_usa_o_evento_da_turma()
    {
        var (ctx, professor, _, turma) = Montar();
        using var _ctx = ctx;
        turma[2].GoogleEventId = null;
        await ctx.SaveChangesAsync();
        var google = Substitute.For<IGoogleCalendarService>();
        google.EstaConectadoAsync(professor.Id).Returns(true);

        await TestInfra.NovoAulasController(ctx, professor.Id, google).SincronizarGoogle();

        Assert.Equal("evt-turma", turma[2].GoogleEventId);
        await google.DidNotReceiveWithAnyArgs().CriarEventoAsync(default!);
    }

    // ── Quem tem conta fica sabendo ──────────────────────────────────────────────────────────

    // Apagar a aula avisava o aluno; cancelar, que é o botão do dia a dia, não avisava ninguém. Ele
    // ia até a quadra, e o convite continuava na Google Agenda dele.
    [Fact]
    public async Task Cancelar_avisa_quem_tem_conta_e_tira_do_Google()
    {
        var (ctx, professor, _, turma) = Montar();
        using var _ctx = ctx;
        var push = Substitute.For<IPushNotificationService>();
        var google = Substitute.For<IGoogleCalendarService>();

        await TestInfra.NovoAulasController(ctx, professor.Id, google, push).AtualizarStatus(turma[0].Id, PoliticaAula.Cancelada);

        foreach (var aluno in new[] { turma[0].AlunoId!.Value, turma[1].AlunoId!.Value })
            await push.Received(1).EnviarParaJogadorAsync(aluno, "Aula cancelada pelo professor",
                Arg.Is<string>(t => t != null && t.Contains(Quando.ToString("dd/MM")) && t.Contains("Batata Padel")),
                Arg.Any<string?>(), AlcanceDoAviso.AppEWhatsApp);
        await push.ReceivedWithAnyArgs(2).EnviarParaJogadorAsync(default, default!, default!);
        await google.Received(1).RemoverEventoAsync(professor.Id, "evt-turma");
    }

    [Fact]
    public async Task Cancelar_a_aula_que_ja_passou_nao_avisa_ninguem()
    {
        var (ctx, professor, _, turma) = Montar(DateTime.Now.AddHours(-3));
        using var _ctx = ctx;
        var push = Substitute.For<IPushNotificationService>();

        await TestInfra.NovoAulasController(ctx, professor.Id, push: push).AtualizarStatus(turma[0].Id, PoliticaAula.Cancelada);

        Assert.All(turma, a => Assert.Equal(PoliticaAula.Cancelada, a.Status));
        Assert.Empty(push.ReceivedCalls());
    }

    // Só o aluno da linha clicada recebia "o horário passou de… para…", e o evento da turma passava
    // a se chamar só com o nome dele.
    [Fact]
    public async Task Mudar_o_horario_avisa_todos_e_mantem_os_nomes_no_Google()
    {
        var (ctx, professor, local, turma) = Montar();
        using var _ctx = ctx;
        var push = Substitute.For<IPushNotificationService>();
        var google = Substitute.For<IGoogleCalendarService>();
        string? titulo = null;
        google.AtualizarEventoAsync(Arg.Do<Aula>(a => titulo = a.Aluno?.Nome ?? a.NomeAlunoAvulso)).Returns("evt-turma");
        var novo = Quando.AddHours(2);

        await TestInfra.NovoAulasController(ctx, professor.Id, google, push).Editar(turma[0].Id, local.Id,
            DataEHoraDoFormulario.ParaCampoDeData(novo), DataEHoraDoFormulario.ParaCampoDeHora(novo), preco: 180);

        foreach (var aluno in new[] { turma[0].AlunoId!.Value, turma[1].AlunoId!.Value })
            await push.Received(1).EnviarParaJogadorAsync(aluno, "Sua aula mudou",
                Arg.Is<string>(t => t != null && t.Contains(novo.ToString("HH:mm"))), Arg.Any<string?>(), AlcanceDoAviso.AppEWhatsApp);
        Assert.Equal("Medina, Coello e Lima", titulo);
    }

    // ── A folha da aula ──────────────────────────────────────────────────────────────────────

    // "Vai recuperar" é de UMA pessoa, e o card da turma mandava a primeira da lista. A folha
    // pergunta quem é, com um nome por linha do banco.
    [Fact]
    public void A_folha_da_turma_pergunta_quem_vai_recuperar()
    {
        var tela = CssDoSite.View("Aulas", "MinhaAgenda.cshtml");
        Assert.Contains("<select name=\"aulaId\" id=\"mRecuperarId\"", tela);
        Assert.Contains("a.alunos", tela);
    }
}
