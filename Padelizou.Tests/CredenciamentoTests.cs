using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Padelizou.Controllers;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;

namespace Padelizou.Tests;

// CREDENCIADOS (Felipe, 10/12/2026 — ver CREDENCIADOS.md). Um grupo de jogadores avaliados um
// a um; quem decide quem entra é o AVALIADOR do grupo. Só o admin nomeia avaliador, e o admin
// tem o poder de avaliador em todo grupo.
//
// O que estes testes travam é a régua de autorização: um avaliador que aprovasse no grupo dos
// outros, ou um jogador que se aprovasse sozinho, tornaria o selo sem valor.
public class CredenciamentoTests
{
    private const int Admin = 1, Avaliador = 2, Jogador = 3, Outro = 4, AvaliadorDeOutroGrupo = 5;
    private const int Grupo = 10, OutroGrupo = 11;

    private static DbPadelContext Base()
    {
        var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.AddRange(
            new Jogador { Id = Admin, Nome = "Felipe", Cpf = "1", IsAdminRaiz = true },
            new Jogador { Id = Avaliador, Nome = "Avaliador", Cpf = "2" },
            new Jogador { Id = Jogador, Nome = "Jogador", Cpf = "3" },
            new Jogador { Id = Outro, Nome = "Outro", Cpf = "4" },
            new Jogador { Id = AvaliadorDeOutroGrupo, Nome = "Avaliador B", Cpf = "5" });
        ctx.GruposDeCredenciados.AddRange(
            new GrupoDeCredenciados { Id = Grupo, Nome = "Credenciados da 2ª Masculina" },
            new GrupoDeCredenciados { Id = OutroGrupo, Nome = "Credenciados da 3ª Masculina" });
        ctx.AvaliadoresDosCredenciados.AddRange(
            new AvaliadorDosCredenciados { GrupoId = Grupo, JogadorId = Avaliador, NomeadoEm = DateTime.Now },
            new AvaliadorDosCredenciados { GrupoId = OutroGrupo, JogadorId = AvaliadorDeOutroGrupo, NomeadoEm = DateTime.Now });
        ctx.SaveChanges();
        return ctx;
    }

