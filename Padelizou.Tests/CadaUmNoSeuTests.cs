using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using padelizou.Controllers;
using padelizou.Models;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// CADA UM MEXE NO QUE É SEU (25/12/2026) — a metade da Regra 0 que não tem gate mecânico: além de
// estar logado, a ação confere se aquilo é da pessoa. Um arquivo só porque a pergunta é uma só; as
// áreas são as que ficaram sem ela.
public class CadaUmNoSeuTests
{
    // ── A quadra é do clube que a tela administra ─────────────────────────────────────

    private static (DbPadelContext Ctx, ClubeGestaoController Controller) DoisClubes()
    {
        var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.AddRange(new Jogador { Id = 1, Nome = "Dona", Cpf = "1" }, new Jogador { Id = 2, Nome = "Outro", Cpf = "2" });
        ctx.Clubes.AddRange(new Clube { Id = 1, Nome = "Arena", DonoId = 1 }, new Clube { Id = 2, Nome = "Vizinho", DonoId = 2 });
        ctx.QuadrasClube.AddRange(
            new QuadraClube { Id = 1, ClubeId = 1, Nome = "Quadra 1", Ativa = true },
            new QuadraClube { Id = 2, ClubeId = 2, Nome = "Quadra do vizinho", Ativa = true });
        ctx.SaveChanges();

        return (ctx, Logado(new ClubeGestaoController(ctx, Substitute.For<IPushNotificationService>(),
            new ModuloDoBar(ctx, Options.Create(new BarSettings())), NullLogger<ClubeGestaoController>.Instance), 1));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    public async Task Bloquear_horario_so_em_quadra_do_proprio_clube(int quadraId, int gravadas)
    {
        var (ctx, controller) = DoisClubes();
        using var _ = ctx;

        var resposta = await controller.Bloquear(1, quadraId, DateTime.Today.AddDays(1).AddHours(19), 60, "Manutenção");

        Assert.Equal(gravadas, ctx.MarcacoesJogo.Count());
        if (gravadas == 0) Assert.IsType<NotFoundResult>(resposta);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 0)]
    public async Task Horario_fixo_so_em_quadra_do_proprio_clube(int quadraId, int gravadas)
    {
        var (ctx, controller) = DoisClubes();
        using var _ = ctx;

        var resposta = await controller.CriarMensalista(1, quadraId, jogadorId: 2, DateTime.Today.AddDays(1).AddHours(19), 60, semanas: 4);

        Assert.Equal(gravadas, ctx.MarcacoesJogo.Count());
        if (gravadas == 0) Assert.IsType<NotFoundResult>(resposta);
    }

    // ── A tela "solicitação enviada" é de quem marcou e de quem dá a aula ─────────────

    [Theory]
    [InlineData(1, true)]    // a professora
    [InlineData(2, true)]    // o aluno
    [InlineData(3, false)]
    public async Task Solicitacao_enviada_abre_pra_aluno_e_professor_da_aula(int quem, bool abre)
    {
        using var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.AddRange(
            new Jogador { Id = 1, Nome = "Professora", Cpf = "1", Celular = "51999990001", IsProfessor = true },
            new Jogador { Id = 2, Nome = "Aluno", Cpf = "2" }, new Jogador { Id = 3, Nome = "De fora", Cpf = "3" });
        ctx.LocaisAula.Add(new LocalAula { Id = 1, ProfessorId = 1, Nome = "Arena" });
        var serie = Guid.NewGuid();
        ctx.Aulas.AddRange(Enumerable.Range(1, 2).Select(i => new Aula
        {
            Id = i, ProfessorId = 1, AlunoId = 2, LocalAulaId = 1, RecorrenciaId = serie, Status = "Pendente",
            DataHora = DateTime.Today.AddDays(7 * i).AddHours(18), DuracaoMinutos = 60, TokenConfirmacao = Guid.NewGuid(),
        }));
        ctx.SaveChanges();

        var controller = TestInfra.NovoAulasController(ctx, quem);

        Assert.Equal(abre, await controller.SolicitacaoEnviada(1, null) is ViewResult);
        Assert.Equal(abre, await controller.SolicitacaoEnviada(1, serie) is ViewResult);
    }

    // ── O aparelho inscrito nos avisos ────────────────────────────────────────────────

    private static PushController Push(DbPadelContext ctx, int quem) =>
        Logado(new PushController(ctx, Options.Create(new VapidSettings())), quem);

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://web.push.apple.com/QOabc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://127.0.0.1/abc", false)]
    [InlineData("https://[::1]/abc", false)]
    [InlineData("https://localhost/abc", false)]
    [InlineData("https://db:5432/abc", false)]
    [InlineData("abc", false)]
    [InlineData("", false)]
    public async Task Inscricao_de_push_e_um_endereco_https_da_internet(string endereco, bool aceita)
    {
        using var ctx = TestInfra.NovoContexto();
        var resposta = await Push(ctx, 1).Subscribe(new SubscriptionDto(endereco, "chave", "segredo"));

        Assert.Equal(aceita ? 1 : 0, ctx.PushSubscriptionsJogador.Count());
        Assert.Equal(aceita, resposta is OkResult);
    }

