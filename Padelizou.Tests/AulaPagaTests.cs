using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using padelizou.Controllers;
using padelizou.Models;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// AULA EM GRUPO PAGA E CONTA DO MÊS (parte 5 do desenho do dinheiro, 28/12/2026).
//
// A turma cheia cobrava e só depois dizia "lista de espera"; o professor cancelava a aula e ninguém ficava
// sabendo, nem quem tinha pago; e a conta do mês paga pelo app deixava as aulas dela "a cobrar".
public class AulaPagaTests
{
    private sealed class Cena
    {
        public required DbPadelContext Ctx;
        public required Jogador Prof;
        public required JogoAula Aula;
        public required IAsaasService Asaas;
        public required IPushNotificationService Push;
        public required PagamentoInscricaoService Servico;
        private int _n;

        public Jogador Aluno(string nome)
        {
            var j = new Jogador { Nome = nome, Cpf = (90000000000 + ++_n).ToString() };
            Ctx.Jogadores.Add(j);
            Ctx.SaveChanges();
            return j;
        }

        public Jogador Inscrito(string nome, bool espera = false)
        {
            var j = Aluno(nome);
            Ctx.InscricoesJogoAula.Add(new InscricaoJogoAula { JogoAulaId = Aula.Id, JogadorId = j.Id, EmListaDeEspera = espera,
                InscritoEm = DateTime.Now.AddMinutes(_n) });
            Ctx.SaveChanges();
            return j;
        }

        public Pagamento Cobranca(Jogador aluno, string status = "Pendente")
        {
            var p = new Pagamento
            {
                Tipo = "Aula", JogoAulaId = Aula.Id, JogadorId = aluno.Id, RecebedorId = Prof.Id, Valor = 80m, ValorRepasse = 80m,
                Status = status, AsaasPaymentId = $"pay_{++_n}", InvoiceUrl = "https://gateway/x",
                ReferenciaId = status == "Confirmado" ? Aula.Id : null,
                DadosInscricao = JsonSerializer.Serialize(new DadosInscricaoAula(Aula.Id, aluno.Id)),
            };
            Ctx.Pagamentos.Add(p);
            Ctx.SaveChanges();
            return p;
        }

        public InscricaoJogoAula? Inscricao(Jogador aluno) => Ctx.InscricoesJogoAula.SingleOrDefault(i => i.JogadorId == aluno.Id);

        public JogoAulaController Turma(Jogador quem) => Logado(new JogoAulaController(Ctx, Push, Servico,
            Options.Create(new PlanoProfessorSettings()), NullLogger<JogoAulaController>.Instance), quem);

        public AulasController Aulas() => TestInfra.NovoAulasController(Ctx, Prof.Id, push: Push, pagamentos: Servico);

        public PagamentosController Pagamentos(Jogador quem) => Logado(new PagamentosController(Ctx,
            Options.Create(new AsaasSettings { WebhookToken = "t" }), Servico, Asaas, NullLogger<PagamentosController>.Instance), quem);

