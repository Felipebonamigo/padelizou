using System.Security.Claims;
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

namespace Padelizou.Tests;

// PAGAMENTO QUE CHEGA TARDE (parte 4 do desenho do dinheiro, 28/12/2026).
//
// No torneio que cobra na inscrição, a dupla nasce quando o dinheiro cai. Caindo com o torneio fechado ou
// sorteado, a pessoa lia "inscrição confirmada" e não estava na chave; pagando duas faturas, entrava duas
// vezes. E a vaga aberta numa categoria não chamava a fila das outras quando o limite é do torneio.
public class PagamentoAtrasadoTests
{
    private sealed class Cena
    {
        public required DbPadelContext Ctx;
        public required Torneio Torneio;
        public required Categoria Categoria;
        public required Jogador Joao, Pedro, Org;
        public IAsaasService Asaas = Substitute.For<IAsaasService>();
        public IPushNotificationService Push = Substitute.For<IPushNotificationService>();
        public PagamentoInscricaoService Servico = null!;
        private int _n;

        public Pagamento Cobranca(bool americano = false, int? quemInscreveu = null, string status = "Pendente")
        {
            var p = new Pagamento
            {
                Tipo = americano ? "TorneioAmericano" : "TorneioDupla", TorneioId = Torneio.Id, JogadorId = Joao.Id, RecebedorId = Org.Id,
                Valor = 250m, ValorRepasse = 250m, Status = status, AsaasPaymentId = $"pay_{++_n}", InvoiceUrl = "https://gateway/x",
                DadosInscricao = JsonSerializer.Serialize(new DadosInscricaoTorneio(Torneio.Id, Categoria.Id, Joao.Id,
                    americano ? null : Pedro.Id, false, false, false, false, InscritoPorId: quemInscreveu ?? Joao.Id)),
            };
            Ctx.Pagamentos.Add(p);
            Ctx.SaveChanges();
            return p;
        }