    [Fact]
    public async Task Desinscrever_mexe_so_no_proprio_aparelho()
    {
        using var ctx = TestInfra.NovoContexto();
        var dto = new SubscriptionDto("https://fcm.googleapis.com/fcm/send/abc", "chave", "segredo");
        await Push(ctx, 1).Subscribe(dto);

        await Push(ctx, 2).Unsubscribe(dto);
        Assert.Single(ctx.PushSubscriptionsJogador);

        await Push(ctx, 1).Unsubscribe(dto);
        Assert.Empty(ctx.PushSubscriptionsJogador);
    }

    // ── A volta do Google é a da ida que ESTE navegador fez ───────────────────────────

    [Fact]
    public async Task Conexao_com_o_google_so_fecha_a_que_foi_aberta_aqui()
    {
        var google = Substitute.For<IGoogleCalendarService>();
        google.GetAuthorizationUrl(Arg.Any<string>()).Returns("https://accounts.google.com/x");
        var controller = Logado(new GoogleAuthController(google), 7);

        // Sem ter saído daqui, a volta não vale — nem com o número da própria conta.
        await controller.Callback("codigo", "7", null);
        await google.DidNotReceiveWithAnyArgs().ExchangeCodeAsync(default, default!);

        string? marca = null;
        google.GetAuthorizationUrl(Arg.Do<string>(m => marca = m)).Returns("https://accounts.google.com/x");
        controller.Conectar();
        Assert.True(marca is { Length: >= 32 } && marca != "7");

        await controller.Callback("codigo", marca, null);
        await google.Received(1).ExchangeCodeAsync(7, "codigo");

        // E cada ida vale uma volta só.
        await controller.Callback("outro", marca, null);
        await google.DidNotReceive().ExchangeCodeAsync(7, "outro");
    }

    // ── O dinheiro da casa pergunta ao banco, não ao crachá ───────────────────────────

    [Fact]
    public async Task Tela_de_dinheiro_do_sistema_le_o_banco()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, _) = TestInfra.MontarTorneio(ctx, qtdDuplas: 2, status: "Inscrições Abertas");
        torneio.FormaPagamento = "Externo";
        torneio.PrecoInscricao = 60m;
        // O crachá é de quando a pessoa entrou; no banco ela já não é raiz.
        var saiu = new Jogador { Nome = "Foi admin", Cpf = "99900000001" };
        var pagador = new Jogador { Nome = "Pagador", Cpf = "99900000002" };
        ctx.Jogadores.AddRange(saiu, pagador);
        ctx.SaveChanges();
        var pagamento = new Pagamento
        {
            JogadorId = pagador.Id, Tipo = PixDireto.TipoTaxaTorneio, Status = "Pendente", Valor = 100m,
            MetodoPagamento = PixDireto.Metodo, TorneioId = torneio.Id,
        };
        ctx.Pagamentos.Add(pagamento);
        ctx.SaveChanges();

        var torneios = Logado(TestInfra.NovoTorneiosController(ctx, saiu.Id), saiu.Id, comCrachaDeRaiz: true);
        Assert.IsType<ForbidResult>(await torneios.TaxaPlataforma(torneio.Id));
        Assert.IsType<ForbidResult>(await torneios.RegistrarNegociacaoTaxa(torneio.Id, "combinado"));
        Assert.Null(torneio.TaxaExternoNegociadaEm);

        var pagamentos = Logado(new PagamentosController(ctx, Options.Create(new AsaasSettings()),
            Substitute.For<IPagamentoInscricaoService>(), Substitute.For<IAsaasService>(),
            NullLogger<PagamentosController>.Instance), saiu.Id, comCrachaDeRaiz: true);
        Assert.IsType<NotFoundResult>(await pagamentos.Pix(pagamento.Id));
        Assert.IsType<NotFoundResult>(await pagamentos.PixQr(pagamento.Id));
    }

    // Trava a régua escrita em Services/PoderesNoSistema: o crachá ESCONDE, quem recusa lê o banco.
    [Fact]
    public void Nenhum_controller_decide_dinheiro_pelo_cracha()
    {
        var culpados = Directory.EnumerateFiles(Pasta("Controllers"), "*.cs")
            .Where(a => Regex.IsMatch(TestInfra.SemComentarios(File.ReadAllText(a)), @"PodeVerDinheiro\(\s*User\s*\)"))
            .Select(Path.GetFileName).ToList();

        Assert.True(culpados.Count == 0, "PodeVerDinheiro(User) em: " + string.Join(", ", culpados));
    }

    internal static string Pasta(string dentro)
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta != null && !Directory.Exists(Path.Combine(pasta.FullName, "Padelizou", dentro))) pasta = pasta.Parent;
        return Path.Combine(pasta?.FullName ?? throw new DirectoryNotFoundException(dentro), "Padelizou", dentro);
    }

    private static T Logado<T>(T controller, int quem, bool comCrachaDeRaiz = false) where T : Controller
    {
        var credenciais = new List<Claim> { new(ClaimTypes.NameIdentifier, quem.ToString()) };
        if (comCrachaDeRaiz) credenciais.AddRange([new("IsAdmin", "true"), new("IsAdminRaiz", "true")]);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(credenciais, "Teste")) },
        };
        controller.TempData = new TempDataDictionary(controller.HttpContext, Substitute.For<ITempDataProvider>());
        controller.Url = TestInfra.UrlDeTeste();
        return controller;
    }
}