    private static (CredenciadosController c, IPushNotificationService push) Controlador(DbPadelContext ctx, int logado)
    {
        var push = Substitute.For<IPushNotificationService>();
        var c = new CredenciadosController(ctx, push);
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, logado.ToString()) }, "Teste")),
        };
        c.ControllerContext = new ControllerContext { HttpContext = http };
        c.TempData = new TempDataDictionary(http, Substitute.For<ITempDataProvider>());
        c.Url = Substitute.For<IUrlHelper>();
        return (c, push);
    }

    private static Credenciado? Linha(DbPadelContext ctx, int grupo, int jogador) =>
        ctx.Credenciados.AsNoTracking().SingleOrDefault(x => x.GrupoId == grupo && x.JogadorId == jogador);

    private static void Semear(DbPadelContext ctx, int jogador, string situacao, int grupo = Grupo)
    {
        ctx.Credenciados.Add(new Credenciado
        {
            GrupoId = grupo, JogadorId = jogador, Situacao = situacao, PedidoEm = DateTime.Now,
        });
        ctx.SaveChanges();
    }

    // ── A régua pura ──────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void Avalia_quem_e_admin_ou_avaliador_do_grupo(bool admin, bool avaliador, bool esperado) =>
        Assert.Equal(esperado, Credenciamento.PodeAvaliar(admin, avaliador));

    [Theory]
    [InlineData(null, true)]
    [InlineData(SituacaoDoCredenciado.Recusado, true)]
    [InlineData(SituacaoDoCredenciado.Removido, true)]
    [InlineData(SituacaoDoCredenciado.Pendente, false)]
    [InlineData(SituacaoDoCredenciado.Aprovado, false)]
    public void Pede_quem_nao_tem_pedido_aberto_nem_e_credenciado(string? situacao, bool pode) =>
        Assert.Equal(pode, Credenciamento.ProblemaParaPedir(situacao) == null);

    // O cartão "Pedir credenciamento" do perfil: mulher não vê o grupo da 2ª Masculina, e quem
    // não informou o sexo vê (não dá pra saber; o avaliador decide).
    [Theory]
    [InlineData("2ª Masculina", "Masculino", true)]
    [InlineData("2ª Masculina", "Feminino", false)]
    [InlineData("2ª Masculina", null, true)]
    [InlineData("2ª Feminina", "Masculino", false)]
    [InlineData(null, "Feminino", true)]
    public void Grupo_aparece_so_pro_sexo_da_categoria(string? categoria, string? sexo, bool aparece) =>
        Assert.Equal(aparece, Credenciamento.ServeParaOSexo(categoria, sexo));

    [Fact]
    public async Task EhAvaliador_vale_so_para_o_proprio_grupo_e_admin_vale_em_todos()
    {
        using var ctx = Base();

        Assert.True(await Credenciamento.EhAvaliadorAsync(ctx, Avaliador, Grupo));
        Assert.False(await Credenciamento.EhAvaliadorAsync(ctx, Avaliador, OutroGrupo));
        Assert.False(await Credenciamento.EhAvaliadorAsync(ctx, Jogador, Grupo));
        Assert.True(await Credenciamento.EhAvaliadorAsync(ctx, Admin, Grupo));
        Assert.True(await Credenciamento.EhAvaliadorAsync(ctx, Admin, OutroGrupo));
    }

    [Fact]
    public async Task Credenciado_e_so_quem_esta_aprovado()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Aprovado);
        Semear(ctx, Outro, SituacaoDoCredenciado.Pendente);

        Assert.True(await Credenciamento.EstaCredenciadoAsync(ctx, Jogador, Grupo));
        Assert.False(await Credenciamento.EstaCredenciadoAsync(ctx, Outro, Grupo));
        Assert.False(await Credenciamento.EstaCredenciadoAsync(ctx, Jogador, OutroGrupo));
    }

    // ── Pedir ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Jogador_pede_e_o_avaliador_e_avisado()
    {
        using var ctx = Base();
        var (c, push) = Controlador(ctx, Jogador);

        await c.Pedir(Grupo);

        var linha = Linha(ctx, Grupo, Jogador);
        Assert.NotNull(linha);
        Assert.Equal(SituacaoDoCredenciado.Pendente, linha!.Situacao);
        await push.Received().EnviarParaJogadorAsync(Avaliador, Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
        await push.DidNotReceive().EnviarParaJogadorAsync(AvaliadorDeOutroGrupo, Arg.Any<string>(),
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
    }

    [Fact]
    public async Task Pedir_duas_vezes_nao_duplica()
    {
        using var ctx = Base();
        await Controlador(ctx, Jogador).c.Pedir(Grupo);
        await Controlador(ctx, Jogador).c.Pedir(Grupo);

        Assert.Equal(1, ctx.Credenciados.Count(x => x.JogadorId == Jogador));
    }

    [Fact]
    public async Task Recusado_pode_pedir_de_novo()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Recusado);

        await Controlador(ctx, Jogador).c.Pedir(Grupo);

        Assert.Equal(SituacaoDoCredenciado.Pendente, Linha(ctx, Grupo, Jogador)!.Situacao);
        Assert.Equal(1, ctx.Credenciados.Count(x => x.JogadorId == Jogador));
    }

    [Fact]
    public async Task Nao_pede_em_grupo_desativado()
    {
        using var ctx = Base();
        ctx.GruposDeCredenciados.Find(Grupo)!.Ativo = false;
        ctx.SaveChanges();

        await Controlador(ctx, Jogador).c.Pedir(Grupo);

        Assert.Null(Linha(ctx, Grupo, Jogador));
    }

    // ── Aceitar / recusar ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Avaliador_aceita_e_o_jogador_e_avisado()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Pendente);
        var (c, push) = Controlador(ctx, Avaliador);

        await c.Aceitar(Grupo, Jogador);

        var linha = Linha(ctx, Grupo, Jogador)!;
        Assert.Equal(SituacaoDoCredenciado.Aprovado, linha.Situacao);
        Assert.Equal(Avaliador, linha.DecididoPorId);
        Assert.NotNull(linha.DecididoEm);
        await push.Received().EnviarParaJogadorAsync(Jogador, Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
    }

    [Fact]
    public async Task Admin_aceita_mesmo_sem_ser_avaliador_do_grupo()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Pendente);

        await Controlador(ctx, Admin).c.Aceitar(Grupo, Jogador);

        Assert.Equal(SituacaoDoCredenciado.Aprovado, Linha(ctx, Grupo, Jogador)!.Situacao);
    }

    [Fact]
    public async Task Jogador_nao_se_aprova_sozinho()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Pendente);

        var r = await Controlador(ctx, Jogador).c.Aceitar(Grupo, Jogador);

        Assert.IsType<ForbidResult>(r);
        Assert.Equal(SituacaoDoCredenciado.Pendente, Linha(ctx, Grupo, Jogador)!.Situacao);
    }

    [Fact]
    public async Task Avaliador_de_outro_grupo_nao_decide_aqui()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Pendente);

        var r = await Controlador(ctx, AvaliadorDeOutroGrupo).c.Aceitar(Grupo, Jogador);

        Assert.IsType<ForbidResult>(r);
        Assert.Equal(SituacaoDoCredenciado.Pendente, Linha(ctx, Grupo, Jogador)!.Situacao);
    }

    [Fact]
    public async Task Avaliador_recusa_com_motivo()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Pendente);

        await Controlador(ctx, Avaliador).c.Recusar(Grupo, Jogador, "Joga de 4ª");

        var linha = Linha(ctx, Grupo, Jogador)!;
        Assert.Equal(SituacaoDoCredenciado.Recusado, linha.Situacao);
        Assert.Equal("Joga de 4ª", linha.Motivo);
        Assert.Equal(Avaliador, linha.DecididoPorId);
    }

    [Fact]
    public async Task Nao_aceita_o_que_nao_esta_pendente()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Removido);

        await Controlador(ctx, Avaliador).c.Aceitar(Grupo, Jogador);

        Assert.Equal(SituacaoDoCredenciado.Removido, Linha(ctx, Grupo, Jogador)!.Situacao);
    }

    // ── Adicionar direto / remover ────────────────────────────────────────────────────────

    [Fact]
    public async Task Avaliador_adiciona_direto_sem_pedido()
    {
        using var ctx = Base();

        await Controlador(ctx, Avaliador).c.Adicionar(Grupo, Jogador);

        var linha = Linha(ctx, Grupo, Jogador)!;
        Assert.Equal(SituacaoDoCredenciado.Aprovado, linha.Situacao);
        Assert.Equal(Avaliador, linha.DecididoPorId);
    }

    [Fact]
    public async Task Adicionar_quem_foi_recusado_reaproveita_a_linha()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Recusado);

        await Controlador(ctx, Avaliador).c.Adicionar(Grupo, Jogador);

        Assert.Equal(SituacaoDoCredenciado.Aprovado, Linha(ctx, Grupo, Jogador)!.Situacao);
        Assert.Equal(1, ctx.Credenciados.Count(x => x.JogadorId == Jogador));
    }

    [Fact]
    public async Task Quem_nao_avalia_nao_adiciona()
    {
        using var ctx = Base();

        var r = await Controlador(ctx, Outro).c.Adicionar(Grupo, Jogador);

        Assert.IsType<ForbidResult>(r);
        Assert.Null(Linha(ctx, Grupo, Jogador));
    }

    [Fact]
    public async Task Avaliador_remove_credenciado()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Aprovado);

        await Controlador(ctx, Avaliador).c.Remover(Grupo, Jogador, null);

        Assert.Equal(SituacaoDoCredenciado.Removido, Linha(ctx, Grupo, Jogador)!.Situacao);
        Assert.False(await Credenciamento.EstaCredenciadoAsync(ctx, Jogador, Grupo));
    }

    [Fact]
    public async Task Quem_nao_avalia_nao_remove()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Aprovado);

        var r = await Controlador(ctx, AvaliadorDeOutroGrupo).c.Remover(Grupo, Jogador, null);

        Assert.IsType<ForbidResult>(r);
        Assert.Equal(SituacaoDoCredenciado.Aprovado, Linha(ctx, Grupo, Jogador)!.Situacao);
    }

    // ── Avaliadores e grupos: só o admin ──────────────────────────────────────────────────

    [Fact]
    public async Task Admin_nomeia_avaliador()
    {
        using var ctx = Base();

        await Controlador(ctx, Admin).c.NomearAvaliador(Grupo, Outro);

        Assert.True(await Credenciamento.EhAvaliadorAsync(ctx, Outro, Grupo));
        Assert.Equal(Admin, ctx.AvaliadoresDosCredenciados.Single(a => a.JogadorId == Outro).NomeadoPorId);
    }

    [Fact]
    public async Task Nomear_duas_vezes_nao_duplica()
    {
        using var ctx = Base();

        await Controlador(ctx, Admin).c.NomearAvaliador(Grupo, Avaliador);

        Assert.Equal(1, ctx.AvaliadoresDosCredenciados.Count(a => a.GrupoId == Grupo && a.JogadorId == Avaliador));
    }

    [Fact]
    public async Task Avaliador_nao_nomeia_outro_avaliador()
    {
        using var ctx = Base();

        var r = await Controlador(ctx, Avaliador).c.NomearAvaliador(Grupo, Outro);

        Assert.IsType<ForbidResult>(r);
        Assert.False(await Credenciamento.EhAvaliadorAsync(ctx, Outro, Grupo));
    }

    [Fact]
    public async Task Admin_tira_avaliador_e_avaliador_nao_tira()
    {
        using var ctx = Base();

        var r = await Controlador(ctx, Avaliador).c.TirarAvaliador(Grupo, Avaliador);
        Assert.IsType<ForbidResult>(r);
        Assert.True(await Credenciamento.EhAvaliadorAsync(ctx, Avaliador, Grupo));

        await Controlador(ctx, Admin).c.TirarAvaliador(Grupo, Avaliador);
        Assert.False(await Credenciamento.EhAvaliadorAsync(ctx, Avaliador, Grupo));
    }

    [Fact]
    public async Task So_admin_cria_grupo()
    {
        using var ctx = Base();

        var r = await Controlador(ctx, Avaliador).c.CriarGrupo("Credenciados da 2ª Feminina", null);
        Assert.IsType<ForbidResult>(r);
        Assert.Equal(2, ctx.GruposDeCredenciados.Count());

        await Controlador(ctx, Admin).c.CriarGrupo("Credenciados da 2ª Feminina", null);
        Assert.Equal(3, ctx.GruposDeCredenciados.Count());
    }

    // ── O painel ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Painel_nao_abre_pra_quem_nao_avalia()
    {
        using var ctx = Base();

        var r = await Controlador(ctx, Jogador).c.Painel(Grupo);

        Assert.IsType<ForbidResult>(r);
    }

    [Fact]
    public async Task Painel_mostra_pendentes_e_credenciados_do_grupo()
    {
        using var ctx = Base();
        Semear(ctx, Jogador, SituacaoDoCredenciado.Pendente);
        Semear(ctx, Outro, SituacaoDoCredenciado.Aprovado);
        Semear(ctx, AvaliadorDeOutroGrupo, SituacaoDoCredenciado.Pendente, OutroGrupo);

        var r = await Controlador(ctx, Avaliador).c.Painel(Grupo);

        var vm = Assert.IsType<PainelDosCredenciadosVM>(Assert.IsType<ViewResult>(r).Model);
        Assert.Equal(new[] { Jogador }, vm.Pendentes.Select(p => p.JogadorId));
        Assert.Equal(new[] { Outro }, vm.Credenciados.Select(p => p.JogadorId));
    }
}