        public async Task WebhookAsync(Pagamento p, string evento)
        {
            var c = Controller(0);
            c.Request.Headers["asaas-access-token"] = "t";
            c.Request.Body = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { @event = evento, payment = new { id = p.AsaasPaymentId } }));
            Assert.IsType<OkResult>(await c.Webhook());
        }

        public PagamentosController Controller(int logadoId)
        {
            var c = new PagamentosController(Ctx, Options.Create(new AsaasSettings { WebhookToken = "t" }), Servico, Asaas,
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
            c.TempData = new TempDataDictionary(c.HttpContext, Substitute.For<ITempDataProvider>());
            return c;
        }

        public List<string> AvisosPro(Jogador quem) => Push.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IPushNotificationService.EnviarParaJogadorAsync) && (int)c.GetArguments()[0]! == quem.Id)
            .Select(c => $"{c.GetArguments()[1]}: {c.GetArguments()[2]}").ToList();

        public Jogador NovoJogador(string nome)
        {
            var j = new Jogador { Nome = nome, Cpf = (90000000000 + ++_n).ToString() };
            Ctx.Jogadores.Add(j);
            Ctx.SaveChanges();
            return j;
        }

        public Categoria NovaCategoria(string nome, int? limite = null)
        {
            var c = new Categoria { Nome = nome, Codigo = nome, TorneioId = Torneio.Id, LimiteDuplas = limite };
            Ctx.Categorias.Add(c);
            Ctx.SaveChanges();
            return c;
        }

        public Dupla NovaDupla(Categoria categoria, bool espera = false)
        {
            var d = new Dupla { CategoriaId = categoria.Id, Jogador1Id = NovoJogador("A").Id, Jogador2Id = NovoJogador("B").Id,
                EmListaDeEspera = espera, Codigo = "D" };
            Ctx.Duplas.Add(d);
            Ctx.SaveChanges();
            return d;
        }

        public void Jogo(Categoria categoria)
        {
            var (a, b) = (NovaDupla(categoria), NovaDupla(categoria));
            Ctx.Partidas.Add(new Partida { TorneioId = Torneio.Id, CategoriaId = categoria.Id, Dupla1Id = a.Id, Dupla2Id = b.Id, Codigo = "J1", Fase = "Grupos", Status = "Agendada" });
            Ctx.SaveChanges();
        }
    }

    private static Cena Montar(string status = "Inscrições Abertas")
    {
        var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: status);
        torneio.PrecoInscricao = 125m;
        torneio.FormaPagamento = FormaDePagamentoDoTorneio.TodasAsFormas;
        torneio.PagamentoObrigatorioNaInscricao = true;
        var joao = new Jogador { Nome = "João Silva", Cpf = "11144477735" };
        var pedro = new Jogador { Nome = "Pedro Souza", Cpf = "22255588846" };
        ctx.Jogadores.AddRange(joao, pedro);
        ctx.SaveChanges();

        var c = new Cena { Ctx = ctx, Torneio = torneio, Categoria = categoria, Joao = joao, Pedro = pedro, Org = org };
        c.Asaas.Configurado.Returns(true);
        c.Asaas.EstornarAsync(default!, default, default).ReturnsForAnyArgs(true);
        c.Asaas.ObterPixAsync(default!).ReturnsForAnyArgs(Task.FromResult<PixDaCobranca?>(new PixDaCobranca("copia")));
        c.Servico = new PagamentoInscricaoService(ctx, c.Asaas, Options.Create(new AsaasSettings()),
            NullLogger<PagamentoInscricaoService>.Instance, c.Push, Options.Create(new TaxasExibicao()), Options.Create(new PlanoProfessorSettings()));
        return c;
    }

    // ── não dá mais pra entrar ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData("fechado")]
    [InlineData("cancelado")]
    [InlineData("finalizado")]
    [InlineData("chave da categoria saiu")]
    [InlineData("americano fechado")]
    public async Task Nao_inscreve_e_deixa_pra_devolver(string caso)
    {
        var c = Montar();
        switch (caso)
        {
            case "fechado" or "americano fechado": c.Torneio.Status = PortaDaInscricao.Fechada; break;
            case "cancelado": c.Torneio.Status = CancelamentoDoTorneio.Status; c.Torneio.CanceladoEm = DateTime.Now; break;
            case "finalizado": c.Torneio.Status = "Finalizado"; break;
            case "chave da categoria saiu": c.Jogo(c.Categoria); break;
        }
        await c.Ctx.SaveChangesAsync();
        var antes = await c.Ctx.Duplas.CountAsync();
        var p = c.Cobranca(americano: caso == "americano fechado");

        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");

        Assert.Equal(antes, await c.Ctx.Duplas.CountAsync());
        Assert.False(await c.Ctx.InscricoesAmericanas.AnyAsync());
        Assert.Equal("AguardandoEstorno", p.Status);
        Assert.Null(p.ReferenciaId);

        var praEle = Assert.Single(c.AvisosPro(c.Joao));
        Assert.Contains("devol", praEle);
        Assert.DoesNotContain("confirmada", praEle);
        var praQuemRecebe = Assert.Single(c.AvisosPro(c.Org));
        Assert.Contains("João Silva", praQuemRecebe);
        Assert.Contains($"{250m:C}", praQuemRecebe);
        Assert.Contains("devol", praQuemRecebe, StringComparison.OrdinalIgnoreCase);
    }

    // O Asaas manda CONFIRMED e RECEIVED: o segundo não pode virar "pago" de novo nem avisar duas vezes.
    [Fact]
    public async Task O_segundo_aviso_do_Asaas_nao_mexe()
    {
        var c = Montar(PortaDaInscricao.Fechada);
        var p = c.Cobranca();

        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");
        await c.WebhookAsync(p, "PAYMENT_RECEIVED");

        Assert.Equal("AguardandoEstorno", p.Status);
        Assert.Single(c.AvisosPro(c.Org));
    }

    [Fact]
    public async Task Aviso_repetido_depois_de_devolver_nao_volta_a_pedir_devolucao()
    {
        var c = Montar(PortaDaInscricao.Fechada);
        var p = c.Cobranca();
        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");
        await c.Controller(c.Org.Id).Estornar(p.Id, null, tudo: true);
        Assert.Equal("Estornado", p.Status);

        await c.WebhookAsync(p, "PAYMENT_RECEIVED");
        await c.WebhookAsync(p, "PAYMENT_REFUNDED");

        Assert.Equal("Estornado", p.Status);
        Assert.Single(c.AvisosPro(c.Org));
    }

    // Duas faturas da mesma dupla, ou cada um abriu a sua: a segunda não vira uma inscrição repetida.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pago_duas_vezes_inscreve_uma(bool americano)
    {
        var c = Montar();
        var (primeira, segunda) = (c.Cobranca(americano), c.Cobranca(americano));

        await c.WebhookAsync(primeira, "PAYMENT_CONFIRMED");
        await c.WebhookAsync(primeira, "PAYMENT_RECEIVED");
        await c.WebhookAsync(segunda, "PAYMENT_CONFIRMED");

        Assert.Equal(1, await c.Ctx.Duplas.CountAsync() + await c.Ctx.InscricoesAmericanas.CountAsync());
        Assert.Equal(("Confirmado", "AguardandoEstorno"), (primeira.Status, segunda.Status));
        // Devolver a segunda não pode levar junto a inscrição da primeira.
        await c.Controller(c.Org.Id).Estornar(segunda.Id, null, tudo: true);
        await c.WebhookAsync(segunda, "PAYMENT_REFUNDED");
        Assert.Equal(1, await c.Ctx.Duplas.CountAsync() + await c.Ctx.InscricoesAmericanas.CountAsync());
    }

    [Fact]
    public async Task Uma_categoria_por_jogador_vale_tambem_na_hora_do_dinheiro()
    {
        var c = Montar();
        c.Torneio.PermiteMultiplasCategorias = false;
        var outra = c.NovaCategoria("Outra");
        c.Ctx.Duplas.Add(new Dupla { CategoriaId = outra.Id, Jogador1Id = c.Pedro.Id, Codigo = "X" });
        await c.Ctx.SaveChangesAsync();
        var p = c.Cobranca();

        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");

        Assert.Equal("AguardandoEstorno", p.Status);
    }

    [Fact]
    public async Task O_Financeiro_do_torneio_mostra_o_que_falta_devolver()
    {
        var c = Montar(PortaDaInscricao.Fechada);
        await c.WebhookAsync(c.Cobranca(), "PAYMENT_CONFIRMED");

        var tela = Assert.IsType<ViewResult>(await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id, c.Servico).Financeiro(c.Torneio.Id));
        var vm = Assert.IsType<Padelizou.ViewModels.FinanceiroTorneioVM>(tela.Model);

        Assert.Equal((250m, 0m), (vm.ADevolver, vm.Arrecadado));
    }

    // No celular o botão ficava no fim de uma tabela que rola pro lado. E dívida não some com o filtro.
    [Fact]
    public async Task Pagamentos_mostra_o_que_devolver_seja_qual_for_o_periodo()
    {
        var c = Montar(PortaDaInscricao.Fechada);
        var p = c.Cobranca();
        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");
        p.CriadoEm = DateTime.Now.AddYears(-3);
        p.ConfirmadoEm = DateTime.Now.AddYears(-3);
        await c.Ctx.SaveChangesAsync();

        async Task<Padelizou.ViewModels.ExtratoFinanceiroVM> Tela(Jogador quem) =>
            Assert.IsType<Padelizou.ViewModels.ExtratoFinanceiroVM>(Assert.IsType<ViewResult>(await c.Controller(quem.Id).Meus("mes")).Model);

        Assert.Equal(p.Id, Assert.Single((await Tela(c.Org)).ADevolver).Id);
        Assert.Empty((await Tela(c.Joao)).ADevolver);
    }

    // ── continua entrando ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Em_dia_entra_como_sempre()
    {
        var c = Montar();
        c.Jogo(c.NovaCategoria("Outra que já saiu"));
        var p = c.Cobranca();

        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");

        Assert.Equal("Confirmado", p.Status);
        Assert.True((await c.Ctx.Duplas.SingleAsync(d => d.CategoriaId == c.Categoria.Id)).Pago);
        Assert.Contains("confirmada", Assert.Single(c.AvisosPro(c.Joao)));
    }

    // Quem organiza inscreve com as inscrições encerradas, até o sorteio (pedido do Felipe, 02/12/2026).
    [Theory]
    [InlineData(false, "Confirmado")]
    [InlineData(true, "AguardandoEstorno")]
    public async Task Posta_pelo_organizador_depois_de_fechar_entra_ate_o_sorteio(bool sorteou, string esperado)
    {
        var c = Montar(PortaDaInscricao.Fechada);
        if (sorteou) c.Jogo(c.Categoria);
        var p = c.Cobranca(quemInscreveu: c.Org.Id);

        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");

        Assert.Equal(esperado, p.Status);
    }

    // Quem ainda não pagou nem deve ver o Pix de uma inscrição que não vai acontecer.
    [Theory]
    [InlineData("Inscrições Abertas", true)]
    [InlineData("Chaves em Sorteio", false)]
    public async Task Fatura_de_inscricao_que_nao_cabe_mais_nao_mostra_Pix(string status, bool mostra)
    {
        var c = Montar(status);
        var p = c.Cobranca();

        var tela = await c.Controller(c.Joao.Id).Fatura(p.Id);

        Assert.Equal(mostra, tela is ViewResult);
        await c.Asaas.ReceivedWithAnyArgs(mostra ? 1 : 0).ObterPixAsync(default!);
    }

    // ── a fila, quando o limite é do torneio inteiro ─────────────────────────────────────

    [Fact]
    public async Task Vaga_numa_categoria_chama_a_fila_da_outra()
    {
        var c = Montar();
        c.Torneio.LimiteDuplasTotal = 2;
        var (a, b) = (c.Categoria, c.NovaCategoria("B"));
        var sai = c.NovaDupla(a);
        c.NovaDupla(b);
        var (espera1, espera2) = (c.NovaDupla(b, espera: true), c.NovaDupla(b, espera: true));
        await c.Ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(c.Ctx, sai.Jogador1Id, c.Servico).Desistir(sai.Id, EscolhaDeQuemSai.ADuplaInteira);

        Assert.Equal((false, true), (espera1.EmListaDeEspera, espera2.EmListaDeEspera));
    }

    [Theory]
    [InlineData("a categoria da fila está cheia")]
    [InlineData("a chave dela já saiu")]
    [InlineData("o limite não é do torneio")]
    public async Task Fila_da_outra_categoria_nao_anda_se_ela_nao_pode_receber(string caso)
    {
        var c = Montar();
        var b = c.NovaCategoria("B", limite: caso.StartsWith("a categoria") ? 1 : null);
        var sai = c.NovaDupla(c.Categoria);
        if (caso.StartsWith("a chave")) c.Jogo(b); else c.NovaDupla(b);
        var espera = c.NovaDupla(b, espera: true);
        if (!caso.StartsWith("o limite")) c.Torneio.LimiteDuplasTotal = await c.Ctx.Duplas.CountAsync(d => !d.EmListaDeEspera);
        await c.Ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(c.Ctx, sai.Jogador1Id, c.Servico).Desistir(sai.Id, EscolhaDeQuemSai.ADuplaInteira);

        Assert.True(espera.EmListaDeEspera);
    }

    [Fact]
    public async Task A_propria_categoria_vem_antes()
    {
        var c = Montar();
        c.Torneio.LimiteDuplasTotal = 1;
        var b = c.NovaCategoria("B");
        var sai = c.NovaDupla(c.Categoria);
        var daOutra = c.NovaDupla(b, espera: true);
        var daMesma = c.NovaDupla(c.Categoria, espera: true);
        await c.Ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(c.Ctx, sai.Jogador1Id, c.Servico).Desistir(sai.Id, EscolhaDeQuemSai.ADuplaInteira);

        Assert.Equal((true, false), (daOutra.EmListaDeEspera, daMesma.EmListaDeEspera));
    }

    // Mudar de categoria não abre vaga no torneio: chamar alguém passaria do limite.
    [Fact]
    public async Task Trocar_de_categoria_nao_passa_do_limite_do_torneio()
    {
        var c = Montar();
        c.Torneio.LimiteDuplasTotal = 1;
        var b = c.NovaCategoria("B");
        var muda = c.NovaDupla(c.Categoria);
        var espera = c.NovaDupla(c.Categoria, espera: true);
        await c.Ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id, c.Servico).TrocarCategoriaDupla(muda.Id, b.Id);

        Assert.Equal(b.Id, muda.CategoriaId);
        Assert.True(espera.EmListaDeEspera);
    }

    // O mesmo pela devolução do dinheiro, que tem a sua própria chamada da fila.
    [Fact]
    public async Task Estorno_tambem_chama_a_fila_da_outra()
    {
        var c = Montar();
        c.Torneio.LimiteDuplasTotal = 1;
        await c.Ctx.SaveChangesAsync();
        var p = c.Cobranca();
        await c.WebhookAsync(p, "PAYMENT_CONFIRMED");
        var espera = c.NovaDupla(c.NovaCategoria("B"), espera: true);

        await c.WebhookAsync(p, "PAYMENT_REFUNDED");

        Assert.False(espera.EmListaDeEspera);
        Assert.Contains("Abriu vaga", Assert.Single(c.AvisosPro(c.Ctx.Jogadores.Find(espera.Jogador1Id)!)));
    }

    // "Remover quem não pagou" tirava três do Americano e chamava um só.
    [Fact]
    public async Task Tres_que_saem_do_Americano_chamam_tres()
    {
        var c = Montar();
        c.Categoria.LimiteDuplas = 3;
        InscricaoAmericana Nova(bool espera)
        {
            var i = new InscricaoAmericana { CategoriaId = c.Categoria.Id, JogadorId = c.NovoJogador("X").Id, EmListaDeEspera = espera };
            c.Ctx.InscricoesAmericanas.Add(i);
            c.Ctx.SaveChanges();
            return i;
        }
        var saem = new[] { Nova(false), Nova(false), Nova(false) };
        var esperam = new[] { Nova(true), Nova(true), Nova(true) };

        await TestInfra.NovoTorneiosController(c.Ctx, c.Org.Id, c.Servico).RemoverNaoPagos(c.Torneio.Id, [], saem.Select(i => i.Id).ToArray());

        Assert.All(esperam, i => Assert.False(i.EmListaDeEspera));
    }
}
