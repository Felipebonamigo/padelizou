using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using padelizou.Controllers;
using padelizou.Models;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Tests;

// A RÉGUA DO CONTATO VALE EM TODA TELA QUE MOSTRA TELEFONE (25/12/2026).
//
// Services/ContatoDoJogador decide quem vê o telefone de quem desde 10/08/2026: perfil privado,
// pré-cadastro e conta excluída não mostram. O perfil e o aviso de jogo já perguntavam a ela; a
// busca de aluno, a lista do aviso publicado e os convites montavam o próprio link. Aqui cada
// uma dessas telas responde à mesma pergunta — e continua servindo pra quem pode ver.
public class ContatoSoPraQuemPodeTests
{
    private const int Eu = 1, Aberto = 2, Privado = 3, PreCadastro = 4, MeuAluno = 5;

    private static DbPadelContext Cenario()
    {
        var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.AddRange(
            new Jogador { Id = Eu, Nome = "Quem Pergunta", Cpf = "10000000001", SenhaHash = "x", IsProfessor = true },
            Pessoa(Aberto, "Marcos Aberto"),
            Pessoa(Privado, "Marcos Privado", j => j.PerfilPrivado = true),
            Pessoa(PreCadastro, "Marcos Recente", j => j.SenhaHash = null),
            Pessoa(MeuAluno, "Marcos Aluno", j => j.PerfilPrivado = true),
            Pessoa(6, "Marcos Saiu", j => j.ExcluidoEm = new DateTime(2026, 8, 1)));
        ctx.SaveChanges();
        return ctx;
    }

    private static Jogador Pessoa(int id, string nome, Action<Jogador>? ajuste = null)
    {
        var j = new Jogador
        {
            Id = id, Nome = nome, Cpf = $"2000000000{id}", Celular = $"5199999000{id}", SenhaHash = "x",
            NotificarWhatsApp = true, NotificarEmail = true, NotificarAvisoJogo = true, AceitaConvitesJogo = true,
        };
        ajuste?.Invoke(j);
        return j;
    }

    // ── A busca de aluno no cadastro ──────────────────────────────────────────────────

    [Fact]
    public async Task Busca_de_aluno_so_traz_o_telefone_de_quem_deixa_ver_ou_ja_e_aluno()
    {
        using var ctx = Cenario();
        ctx.Aulas.Add(new Aula
        {
            ProfessorId = Eu, AlunoId = MeuAluno, LocalAulaId = 1, Status = "Confirmada",
            DataHora = new DateTime(2026, 12, 1, 18, 0, 0), DuracaoMinutos = 60, TokenConfirmacao = Guid.NewGuid(),
        });
        ctx.SaveChanges();

        var resposta = await TestInfra.NovoAulasController(ctx, Eu).BuscarAlunoNoSistema("marcos");

        var achados = JsonSerializer.SerializeToElement(Assert.IsType<JsonResult>(resposta).Value)
            .GetProperty("encontrados").EnumerateArray()
            .ToDictionary(a => a.GetProperty("alunoId").GetInt32(), a => a.GetProperty("celular").GetString());

        Assert.Equal("51999990002", achados[Aberto]);
        Assert.Equal("51999990005", achados[MeuAluno]);     // já dá aula pra essa pessoa
        Assert.Null(achados[Privado]);                      // aparece na busca, sem o número
        Assert.Null(achados[PreCadastro]);
        Assert.False(achados.ContainsKey(6), "conta excluída não aparece em busca nenhuma");
    }

