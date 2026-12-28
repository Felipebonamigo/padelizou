using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;
using System.Security.Claims;

namespace Padelizou.Tests;

// FATURA ABERTA QUE PERDEU O MOTIVO (parte 3 do desenho do dinheiro, 27/12/2026).
//
// João abria uma fatura de R$ 125 e o Pedro, no mesmo botão, caía nela e lia "acesso negado". Pedro pagava
// os R$ 250 e a do João seguia viva, cobrando "pague pra garantir a vaga". E dinheiro que entrava a mais
// ficava só no log.
public class FaturasAbertasTests
{
    private sealed class Cena
    {
        public required DbPadelContext Ctx;
        public required Torneio Torneio;
        public required Dupla Dupla;
        public required Jogador Joao, Pedro, Org;
        public IAsaasService Asaas = Substitute.For<IAsaasService>();
        public IPushNotificationService Push = Substitute.For<IPushNotificationService>();
        public PagamentoInscricaoService Servico = null!;
        private int _n;

        public Pagamento Fatura(Jogador quem, decimal valor, string status = "Pendente", int? duplaId = null, int? americanaId = null)
        {
            var p = new Pagamento
            {
                Tipo = "TorneioPagarDepois", TorneioId = Torneio.Id, JogadorId = quem.Id, RecebedorId = Org.Id, Valor = valor, ValorRepasse = valor,
                Status = status, AsaasPaymentId = $"pay_{++_n}", InvoiceUrl = "https://gateway/x",
                CriadoEm = DateTime.Today.AddDays(-10), ExpiraEm = DateTime.Today.AddDays(1).AddTicks(-1),
                DadosInscricao = JsonSerializer.Serialize(new DadosPagamentoDeInscricao(Torneio.Id,
                    americanaId == null ? duplaId ?? Dupla.Id : null, americanaId)),
            };
            Ctx.Pagamentos.Add(p);
            Ctx.SaveChanges();
            return p;
        }

        public Task CaiuAsync(Pagamento p)
        {
            p.Status = "Confirmado";
            Ctx.SaveChanges();
            return Servico.EfetivarAsync(p);
        }