        public async Task CaiuAsync(Pagamento p)
        {
            foreach (var evento in new[] { "PAYMENT_CONFIRMED", "PAYMENT_RECEIVED" })
            {
                var c = Pagamentos(Prof);
                c.Request.Headers["asaas-access-token"] = "t";
                c.Request.Body = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { @event = evento, payment = new { id = p.AsaasPaymentId } }));
                Assert.IsType<OkResult>(await c.Webhook());
            }
        }

        public List<string> AvisosPro(Jogador quem) => Push.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IPushNotificationService.EnviarParaJogadorAsync) && (int)c.GetArguments()[0]! == quem.Id)
            .Select(c => $"{c.GetArguments()[1]}: {c.GetArguments()[2]}").ToList();

        private static T Logado<T>(T c, Jogador quem) where T : Controller
        {
            c.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, quem.Id.ToString())], "Teste")),
                },
            };
            c.TempData = new TempDataDictionary(c.HttpContext, Substitute.For<ITempDataProvider>());
            return c;
        }
    }

    private static Cena Montar(int? vagas = 1, bool cobraPeloApp = true)
    {
        var ctx = TestInfra.NovoContexto();
        var prof = new Jogador
        {
            Nome = "Professor", Cpf = "99900000041", IsProfessor = true, ReceberPagamentoOnline = cobraPeloApp,
            AsaasWalletId = cobraPeloApp ? "carteira" : null,
        };
        ctx.Jogadores.Add(prof);
        var categoria = new CategoriaPadrao { Nome = "4ª Masculina", Codigo = "4M", Tipo = "Masculina" };
        ctx.CategoriasPadrao.Add(categoria);
        ctx.SaveChanges();
        var local = new LocalAula { ProfessorId = prof.Id, Nome = "Quadra 1", PrecoPadrao = 80, Ativo = true };
        ctx.LocaisAula.Add(local);
        ctx.SaveChanges();
        var aula = new JogoAula
        {
            ProfessorId = prof.Id, LocalAulaId = local.Id, CategoriaPadraoId = categoria.Id, Modalidade = "Dupla",
            DataHora = DateTime.Now.AddDays(3), Preco = 80m, LimiteVagas = vagas,
        };
        ctx.JogosAula.Add(aula);
        ctx.SaveChanges();

        var asaas = Substitute.For<IAsaasService>();
        asaas.Configurado.Returns(true);
        asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(true);
        asaas.ObterPixAsync(default!).ReturnsForAnyArgs(Task.FromResult<PixDaCobranca?>(new PixDaCobranca("copia")));
        asaas.ObterOuCriarClienteAsync(default!, default!, default, default).ReturnsForAnyArgs("cli_1");
        asaas.CalcularRateio(default, default!, default, default)
            .ReturnsForAnyArgs(ci => new RateioComissao(ci.ArgAt<decimal>(0), ci.ArgAt<decimal>(0), 0m));
        asaas.CriarCobrancaAsync(default!, default!, default!, default!, default, default, default!)
            .ReturnsForAnyArgs(new CobrancaAsaas("pay_nova", "https://gateway/nova"));
        var push = Substitute.For<IPushNotificationService>();
        var servico = new PagamentoInscricaoService(ctx, asaas, Options.Create(new AsaasSettings()),
            NullLogger<PagamentoInscricaoService>.Instance, push, Options.Create(new TaxasExibicao()), Options.Create(new PlanoProfessorSettings()));
        return new Cena { Ctx = ctx, Prof = prof, Aula = aula, Asaas = asaas, Push = push, Servico = servico };
    }

    // ── turma cheia não cobra ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task So_cobra_se_tem_vaga(int vagas, bool cobra)
    {
        var c = Montar(vagas);
        c.Inscrito("Já está");
        var maria = c.Aluno("Maria");

        var r = await c.Turma(maria).Inscrever(c.Aula.Id);

        Assert.Equal(cobra, r is RedirectResult);
        Assert.Equal(cobra ? 1 : 0, await c.Ctx.Pagamentos.CountAsync());
        Assert.Equal(cobra ? null : true, c.Inscricao(maria)?.EmListaDeEspera);
    }

    [Fact]
    public async Task Abriu_vaga_avisa_a_fila_e_quem_paga_entra()
    {
        var c = Montar();
        var sai = c.Inscrito("Sai");
        var (maria, ana) = (c.Inscrito("Maria", espera: true), c.Inscrito("Ana", espera: true));

        await c.Turma(sai).CancelarInscricao(c.Aula.Id);

        // Ninguém entra sem pagar; a fila inteira fica sabendo.
        Assert.All(new[] { maria, ana }, j => Assert.True(c.Inscricao(j)!.EmListaDeEspera));
        Assert.All(new[] { maria, ana }, j => Assert.Contains("vaga", Assert.Single(c.AvisosPro(j))));

        Assert.IsType<RedirectResult>(await c.Turma(ana).Inscrever(c.Aula.Id));
        await c.CaiuAsync(await c.Ctx.Pagamentos.SingleAsync());

        Assert.False(c.Inscricao(ana)!.EmListaDeEspera);
        Assert.True(c.Inscricao(maria)!.EmListaDeEspera);
    }

    // Combinado por fora não há o que pagar no app: o primeiro da fila entra, como sempre, e agora sabe disso.
    [Fact]
    public async Task Sem_cobranca_pelo_app_o_primeiro_da_fila_entra_e_e_avisado()
    {
        var c = Montar(cobraPeloApp: false);
        var sai = c.Inscrito("Sai");
        var (maria, ana) = (c.Inscrito("Maria", espera: true), c.Inscrito("Ana", espera: true));

        await c.Turma(sai).CancelarInscricao(c.Aula.Id);

        Assert.Equal((false, true), (c.Inscricao(maria)!.EmListaDeEspera, c.Inscricao(ana)!.EmListaDeEspera));
        Assert.Contains("dentro", Assert.Single(c.AvisosPro(maria)));
        Assert.Empty(c.AvisosPro(ana));
    }

    [Theory]
    [InlineData("encheu")]
    [InlineData("cancelada")]
    [InlineData("já aconteceu")]
    [InlineData("já inscrito")]
    public async Task Dinheiro_que_chega_tarde_fica_pra_devolver(string caso)
    {
        var c = Montar(vagas: caso == "já inscrito" ? 5 : 1);
        var maria = caso == "já inscrito" ? c.Inscrito("Maria") : c.Aluno("Maria");
        var p = c.Cobranca(maria);
        switch (caso)
        {
            case "encheu": c.Inscrito("Outro"); break;
            case "cancelada": c.Aula.Status = "Cancelado"; break;
            case "já aconteceu": c.Aula.DataHora = DateTime.Now.AddHours(-2); break;
        }
        await c.Ctx.SaveChangesAsync();
        var antes = await c.Ctx.InscricoesJogoAula.CountAsync();

        // Nem o Pix aparece mais.
        Assert.IsType<RedirectToActionResult>(await c.Pagamentos(maria).Fatura(p.Id));
        await c.CaiuAsync(p);

        Assert.Equal("AguardandoEstorno", p.Status);
        Assert.Equal(antes, await c.Ctx.InscricoesJogoAula.CountAsync());
        Assert.Contains("devol", Assert.Single(c.AvisosPro(maria)));
        Assert.Contains("Maria", Assert.Single(c.AvisosPro(c.Prof)));
    }

    // ── quem pagou sai, ou o professor cancela ───────────────────────────────────────────

    [Fact]
    public async Task Aluno_que_pagou_e_sai_avisa_o_professor()
    {
        var c = Montar();
        var maria = c.Inscrito("Maria");
        c.Cobranca(maria, "Confirmado");

        await c.Turma(maria).CancelarInscricao(c.Aula.Id);

        var aviso = Assert.Single(c.AvisosPro(c.Prof));
        Assert.Contains("Maria", aviso);
        Assert.Contains($"{80m:C}", aviso);
    }

    [Fact]
    public async Task Cancelar_a_aula_separa_o_que_devolver_e_avisa_a_turma()
    {
        var c = Montar(vagas: 3);
        var (pagou, naoPagou, fila, abriu) = (c.Inscrito("Pagou"), c.Inscrito("Não pagou"), c.Inscrito("Fila", espera: true), c.Aluno("Abriu o Pix"));
        var paga = c.Cobranca(pagou, "Confirmado");
        var aberta = c.Cobranca(abriu);

        var tela = Assert.IsType<ViewResult>(await c.Turma(c.Prof).Detalhes(c.Aula.Id));
        Assert.Equal(80m, Assert.Single((Dictionary<int, decimal>)tela.ViewData["Pagou"]!).Value);

        var r = Assert.IsType<RedirectToActionResult>(await c.Turma(c.Prof).Cancelar(c.Aula.Id));

        Assert.Equal(("Meus", "Pagamentos"), (r.ActionName, r.ControllerName));
        Assert.Equal(("AguardandoEstorno", "Cancelado"), (paga.Status, aberta.Status));
        await c.Asaas.Received(1).EstornarAsync(aberta.AsaasPaymentId!, false, null);
        await c.Asaas.DidNotReceive().EstornarAsync(paga.AsaasPaymentId!, Arg.Any<bool>(), Arg.Any<DevolucaoParcial?>());
        Assert.Contains($"{80m:C}", Assert.Single(c.AvisosPro(pagou)));
        Assert.All(new[] { naoPagou, fila }, j => Assert.DoesNotContain("devol", Assert.Single(c.AvisosPro(j))));
        Assert.Equal(paga.Id, Assert.Single(((ViewModels.ExtratoFinanceiroVM)((ViewResult)await c.Pagamentos(c.Prof).Meus(null)).Model!).ADevolver).Id);

        // Clicar de novo não avisa de novo.
        await c.Turma(c.Prof).Cancelar(c.Aula.Id);
        Assert.Single(c.AvisosPro(pagou));
    }

    // Quem desistiu antes já foi avisado ao professor, que decide: a aula cancelada depois não promete devolver.
    [Fact]
    public async Task Quem_saiu_antes_nao_entra_no_cancelamento()
    {
        var c = Montar();
        var saiu = c.Cobranca(c.Aluno("Saiu"), "Confirmado");

        Assert.Empty((Dictionary<int, decimal>)Assert.IsType<ViewResult>(await c.Turma(c.Prof).Detalhes(c.Aula.Id)).ViewData["Pagou"]!);
        await c.Turma(c.Prof).Cancelar(c.Aula.Id);

        Assert.Equal("Confirmado", saiu.Status);
    }

    [Fact]
    public async Task So_o_professor_ve_quem_pagou()
    {
        var c = Montar();
        var maria = c.Inscrito("Maria");
        c.Cobranca(maria, "Confirmado");

        var tela = Assert.IsType<ViewResult>(await c.Turma(maria).Detalhes(c.Aula.Id));

        Assert.Empty((Dictionary<int, decimal>)tela.ViewData["Pagou"]!);
        Assert.IsType<ForbidResult>(await c.Turma(maria).Cancelar(c.Aula.Id));
    }

    // ── a conta do mês ───────────────────────────────────────────────────────────────────

    private static readonly DateTime Mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);

    private static (FaturaDoAluno Conta, Aula JaPaga, Aula DaConta, Pagamento Cobranca) ComConta(Cena c)
    {
        Aula Nova(int dia, DateTime? pagaEm) => new()
        {
            ProfessorId = c.Prof.Id, NomeAlunoAvulso = "Pedrinho", LocalAulaId = c.Aula.LocalAulaId, QuantidadeAlunos = 1,
            DataHora = Mes.AddDays(dia).AddHours(9), Preco = 110m, Status = PoliticaAula.Realizada, PagaEm = pagaEm,
        };
        var (jaPaga, daConta) = (Nova(2, Mes.AddDays(2)), Nova(9, null));
        c.Ctx.Aulas.AddRange(jaPaga, daConta);
        var mae = c.Aluno("Marcia");
        var p = new Pagamento { Tipo = "FaturaDeAula", JogadorId = mae.Id, RecebedorId = c.Prof.Id, Valor = 110m, ValorRepasse = 110m,
            Status = "Pendente", AsaasPaymentId = "pay_mes", InvoiceUrl = "https://gateway/mes" };
        c.Ctx.Pagamentos.Add(p);
        c.Ctx.SaveChanges();
        var conta = new FaturaDoAluno
        {
            ProfessorId = c.Prof.Id, NomeAvulso = "Pedrinho", Ano = Mes.Year, Mes = Mes.Month, Valor = 110m, QuantidadeAulas = 1,
            PagadorNome = "Marcia", PagadorCpf = "52998224725", FechadaEm = DateTime.Now, Vencimento = DateTime.Today.AddDays(-3),
            Status = FechamentoDoMes.Aberta, PagamentoId = p.Id,
        };
        c.Ctx.FaturasDeAlunos.Add(conta);
        c.Ctx.SaveChanges();
        p.DadosInscricao = JsonSerializer.Serialize(new DadosFaturaDeAula(conta.Id));
        c.Ctx.SaveChanges();
        return (conta, jaPaga, daConta, p);
    }

    [Fact]
    public async Task Paga_pelo_app_da_baixa_nas_aulas_do_mes()
    {
        var c = Montar();
        var (conta, jaPaga, daConta, p) = ComConta(c);

        await c.CaiuAsync(p);

        Assert.Equal((FechamentoDoMes.Paga, "Confirmado"), (conta.Status, p.Status));
        Assert.Equal(conta.PagaEm, daConta.PagaEm);
        Assert.NotNull(daConta.PagaEm);
        Assert.Equal(Mes.AddDays(2), jaPaga.PagaEm);

        // O dinheiro está no app: reabrir na mão cobraria de novo.
        await c.Aulas().ReabrirFatura(conta.Id);
        Assert.Equal(FechamentoDoMes.Paga, conta.Status);
    }

    // "Cancelado" é também a que só VENCEU (o Asaas avisa e ela segue pagável lá).
    [Theory]
    [InlineData("Pendente")]
    [InlineData("Cancelado")]
    public async Task Marcada_a_mao_cancela_a_cobranca_do_app(string status)
    {
        var c = Montar();
        var (conta, _, _, p) = ComConta(c);
        p.Status = status;
        await c.Ctx.SaveChangesAsync();

        await c.Aulas().MarcarFaturaPaga(conta.Id);

        Assert.Equal((FechamentoDoMes.Paga, "Cancelado"), (conta.Status, p.Status));
        await c.Asaas.Received(1).EstornarAsync("pay_mes", false, null);
    }

    [Fact]
    public async Task Asaas_que_recusa_cancelar_nao_e_escondido()
    {
        var c = Montar();
        var (conta, _, _, p) = ComConta(c);
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);
        var tela = c.Aulas();

        await tela.MarcarFaturaPaga(conta.Id);

        Assert.Equal((FechamentoDoMes.Paga, "Pendente"), (conta.Status, p.Status));
        Assert.Contains("cobrança", (string?)tela.TempData["ErroFatura"]);
    }

    // Pagou no app uma conta já acertada na mão: não some no log, fica pra devolver.
    [Theory]
    [InlineData(FechamentoDoMes.Paga)]
    [InlineData(FechamentoDoMes.Cancelada)]
    public async Task Conta_que_ja_nao_se_paga_fica_pra_devolver(string situacao)
    {
        var c = Montar();
        var (conta, _, daConta, p) = ComConta(c);
        conta.Status = situacao;
        await c.Ctx.SaveChangesAsync();

        await c.CaiuAsync(p);

        Assert.Equal((situacao, "AguardandoEstorno"), (conta.Status, p.Status));
        Assert.Null(daConta.PagaEm);
        Assert.Contains("Marcia", Assert.Single(c.AvisosPro(c.Prof)));
    }

    // A aba velha: o app já deu baixa, e o clique em "recebi por fora" trocava a data e soltava as aulas.
    [Fact]
    public async Task Marcar_de_novo_uma_conta_paga_nao_mexe()
    {
        var c = Montar();
        var (conta, _, daConta, p) = ComConta(c);
        await c.CaiuAsync(p);
        var quando = conta.PagaEm;

        await c.Aulas().MarcarFaturaPaga(conta.Id);

        Assert.Equal((quando, quando), (conta.PagaEm, daConta.PagaEm));
    }

    // Cobrança morta prendia a conta: "cancele a cobrança primeiro", e ela já estava cancelada.
    [Fact]
    public async Task Cobranca_cancelada_nao_prende_a_conta()
    {
        var c = Montar();
        var (conta, _, _, p) = ComConta(c);
        await c.Aulas().CancelarFatura(conta.Id);
        Assert.Equal(FechamentoDoMes.Aberta, conta.Status);   // viva, ainda prende

        p.Status = "Cancelado";
        await c.Ctx.SaveChangesAsync();
        await c.Aulas().CancelarFatura(conta.Id);

        Assert.Equal(FechamentoDoMes.Cancelada, conta.Status);
    }

    // Cobrar de novo a vencida: a velha morre no Asaas, e a nova não nasce com vencimento no passado.
    [Fact]
    public async Task Cobrar_de_novo_troca_a_cobranca_vencida()
    {
        var c = Montar();
        var (conta, _, _, p) = ComConta(c);
        p.Status = "Cancelado";
        await c.Ctx.SaveChangesAsync();

        await c.Aulas().CobrarFatura(conta.Id);

        Assert.NotEqual(p.Id, conta.PagamentoId);
        await c.Asaas.Received(1).EstornarAsync("pay_mes", false, null);
        await c.Asaas.Received(1).CriarCobrancaAsync(Arg.Any<string>(), Arg.Any<RateioComissao>(), Arg.Any<string>(), Arg.Any<string>(),
            DateTime.Today, Arg.Any<string?>(), Arg.Any<string>());
    }
}