    [Fact]
    public void Busca_de_aluno_tem_a_mesma_trava_de_repeticao_das_outras_consultas()
    {
        var acao = typeof(AulasController).GetMethod(nameof(AulasController.BuscarAlunoNoSistema));
        Assert.Equal(TravaDeEntrada.PoliticaConsultaLogada,
            acao?.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }

    // ── O aviso de jogo publicado ─────────────────────────────────────────────────────

    private static AvisosController Avisos(DbPadelContext ctx, int quem) =>
        Logado(new AvisosController(ctx, Substitute.For<IPushNotificationService>(), NullLogger<AvisosController>.Instance), quem);

    private static int NovoAviso(DbPadelContext ctx)
    {
        ctx.Clubes.Add(new Clube { Id = 1, Nome = "Arena" });
        ctx.CategoriasPadrao.Add(new CategoriaPadrao { Id = 1, Nome = "5ª Masculina", Codigo = "5M", Tipo = "Masculina" });
        ctx.AvisosJogo.Add(new AvisoJogo
        {
            Id = 1, CriadorId = Eu, ClubeId = 1, CategoriaPadraoId = 1, Status = "Ativo",
            DataHora = DateTime.Today.AddDays(2).AddHours(20),
        });
        ctx.SaveChanges();
        return 1;
    }

    [Fact]
    public async Task Aviso_publicado_so_oferece_o_whatsapp_de_quem_deixa_ver_o_contato()
    {
        using var ctx = Cenario();
        var controller = Avisos(ctx, Eu);

        Assert.IsType<ViewResult>(await controller.AvisoPublicado(NovoAviso(ctx)));

        var lista = (List<(string Nome, string Link)>)controller.ViewBag.JogadoresWhatsApp;
        Assert.Equal(new[] { "Marcos Aberto" }, lista.Select(l => l.Nome));
    }

    [Fact]
    public async Task Aviso_publicado_e_a_tela_de_quem_publicou()
    {
        using var ctx = Cenario();
        Assert.IsType<NotFoundResult>(await Avisos(ctx, Aberto).AvisoPublicado(NovoAviso(ctx)));
    }

    // ── Os convites ───────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Aberto, true)]
    [InlineData(Privado, false)]
    [InlineData(PreCadastro, false)]
    public async Task Convite_da_panelinha_segue_a_regua_do_contato(int convidado, bool comLink)
    {
        using var ctx = Cenario();
        ctx.GruposPrivados.Add(new GrupoPrivado
        {
            Id = 1, Nome = "Terças", CodigoConvite = "T1", AdministradorId = Eu, CategoriaPadraoId = 1,
            DiaSemanaFixo = 2, HorarioFixo = new TimeSpan(20, 0, 0),
        });
        ctx.JogadoresGrupo.Add(new JogadorGrupo { GrupoId = 1, JogadorId = Eu });
        ctx.SessoesGrupo.Add(new SessaoGrupo { Id = 1, GrupoId = 1, DataHora = DateTime.Today.AddDays(1).AddHours(20) });
        ctx.SaveChanges();

        var controller = Logado(new GruposController(ctx, Substitute.For<ISessaoGrupoService>(),
            Substitute.For<IPushNotificationService>(), NullLogger<GruposController>.Instance), Eu);
        await controller.ConvidarJogador(sessaoId: 1, jogadorId: convidado);

        Assert.Equal(comLink, controller.TempData.ContainsKey("WhatsAppLink"));
        // O convite é gravado dos dois jeitos: o WhatsApp é o recado, não o convite.
        Assert.Single(ctx.ConfirmacoesSessao, c => c.JogadorId == convidado);
        if (!comLink) Assert.DoesNotContain("não tem WhatsApp", (string?)controller.TempData["Sucesso"] ?? "");
    }

    [Theory]
    [InlineData(Aberto, true)]
    [InlineData(Privado, false)]
    public async Task Convite_da_quadra_marcada_segue_a_regua_do_contato(int convidado, bool comLink)
    {
        using var ctx = Cenario();
        ctx.Clubes.Add(new Clube { Id = 1, Nome = "Arena" });
        ctx.QuadrasClube.Add(new QuadraClube { Id = 1, ClubeId = 1, Nome = "Quadra 1", Ativa = true });
        ctx.MarcacoesJogo.Add(new MarcacaoJogo
        {
            Id = 1, ClubeId = 1, QuadraClubeId = 1, JogadorId = Eu, Status = "Confirmada",
            DataHora = DateTime.Today.AddDays(1).AddHours(19), DuracaoMinutos = 60,
        });
        ctx.SaveChanges();

        var controller = Logado(new MarcarJogoController(ctx, Substitute.For<IHorarioMarcacaoService>(),
            Substitute.For<IPagamentoInscricaoService>(),
            new PortaDoMarcarJogo(ctx, Options.Create(new MarcarJogoSettings { Habilitado = true }))), Eu);
        await controller.GerarConvite(marcacaoId: 1, jogadorId: convidado, categoriaId: null, cidadeId: null);

        Assert.Equal(comLink, controller.TempData.ContainsKey("WhatsAppLink"));
        // Sem o link, o botão não pode falhar calado: há um recado, e a tela pra onde ele volta mostra.
        Assert.Equal(!comLink, controller.TempData.ContainsKey("Erro"));
        Assert.Contains("@TempData[\"Erro\"]",
            File.ReadAllText(Path.Combine(CadaUmNoSeuTests.Pasta("Views"), "MarcarJogo", "Convidar.cshtml")));
    }

    // ── Procurar pelo documento é de quem entrou ──────────────────────────────────────

    [Fact]
    public async Task Procurar_por_cpf_precisa_de_conta()
    {
        using var ctx = Cenario();
        var cpf = (await ctx.Jogadores.FindAsync(Aberto))!.Cpf;

        static async Task<int> AchadosAsync(JogadoresController c, string termo) =>
            Assert.IsType<BuscaJogadoresVM>(Assert.IsType<ViewResult>(
                await c.Buscar(termo, null, null, null, null)).Model).Resultados.Count;

        Assert.Equal(0, await AchadosAsync(TestInfra.NovoJogadoresController(ctx), cpf));
        Assert.Equal(1, await AchadosAsync(TestInfra.NovoJogadoresController(ctx, Eu), cpf));
        // Pelo nome a busca continua pública, como sempre foi.
        Assert.True(await AchadosAsync(TestInfra.NovoJogadoresController(ctx), "marcos") > 1);
    }

    [Fact]
    public async Task Transferencias_por_cpf_precisa_de_conta()
    {
        using var ctx = Cenario();
        ctx.Times.Add(new Time { Id = 1, Nome = "Los Corneteiros" });
        ctx.TransferenciasDeTime.Add(new TransferenciaDeTime { JogadorId = Aberto, TimeNovoId = 1, Em = DateTime.Now });
        ctx.SaveChanges();
        var cpf = (await ctx.Jogadores.FindAsync(Aberto))!.Cpf;

        static async Task<int> AchadosAsync(TimesController c, string termo) =>
            Assert.IsType<TransferenciasVM>(Assert.IsType<ViewResult>(
                await c.Transferencias(null, null, termo)).Model).Movimentos.Count;

        var deFora = TestInfra.NovoTimesController(ctx, 0);
        deFora.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        Assert.Equal(0, await AchadosAsync(deFora, cpf));
        Assert.Equal(1, await AchadosAsync(TestInfra.NovoTimesController(ctx, Eu), cpf));
        Assert.Equal(1, await AchadosAsync(deFora, "marcos"));
    }

    [Fact]
    public async Task A_busca_do_organizador_nao_devolve_o_login()
    {
        using var ctx = Cenario();
        var resposta = await TestInfra.NovoTorneiosController(ctx, Eu).BuscarJogadorParaOrganizador("marcos");

        var campos = JsonSerializer.SerializeToElement(Assert.IsType<JsonResult>(resposta).Value)
            .EnumerateArray().First().EnumerateObject().Select(p => p.Name.ToLowerInvariant()).ToList();

        Assert.Contains("nome", campos);
        Assert.DoesNotContain("login", campos);
    }

    private static T Logado<T>(T controller, int quem) where T : Controller
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, quem.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new TempDataDictionary(controller.HttpContext, Substitute.For<ITempDataProvider>());
        controller.Url = TestInfra.UrlDeTeste();
        return controller;
    }
}