        public List<string> AvisosPro(Jogador quem) => Push.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IPushNotificationService.EnviarParaJogadorAsync) && (int)c.GetArguments()[0]! == quem.Id)
            .Select(c => $"{c.GetArguments()[1]}: {c.GetArguments()[2]}").ToList();
    }

    private static Cena Montar()
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.PrecoInscricao = 125m;
        torneio.FormaPagamento = FormaDePagamentoDoTorneio.TodasAsFormas;
        torneio.PagamentoObrigatorioNaInscricao = false;
        torneio.DataInicio = DateTime.Today.AddDays(20);
        var joao = new Jogador { Nome = "João Silva", Cpf = "11144477735" };
        var pedro = new Jogador { Nome = "Pedro Souza", Cpf = "22255588846" };
        ctx.Jogadores.AddRange(joao, pedro);
        ctx.SaveChanges();
        var dupla = new Dupla { CategoriaId = categoria.Id, Jogador1Id = joao.Id, Jogador2Id = pedro.Id, ValorInscricao = 250m, Codigo = "D1" };
        ctx.Duplas.Add(dupla);
        ctx.SaveChanges();

        var c = new Cena { Ctx = ctx, Torneio = torneio, Dupla = dupla, Joao = joao, Pedro = pedro, Org = org };
        c.Asaas.Configurado.Returns(true);
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(true);
        c.Asaas.CalcularRateio(default, default!, default, default).ReturnsForAnyArgs(ci => new RateioComissao((decimal)ci[0]!, (decimal)ci[0]!, 0m));
        c.Asaas.ObterOuCriarClienteAsync(default!, default!, default, default).ReturnsForAnyArgs(Task.FromResult<string?>("cli"));
        c.Asaas.CriarCobrancaAsync(default!, default!, default!, default!, default, default, default!)
            .ReturnsForAnyArgs(_ => Task.FromResult<CobrancaAsaas?>(new CobrancaAsaas("pay_novo", "https://gateway/novo")));
        c.Servico = new PagamentoInscricaoService(ctx, c.Asaas, Options.Create(new AsaasSettings()),
            NullLogger<PagamentoInscricaoService>.Instance, c.Push, Options.Create(new TaxasExibicao()), Options.Create(new PlanoProfessorSettings()));
        return c;
    }

    private static PagamentosController NovoPagamentos(Cena c, int logadoId)
    {
        var controller = new PagamentosController(c.Ctx, Options.Create(new AsaasSettings()), c.Servico, c.Asaas,
            NullLogger<PagamentosController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, logadoId.ToString())], "Teste")),
                },
            },
        };
        controller.TempData = new TempDataDictionary(controller.HttpContext, Substitute.For<ITempDataProvider>());
        return controller;
    }

    private static Task<string?> PagarAsync(Cena c, Jogador quem, decimal valor) => c.Servico.IniciarCobrancaDeInscricaoAsync(
        c.Torneio, c.Org, quem, true, 0, new DadosPagamentoDeInscricao(c.Torneio.Id, c.Dupla.Id, null), null, valor);

    // ── cada um com a sua ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task O_parceiro_nao_cai_na_fatura_do_outro()
    {
        var c = Montar();
        var doJoao = c.Fatura(c.Joao, 125m);

        var link = await PagarAsync(c, c.Pedro, 125m);

        Assert.NotEqual(LinkDoPagamento.Para(doJoao), link);
        Assert.Equal(c.Pedro.Id, (await c.Ctx.Pagamentos.OrderBy(p => p.Id).LastAsync()).JogadorId);
        // E a do João continua sendo o jeito dele pagar a dele.
        Assert.Equal("Pendente", doJoao.Status);
        Assert.Equal(LinkDoPagamento.Para(doJoao), await PagarAsync(c, c.Joao, 125m));
    }

    [Fact]
    public async Task Quem_muda_de_ideia_fica_com_uma_fatura_so()
    {
        var c = Montar();
        var aDupla = c.Fatura(c.Joao, 250m);

        await PagarAsync(c, c.Joao, 125m);

        Assert.Equal("Cancelado", aDupla.Status);
        Assert.Equal(125m, (await c.Ctx.Pagamentos.SingleAsync(p => p.Status == "Pendente")).Valor);
    }

    // ── o dinheiro caiu ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Pago_por_um_a_fatura_do_outro_morre()
    {
        var c = Montar();
        var doJoao = c.Fatura(c.Joao, 125m);
        var vencida = c.Fatura(c.Joao, 125m, "Expirado");

        await c.CaiuAsync(c.Fatura(c.Pedro, 250m));

        Assert.True(c.Dupla.Pago);
        Assert.Equal(("Cancelado", "Cancelado"), (doJoao.Status, vencida.Status));
        await c.Asaas.Received(1).EstornarAsync(doJoao.AsaasPaymentId!, false);
        // O Asaas segue cobrando a que só venceu do nosso lado.
        await c.Asaas.Received(1).EstornarAsync(vencida.AsaasPaymentId!, false);
        Assert.DoesNotContain(c.AvisosPro(c.Org), a => a.Contains("a mais"));
    }

    [Fact]
    public async Task Metade_paga_mata_so_a_fatura_que_cobraria_demais()
    {
        var c = Montar();
        var parteDoJoao = c.Fatura(c.Joao, 125m);
        var aDuplaToda = c.Fatura(c.Joao, 250m);

        await c.CaiuAsync(c.Fatura(c.Pedro, 125m));

        Assert.Equal(("Pendente", "Cancelado"), (parteDoJoao.Status, aDuplaToda.Status));
    }

    // Asaas recusou (a pessoa pagou naquele instante): "Cancelado" mentiria sobre dinheiro que pode entrar.
    [Fact]
    public async Task Gateway_recusou_a_fatura_fica_como_estava()
    {
        var c = Montar();
        var doJoao = c.Fatura(c.Joao, 125m);
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);

        await c.CaiuAsync(c.Fatura(c.Pedro, 250m));

        Assert.True(c.Dupla.Pago);
        Assert.Equal("Pendente", doJoao.Status);
    }

    // ── a conferência ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Fatura_que_ainda_vale_ninguem_mexe()
    {
        var c = Montar();
        c.Torneio.PrecoSegundaInscricao = 100m;
        var valem = new[] { c.Fatura(c.Joao, 250m), c.Fatura(c.Joao, 125m), c.Fatura(c.Pedro, 100m) };
        c.Ctx.InscricoesAmericanas.Add(new InscricaoAmericana { CategoriaId = c.Dupla.CategoriaId, JogadorId = c.Joao.Id, ValorInscricao = 125m });
        c.Ctx.SaveChanges();
        var americana = c.Fatura(c.Joao, 125m, americanaId: c.Ctx.InscricoesAmericanas.Single().Id);

        Assert.Equal(0, await c.Servico.CancelarFaturasSemMotivoAsync());

        Assert.All(valem.Append(americana), f => Assert.Equal("Pendente", f.Status));
    }

    [Theory]
    [InlineData("preco")]
    [InlineData("saiu da dupla")]
    [InlineData("inscricao apagada")]
    [InlineData("quitada")]
    [InlineData("torneio cancelado")]
    public async Task Fatura_que_perdeu_o_motivo_e_cancelada(string oQueMudou)
    {
        var c = Montar();
        var fatura = c.Fatura(c.Pedro, 125m);
        switch (oQueMudou)
        {
            case "preco": c.Torneio.PrecoInscricao = 150m; c.Dupla.ValorInscricao = 300m; break;
            case "saiu da dupla": c.Dupla.Jogador2Id = c.Org.Id; break;
            case "inscricao apagada": c.Ctx.Duplas.Remove(c.Dupla); break;
            case "quitada": c.Dupla.Pago = true; break;
            case "torneio cancelado": c.Torneio.CanceladoEm = DateTime.Now; break;
        }
        await c.Ctx.SaveChangesAsync();

        Assert.Equal(1, await c.Servico.CancelarFaturasSemMotivoAsync());

        Assert.Equal("Cancelado", fatura.Status);
        await c.Asaas.Received(1).EstornarAsync(fatura.AsaasPaymentId!, false);
    }

    // A cobrança que CRIA a inscrição não é assunto daqui: a dupla dela ainda nem existe.
    [Fact]
    public async Task A_cobranca_que_cria_a_inscricao_fica_de_fora()
    {
        var c = Montar();
        var nova = c.Fatura(c.Joao, 999m, duplaId: 12345);
        nova.Tipo = "TorneioDupla";
        await c.Ctx.SaveChangesAsync();

        Assert.Equal(0, await c.Servico.CancelarFaturasSemMotivoAsync());
        Assert.Equal("Pendente", nova.Status);
    }

    [Fact]
    public async Task Ninguem_e_lembrado_de_fatura_que_nao_vale_mais()
    {
        var c = Montar();
        c.Fatura(c.Joao, 125m);
        c.Dupla.Pago = true;
        await c.Ctx.SaveChangesAsync();

        Assert.Equal(0, await PagamentoExpiradoBackgroundService.LembrarAsync(c.Ctx, c.Push, DateTime.Today.AddHours(18.5)));
    }

    // ── sair do torneio ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Removida_por_nao_pagar_a_fatura_vai_junto()
    {
        var c = Montar();
        var fatura = c.Fatura(c.Joao, 250m, "Expirado");

        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id, c.Servico).RemoverNaoPagos(c.Torneio.Id, [c.Dupla.Id], []);

        Assert.False(await c.Ctx.Duplas.AnyAsync());
        Assert.Equal("Cancelado", fatura.Status);
    }

    [Theory]
    [InlineData(EscolhaDeQuemSai.SoEu, "Pendente")]
    [InlineData(EscolhaDeQuemSai.ADuplaInteira, "Cancelado")]
    public async Task Quem_desiste_leva_a_propria_fatura(EscolhaDeQuemSai escolha, string aDoPedro)
    {
        var c = Montar();
        var doJoao = c.Fatura(c.Joao, 125m);
        var doPedro = c.Fatura(c.Pedro, 125m);

        await TestInfra.NovoTorneiosController(c.Ctx, c.Joao.Id, c.Servico).Desistir(c.Dupla.Id, escolha);

        Assert.Equal(("Cancelado", aDoPedro), (doJoao.Status, doPedro.Status));
    }

    [Fact]
    public async Task Marcar_um_na_mao_mata_a_fatura_da_dupla_inteira_do_parceiro()
    {
        var c = Montar();
        var aDuplaToda = c.Fatura(c.Pedro, 250m);

        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id, c.Servico).AlternarPagamentoJogador(c.Dupla.Id, c.Joao.Id);

        Assert.Equal("Cancelado", aDuplaToda.Status);
    }

    // O valor muda junto com o impedimento: a fatura antiga cobraria o preço de antes.
    [Fact]
    public async Task Impedimento_que_muda_o_preco_mata_a_fatura_antiga()
    {
        var c = Montar();
        c.Torneio.PermiteImpedimentos = true;
        // Começa numa sexta, senão o turno de sexta à noite não existe no torneio.
        c.Torneio.DataInicio = DateTime.Today.AddDays(20 + ((int)DayOfWeek.Friday - (int)DateTime.Today.AddDays(20).DayOfWeek + 7) % 7);
        c.Torneio.TaxaPorImpedimento = 30m;
        var antiga = c.Fatura(c.Joao, 250m);

        await TestInfra.NovoTorneiosController(c.Ctx, c.Joao.Id, c.Servico).AlterarImpedimento(c.Dupla.Id, TurnoDoImpedimento.SextaNoite);

        Assert.Equal(280m, c.Dupla.ValorInscricao);
        Assert.Equal("Cancelado", antiga.Status);
    }

    // Link velho no WhatsApp: abrir a fatura que não vale mais não pode mostrar Pix.
    [Fact]
    public async Task Abrir_fatura_que_nao_vale_mais_nao_mostra_Pix()
    {
        var c = Montar();
        var fatura = c.Fatura(c.Joao, 125m);
        c.Dupla.Pago = true;
        await c.Ctx.SaveChangesAsync();
        c.Asaas.ObterPixAsync(default!).ReturnsForAnyArgs(Task.FromResult<PixDaCobranca?>(new PixDaCobranca("copia")));

        var tela = await NovoPagamentos(c, c.Joao.Id).Fatura(fatura.Id);

        Assert.IsType<RedirectToActionResult>(tela);
        Assert.Equal("Cancelado", fatura.Status);
        await c.Asaas.DidNotReceiveWithAnyArgs().ObterPixAsync(default!);
    }

    // ── Americano ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Americano_pago_duas_vezes_avisa_e_devolver_uma_nao_desmarca()
    {
        var c = Montar();
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);
        var inscricao = new InscricaoAmericana { CategoriaId = c.Dupla.CategoriaId, JogadorId = c.Joao.Id, ValorInscricao = 125m };
        c.Ctx.InscricoesAmericanas.Add(inscricao);
        await c.Ctx.SaveChangesAsync();
        await c.CaiuAsync(c.Fatura(c.Joao, 125m, americanaId: inscricao.Id));
        c.Push.ClearReceivedCalls();

        var segunda = c.Fatura(c.Joao, 125m, americanaId: inscricao.Id);
        await c.CaiuAsync(segunda);
        Assert.Contains($"devolver: {125m:C}", Assert.Single(c.AvisosPro(c.Org)));

        segunda.Status = "Estornado";
        await c.Ctx.SaveChangesAsync();
        await c.Servico.DesfazerAsync(segunda);
        Assert.True(inscricao.Pago);
    }

    // Devolver o que entrou a mais não pode tirar o "pago" de quem pagou certo.
    [Fact]
    public async Task Devolver_o_que_entrou_a_mais_nao_desmarca_a_dupla()
    {
        var c = Montar();
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);
        var aMais = c.Fatura(c.Joao, 125m);
        await c.CaiuAsync(c.Fatura(c.Pedro, 250m));
        await c.CaiuAsync(aMais);

        aMais.Status = "Estornado";
        await c.Ctx.SaveChangesAsync();
        await c.Servico.DesfazerAsync(aMais);

        Assert.True(c.Dupla.Pago);
    }

    // Faltavam R$ 125 e pagaram R$ 250: devolver a sobra não barateia a inscrição.
    [Theory]
    [InlineData(125, 250)]   // só a sobra
    [InlineData(150, 225)]   // a sobra e mais 25 de desconto
    public async Task Devolver_so_a_sobra_mantem_o_preco_da_inscricao(int devolvido, int precoDepois)
    {
        var c = Montar();
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);
        var aDupla = c.Fatura(c.Joao, 250m);
        await c.CaiuAsync(c.Fatura(c.Pedro, 125m));
        await c.CaiuAsync(aDupla);

        aDupla.Valor -= devolvido;
        await c.Ctx.SaveChangesAsync();
        await c.Servico.AjustarValorDaInscricaoAsync(aDupla, devolvido);

        Assert.Equal(precoDepois, c.Dupla.ValorInscricao);
        Assert.True((await ContaDaDupla.DeAsync(c.Ctx, c.Torneio, c.Dupla)).Quitada);
    }

    // Recebeu por fora, marcou, e o Pix do app entrou depois: devolver o do app não desfaz a marca.
    [Fact]
    public async Task Americano_marcado_na_mao_segue_pago_quando_o_do_app_volta()
    {
        var c = Montar();
        var inscricao = new InscricaoAmericana { CategoriaId = c.Dupla.CategoriaId, JogadorId = c.Joao.Id, ValorInscricao = 125m,
            Pago = true, PagoEm = DateTime.Now.AddDays(-1) };
        c.Ctx.InscricoesAmericanas.Add(inscricao);
        await c.Ctx.SaveChangesAsync();
        var peloApp = c.Fatura(c.Joao, 125m, americanaId: inscricao.Id);
        peloApp.ConfirmadoEm = DateTime.Now;
        await c.CaiuAsync(peloApp);

        await c.Servico.DesfazerAsync(peloApp);

        Assert.True(inscricao.Pago);
    }

    [Fact]
    public async Task Americano_pago_uma_vez_e_devolvido_volta_a_dever()
    {
        var c = Montar();
        var inscricao = new InscricaoAmericana { CategoriaId = c.Dupla.CategoriaId, JogadorId = c.Joao.Id, ValorInscricao = 125m };
        c.Ctx.InscricoesAmericanas.Add(inscricao);
        await c.Ctx.SaveChangesAsync();
        var unico = c.Fatura(c.Joao, 125m, americanaId: inscricao.Id);
        unico.ConfirmadoEm = DateTime.Now;
        await c.CaiuAsync(unico);

        await c.Servico.DesfazerAsync(unico);

        Assert.False(inscricao.Pago);
    }

    // ── entrou a mais ────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(250, 125, "125")]   // já estava tudo pago: volta tudo
    [InlineData(125, 250, "125")]   // faltava metade e pagaram a dupla inteira: volta metade
    public async Task Dinheiro_a_mais_avisa_quem_e_quanto(int primeiro, int segundo, string aDevolver)
    {
        var c = Montar();
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);
        var doJoao = c.Fatura(c.Joao, segundo);
        await c.CaiuAsync(c.Fatura(c.Pedro, primeiro));
        c.Push.ClearReceivedCalls();

        await c.CaiuAsync(doJoao);

        var aviso = Assert.Single(c.AvisosPro(c.Org));
        Assert.Contains("a mais", aviso);
        Assert.Contains("João Silva", aviso);
        Assert.Contains($"devolver: {decimal.Parse(aDevolver):C}", aviso);
    }

    // O organizador já tinha marcado "a dupla pagou" e mesmo assim o Pix entrou.
    [Fact]
    public async Task Acertado_por_fora_e_pago_pelo_app_tambem_e_a_mais()
    {
        var c = Montar();
        var fatura = c.Fatura(c.Joao, 125m);
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(false);
        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id, c.Servico).AlternarPagamentoDupla(c.Dupla.Id);

        await c.CaiuAsync(fatura);

        Assert.Contains($"devolver: {125m:C}", Assert.Single(c.AvisosPro(c.Org), a => a.Contains("a mais")));
    }

    // A inscrição saiu e o dinheiro entrou: era só uma linha no log. O Asaas manda CONFIRMED e RECEIVED.
    [Fact]
    public async Task Pago_depois_de_sair_avisa_uma_vez()
    {
        var c = Montar();
        var fatura = c.Fatura(c.Joao, 125m);
        c.Ctx.Duplas.Remove(c.Dupla);
        await c.Ctx.SaveChangesAsync();

        await c.CaiuAsync(fatura);
        await c.CaiuAsync(fatura);

        Assert.Contains($"devolver: {125m:C}", Assert.Single(c.AvisosPro(c.Org)));
    }

    [Fact]
    public async Task Pagamento_certo_nao_fala_em_devolver()
    {
        var c = Montar();
        await c.CaiuAsync(c.Fatura(c.Joao, 125m));
        await c.CaiuAsync(c.Fatura(c.Pedro, 125m));

        var avisos = c.AvisosPro(c.Org);
        Assert.Equal(2, avisos.Count);
        Assert.DoesNotContain(avisos, a => a.Contains("devolver"));
    }
}
