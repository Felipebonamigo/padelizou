using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Padelizou.Controllers;
using padelizou.Controllers;   // AuthController ficou no namespace legado, em minúsculo
using Padelizou.Models;
using Padelizou.Services;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace Padelizou.Tests;

// Infra compartilhada: banco EF InMemory novo por teste + montagem de cenário de torneio.
public static class TestInfra
{
    public static DbPadelContext NovoContexto()
    {
        var options = new DbContextOptionsBuilder<DbPadelContext>()
            .UseInMemoryDatabase("padelizou_teste_" + Guid.NewGuid())
            .Options;
        return new DbPadelContext(options);
    }

    // Autenticação dublada no HttpContext. Sem ela, `HttpContext.SignInAsync` estoura em
    // `ArgumentNullException: provider` — e é ele que fecha o caminho FELIZ do cadastro e da
    // edição de perfil, os dois lugares onde o dado realmente vai pro banco. Enquanto isto não
    // existia, só dava pra testar as RECUSAS: metade do que importa ficava sem teste.
    private static IServiceProvider ServicosDeAutenticacaoDublados()
    {
        var autenticacao = Substitute.For<Microsoft.AspNetCore.Authentication.IAuthenticationService>();
        autenticacao.SignInAsync(Arg.Any<HttpContext>(), Arg.Any<string?>(), Arg.Any<ClaimsPrincipal>(),
            Arg.Any<Microsoft.AspNetCore.Authentication.AuthenticationProperties?>())
            .Returns(Task.CompletedTask);
        autenticacao.SignOutAsync(Arg.Any<HttpContext>(), Arg.Any<string?>(),
            Arg.Any<Microsoft.AspNetCore.Authentication.AuthenticationProperties?>())
            .Returns(Task.CompletedTask);

        var servicos = new ServiceCollection();
        servicos.AddSingleton(autenticacao);
        return servicos.BuildServiceProvider();
    }

    // AuthController pronto pra testar cadastro e edição de perfil, do começo ao fim — o
    // SignInAsync do final feliz roda contra o dublê acima.
    //
    // `email` fica aberto porque na recuperação de senha o e-mail não é acessório: "mandou o
    // link" e "não mandou nada" são desfechos DIFERENTES que terminam na mesma tela, e sem
    // enxergar o dublê o teste não distingue os dois.
    public static AuthController NovoAuthController(DbPadelContext ctx, int usuarioLogadoId = 0,
        TravaDeEntrada? trava = null, IConsultaDeCep? cep = null, IEmailService? email = null,
        PorteiroDaEntrada? porteiroDaEntrada = null)
    {
        var controller = new AuthController(
            ctx,
            Substitute.For<IWebHostEnvironment>(),
            new Microsoft.AspNetCore.Identity.PasswordHasher<Jogador>(),
            new EstatisticasService(ctx),
            email ?? Substitute.For<IEmailService>(),
            NullLogger<AuthController>.Instance,
            Microsoft.Extensions.Options.Options.Create(new SuporteSettings()),
            trava ?? new TravaDeEntrada(),
            cep ?? CepQueNaoResponde(),
            porteiroDaEntrada ?? PorteiroDeTeste.Entrada());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
                RequestServices = ServicosDeAutenticacaoDublados(),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        // Sem isto, `Url.Action` no meio da ação vai atrás do IUrlHelperFactory no provedor —
        // que não existe aqui. Mesmo motivo do JogadoresController logo abaixo.
        controller.Url = UrlDeTeste();
        return controller;
    }

    // Consulta de CEP que se comporta como o ViaCEP fora do ar. É o dublê PADRÃO de propósito:
    // teste nenhum deste projeto deve sair batendo em serviço da internet, e "não consultado"
    // é o desfecho que não muda nada no que estava sendo testado.
    //
    // ⚠️ Sem isto o `Substitute.For<IConsultaDeCep>()` cru devolveria null no lugar do
    // resultado, e toda gravação de perfil estouraria em NullReference — a falha apareceria
    // longe daqui, em testes que não têm nada a ver com CEP.
    public static IConsultaDeCep CepQueNaoResponde()
    {
        var cep = Substitute.For<IConsultaDeCep>();
        cep.BuscarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ConsultaDeCepResultado.NaoConsultado));
        return cep;
    }

    // Consulta de CEP que devolve sempre o mesmo endereço, pra testar o caminho feliz.
    public static IConsultaDeCep CepQueResponde(EnderecoDoCep endereco)
    {
        var cep = Substitute.For<IConsultaDeCep>();
        cep.BuscarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ConsultaDeCepResultado.Achou(endereco)));
        return cep;
    }

    // Consulta de CEP que diz "esse CEP não existe".
    public static IConsultaDeCep CepInexistente()
    {
        var cep = Substitute.For<IConsultaDeCep>();
        cep.BuscarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ConsultaDeCepResultado.NaoExiste));
        return cep;
    }

    // JogadoresController: perfil, elogio, comentário, seguir e a rede.
    //
    // Mesma razão do PartidasController abaixo — quatro arquivos de teste montavam este
    // construtor à mão, e injetar o push (pros avisos de elogio/comentário/seguidor) quebrou
    // os quatro de uma vez. Agora o próximo parâmetro se resolve aqui.
    public static JogadoresController NovoJogadoresController(
        DbPadelContext ctx, int? usuarioLogadoId = null, IPushNotificationService? push = null)
    {
        // O ranking do parceiro saiu daqui em 08/08/2026 (o perfil não mostra mais a posição
        // da pessoa lá), então esta tela não depende mais daquele serviço.
        var controller = new JogadoresController(
            ctx,
            new EstatisticasService(ctx),
            push ?? Substitute.For<IPushNotificationService>());

        var user = usuarioLogadoId == null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.Value.ToString()) }, "Teste"));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        controller.Url = UrlDeTeste();
        return controller;
    }

    // PartidasController com os serviços de borda dublados. Fica aqui, e não repetido em
    // cada arquivo de teste, porque toda vez que o construtor ganha uma dependência os
    // testes quebram em vários lugares ao mesmo tempo — foi o que aconteceu ao injetar push.
    // O encerramento de partida (Padelímetro, robôs de chaveamento, avisos) é o MESMO objeto
    // pras duas telas — de verdade, não dublê: os testes que rodam o torneio inteiro só provam
    // alguma coisa se o que roda aqui for o que roda em produção.
    public static VarreduraDaChave NovaVarreduraDaChave(DbPadelContext ctx) =>
        new(ctx, EstatisticasFalsas(), NullLogger<VarreduraDaChave>.Instance);

    public static EncerramentoDaPartida NovoEncerramento(
        DbPadelContext ctx, IPushNotificationService? push = null) =>
        new(ctx, new PadelimetroService(ctx), push ?? Substitute.For<IPushNotificationService>(),
            NullLogger<EncerramentoDaPartida>.Instance, EstatisticasFalsas());

    // `palpites` entra de fora pra quem precisa do serviço DE VERDADE (o modal "quem votou"
    // responde 404 lendo o banco — com o dublê a ação nunca chega no caminho que interessa).
    public static PartidasController NovoPartidasController(DbPadelContext ctx, int? usuarioLogadoId,
        IPushNotificationService? push = null, IPalpiteService? palpites = null)
    {
        push ??= Substitute.For<IPushNotificationService>();

        var controller = new PartidasController(
            ctx,
            palpites ?? Substitute.For<IPalpiteService>(),
            // Reações DE VERDADE (não dublê): as três ações lêem e gravam no banco, e com o
            // dublê o resumo volta nulo — o teste passaria sem nunca chegar no que importa.
            new ReacaoService(ctx),
            push,
            NullLogger<PartidasController>.Instance,
            NovoEncerramento(ctx, push));

        var user = usuarioLogadoId == null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.Value.ToString()) }, "Teste"));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        controller.Url = UrlDeTeste();
        return controller;
    }

    // Sem isto, `Url.Action(...)` estoura NullReferenceException dentro do controller — e
    // como as chamadas de push ficam em try/catch (push é acessório, não pode derrubar o
    // placar), o teste passaria verde sem nunca ter executado o trecho que interessa.
    public static Microsoft.AspNetCore.Mvc.IUrlHelper UrlDeTeste()
    {
        var url = Substitute.For<Microsoft.AspNetCore.Mvc.IUrlHelper>();

        // ⚠️ O NOME DA AÇÃO ENTRA NO ENDEREÇO (16/09/2026). Antes toda chamada devolvia a mesma
        // string, e com isso NENHUM teste conseguia provar PRA ONDE um aviso leva — um push que
        // mandasse a pessoa pra tela errada passaria verde por construção. É defeito calado do
        // tipo mais caro: o aviso chega, a pessoa toca, e cai onde não resolve o problema dela.
        url.Action(Arg.Any<Microsoft.AspNetCore.Mvc.Routing.UrlActionContext>())
            .Returns(chamada =>
            {
                // O `?.` não é zelo à toa: CS8602 é ERRO neste projeto, e calar o compilador
                // com `!` esconderia justamente o caso em que a ação chega sem contexto.
                var acao = chamada.Arg<Microsoft.AspNetCore.Mvc.Routing.UrlActionContext>()?.Action;
                return string.IsNullOrEmpty(acao) ? "/rota/de/teste" : $"/rota/de/teste/{acao}";
            });
        return url;
    }

    // AulasController com as bordas dubladas (e-mail, Google Agenda, push). O `google` é
    // devolvido junto quando quem chama precisa conferir que o evento foi removido da agenda.
    // `pagamentos` entra de fora porque é quem emite a cobrança da conta do mês: o teste que
    // quer provar taxa, split ou recusa precisa mandar o dele.
    public static AulasController NovoAulasController(
        DbPadelContext ctx, int usuarioLogadoId, IGoogleCalendarService? google = null,
        IPushNotificationService? push = null, IPagamentoInscricaoService? pagamentos = null,
        // O padrão tem `BloqueioAPartirDe` nulo — bloqueio DORMENTE —, que é o que mantém os
        // testes de sempre falando do que eles falam. Quem exercita o bloqueio passa o seu.
        PlanoProfessorSettings? plano = null)
    {
        var controller = new AulasController(
            ctx,
            Substitute.For<IEmailService>(),
            google ?? Substitute.For<IGoogleCalendarService>(),
            push ?? Substitute.For<IPushNotificationService>(),
            pagamentos ?? Substitute.For<IPagamentoInscricaoService>(),
            Microsoft.Extensions.Options.Options.Create(plano ?? new PlanoProfessorSettings()),
            NullLogger<AulasController>.Instance);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        controller.Url = UrlDeTeste();
        return controller;
    }

    // O plano do professor: o serviço de pagamento entra de fora porque é ele que decide se a
    // cobrança nasce por Pix direto ou por fatura de gateway.
    public static PlanoProfessorController NovoPlanoProfessorController(
        DbPadelContext ctx, int usuarioLogadoId,
        IPagamentoInscricaoService? pagamentos = null, PlanoProfessorSettings? plano = null,
        AsaasSettings? asaas = null)
    {
        var controller = new PlanoProfessorController(
            ctx,
            pagamentos ?? Substitute.For<IPagamentoInscricaoService>(),
            Microsoft.Extensions.Options.Options.Create(plano ?? new PlanoProfessorSettings()),
            Microsoft.Extensions.Options.Options.Create(asaas ?? new AsaasSettings()));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        controller.Url = UrlDeTeste();
        return controller;
    }

    public static TimesController NovoTimesController(DbPadelContext ctx, int usuarioLogadoId)
    {
        var controller = new TimesController(ctx, new EstatisticasService(ctx));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        return controller;
    }

    // ProfessoresController: a vitrine pública e o perfil do professor.
    public static ProfessoresController NovoProfessoresController(DbPadelContext ctx, int usuarioLogadoId)
    {
        var controller = new ProfessoresController(
            ctx, Substitute.For<IPushNotificationService>(), NullLogger<ProfessoresController>.Instance);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        return controller;
    }

    // TorneiosController pronto pra uso nos testes: serviços de borda (e-mail, push,
    // pagamentos...) viram dublês; estatísticas usa o banco de verdade (em memória).
    // `pagamentos` fica aberto porque a tela de criação agora PERGUNTA a ele se a conta de
    // recebimento está conectada — quem testa essa recusa precisa dizer a resposta.
    public static TorneiosController NovoTorneiosController(DbPadelContext ctx, int usuarioLogadoId,
        IPagamentoInscricaoService? pagamentos = null, IPushNotificationService? push = null,
        AvisosDeHorarioPendentes? horarios = null)
    {
        push ??= Substitute.For<IPushNotificationService>();

        var controller = new TorneiosController(
            ctx,
            new EstatisticasService(ctx),
            Substitute.For<IPalpiteService>(),
            new ReacaoService(ctx),
            Substitute.For<IWebHostEnvironment>(),
            push,
            pagamentos ?? Substitute.For<IPagamentoInscricaoService>(),
            Microsoft.Extensions.Options.Options.Create(new TaxasExibicao()),
            Microsoft.Extensions.Options.Options.Create(new RegistroResultadosSettings()),
            NullLogger<TorneiosController>.Instance,
            // Padelímetro de verdade (não dublê): finalizar partida nos testes deve mover
            // o nível igual à produção — é justamente o que os testes querem ver.
            new PadelimetroService(ctx),
            NovoEncerramento(ctx, push),
            new AvisoDeInscricaoNoTorneio(ctx, push),
            new AvisoDePlacarAoVivo(ctx, push),
            // Aberto pra quem quer ver o que a ação anotou (AvisoDeHorarioMudadoTests).
            horarios ?? new AvisosDeHorarioPendentes());

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        // Sem TempData, qualquer ação que escreve uma mensagem pro usuário estoura com
        // NullReferenceException dentro do teste — e o erro não aponta pra causa nenhuma.
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        controller.Url = UrlDeTeste();
        return controller;
    }

    // DesafiosController pronto pra uso. `habilitado` é o interruptor de DesafiosSettings: em
    // produção ele nasce FALSE (módulo desligado: ninguém entra, admin incluído), e por isso o padrão
    // aqui é true — a maioria dos testes quer exercitar a regra, não a porta. Quem testa a
    // porta passa false de propósito.
    // DuplasController pronto pra uso — inscrição, troca de parceiro, convite.
    public static DuplasController NovoDuplasController(DbPadelContext ctx, int usuarioLogadoId,
        IPagamentoInscricaoService? pagamentos = null, IPushNotificationService? push = null)
    {
        push ??= Substitute.For<IPushNotificationService>();

        var controller = new DuplasController(
            ctx,
            new EstatisticasService(ctx),
            push,
            pagamentos ?? Substitute.For<IPagamentoInscricaoService>(),
            // Ranking RS sem chave: `Configurado` nasce false no substituto, então a validação
            // deixa passar — quem testa a trava do ranking monta a dela.
            new ValidacaoPeloRankingRs(ctx, Substitute.For<IRankingRsService>(),
                NullLogger<ValidacaoPeloRankingRs>.Instance),
            new AvisoDeInscricaoNoTorneio(ctx, push),
            NullLogger<DuplasController>.Instance);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        controller.Url = UrlDeTeste();
        return controller;
    }

    // Um pagamento de inscrição que CONFIRMA de verdade — passa pelo mesmo caminho do webhook
    // (PagamentoInscricaoService.EfetivarAsync), que é onde mora a régua de quitação.
    public static async Task ConfirmarPagamentoDeInscricaoAsync(
        DbPadelContext ctx, Torneio torneio, Jogador quemPaga, int duplaId, decimal valor,
        IPushNotificationService? push = null)
    {
        var pagamento = new Padelizou.Models.Pagamento
        {
            Tipo = "TorneioPagarDepois",
            TorneioId = torneio.Id,
            JogadorId = quemPaga.Id,
            Valor = valor,
            // ⚠️ "Confirmado" ANTES de efetivar, como o webhook faz (PagamentosController):
            // lá o status é gravado e só então a inscrição é liberada. Deixar "Pendente" aqui
            // faria o teste medir um caminho que não existe — e a régua de quitação, que soma
            // os CONFIRMADOS, enxergaria zero.
            Status = "Confirmado",
            ConfirmadoEm = DateTime.Now,
            DadosInscricao = System.Text.Json.JsonSerializer.Serialize(
                new DadosPagamentoDeInscricao(torneio.Id, duplaId, null)),
        };
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        await ServicoDePagamentos(ctx, push).EfetivarAsync(pagamento);
    }

    // O serviço de pagamentos de verdade — é nele que mora a régua de quitação e o aviso de
    // "caiu o dinheiro", então teste que mede esses dois não pode usar dublê.
    public static PagamentoInscricaoService ServicoDePagamentos(
        DbPadelContext ctx, IPushNotificationService? push = null) =>
        new(ctx,
            Substitute.For<IAsaasService>(),
            Microsoft.Extensions.Options.Options.Create(new AsaasSettings()),
            NullLogger<PagamentoInscricaoService>.Instance,
            push ?? Substitute.For<IPushNotificationService>(),
            Microsoft.Extensions.Options.Options.Create(new TaxasExibicao()),
            Microsoft.Extensions.Options.Options.Create(new PlanoProfessorSettings()));

    public static DesafiosController NovoDesafiosController(DbPadelContext ctx, int usuarioLogadoId,
        bool habilitado = true, IPushNotificationService? push = null)
    {
        push ??= Substitute.For<IPushNotificationService>();

        var controller = new DesafiosController(
            ctx,
            PortaDosDesafiosDe(ctx, habilitado),
            FechamentoDeDesafioDe(ctx, push),
            new TelaDoRankingDeDesafios(ctx),
            push);

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.ToString()) }, "Teste")),
            },
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            controller.HttpContext, Substitute.For<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>());
        // O mural monta o link do convite com Url.Action.
        controller.Url = UrlDeTeste();
        return controller;
    }

    // O fechamento de desafio pros testes — já com o cinturão pendurado nele, que é como roda em
    // produção. Montar o FechamentoDoDesafio "pelado" num teste faria o teste passar num caminho
    // que não existe: fechar placar SEM mexer no cinturão.
    public static FechamentoDoDesafio FechamentoDeDesafioDe(DbPadelContext ctx,
        IPushNotificationService? push = null) =>
        new(ctx, new MovimentacaoDoCinturao(ctx, push ?? Substitute.For<IPushNotificationService>()));

    // A porta dos Desafios pros testes. `habilitado: false` é o PADRÃO porque é o estado de
    // produção hoje — quem testa o módulo passa true de propósito, e quem só precisa da porta
    // como dependência (o perfil do jogador) recebe o mundo real: módulo em construção.
    // O `ctx` fica na assinatura só pra não mexer nos chamadores: desde 09/12/2026 a porta não
    // consulta mais o banco (desligado = ninguém, admin incluído).
    public static PortaDosDesafios PortaDosDesafiosDe(DbPadelContext ctx, bool habilitado = false) =>
        new(Microsoft.Extensions.Options.Options.Create(new DesafiosSettings { Habilitado = habilitado }));

    // A pasta com a Poppins de verdade. Card sem fonte responde 404 ANTES de qualquer regra
    // (ver CartoesController), então um teste de porta com fonte dublada testaria o 404 errado.
    // UM JOGO ENTRE DUAS DUPLAS — o mínimo pra marcar presença desde 12/09/2026, quando a
    // chamada passou a ser por PARTIDA (Models/PresencaNoJogo). Antes bastava o torneio.
    public static Partida NovoJogo(DbPadelContext ctx, Categoria categoria, Dupla a, Dupla b,
        string status = "Agendada", DateTime? horario = null)
    {
        var jogo = new Partida
        {
            TorneioId = categoria.TorneioId,
            CategoriaId = categoria.Id,
            Dupla1Id = a.Id,
            Dupla2Id = b.Id,
            Fase = "Fase de Grupos",
            Status = status,
            HorarioPrevisto = horario ?? new DateTime(2026, 9, 12, 8, 0, 0),
            Codigo = Guid.NewGuid().ToString()[..6].ToUpper(),
        };
        ctx.Partidas.Add(jogo);
        ctx.SaveChanges();
        return jogo;
    }

    public static string PastaDasFontesDeVerdade()
    {
        var pasta = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && pasta != null; i++)
        {
            var tentativa = Path.Combine(pasta, "Padelizou", "wwwroot", "fonts");
            if (Directory.Exists(tentativa)) return tentativa;
            pasta = Directory.GetParent(pasta)?.FullName;
        }
        throw new DirectoryNotFoundException("wwwroot/fonts não encontrado a partir do bin.");
    }

    // CartoesController pronto, com o ambiente dublado apontando pro wwwroot de verdade.
    //
    // Mora aqui, e não repetido em cada arquivo de card, porque os testes de PORTA dos cards
    // fechados (duelo e panelinha) precisam do mesmo objeto — e duas montagens divergiriam no
    // dia em que o construtor ganhasse uma dependência.
    public static CartoesController NovoCartoesController(DbPadelContext ctx, int? usuarioLogadoId)
    {
        var ambiente = Substitute.For<IWebHostEnvironment>();
        ambiente.WebRootPath.Returns(Path.GetDirectoryName(PastaDasFontesDeVerdade())!);

        var controller = new CartoesController(
            ctx, new FonteDoCartao(PastaDasFontesDeVerdade()), ambiente, new EstatisticasService(ctx));

        var user = usuarioLogadoId == null
            ? new ClaimsPrincipal(new ClaimsIdentity())
            : new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, usuarioLogadoId.Value.ToString()) }, "Teste"));

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = user },
        };
        return controller;
    }

    public static Jogador NovoJogador(int i) => new()
    {
        Nome = $"Jogador {i:00}",
        Cpf = $"999000000{i:00}",
    };

    // Monta um torneio pronto pro sorteio: organizador, 1 categoria e N duplas inscritas.
    public static (Torneio torneio, Categoria categoria, Jogador organizador) MontarTorneio(
        DbPadelContext ctx, int qtdDuplas, string status = "Chaves em Sorteio")
    {
        var organizador = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        ctx.Jogadores.Add(organizador);

        var torneio = new Torneio
        {
            Nome = "Torneio de Teste",
            Codigo = "TST123",
            Status = status,
            DataInicio = new DateTime(2026, 7, 1, 9, 0, 0),
        };
        ctx.Torneios.Add(torneio);

        var categoria = new Categoria { Nome = "2ª Categoria Masculina", Codigo = "CAT2M", Torneio = torneio };
        ctx.Categorias.Add(categoria);
        ctx.SaveChanges();

        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = organizador.Id });

        for (int i = 0; i < qtdDuplas; i++)
        {
            var j1 = NovoJogador(i * 2 + 1);
            var j2 = NovoJogador(i * 2 + 2);
            ctx.Jogadores.AddRange(j1, j2);
            ctx.Duplas.Add(new Dupla { Categoria = categoria, Jogador1 = j1, Jogador2 = j2 });
        }
        ctx.SaveChanges();

        return (torneio, categoria, organizador);
    }

    // ── O RANKING DO DESEMPATE, NOS TESTES ──────────────────────────────────────────────
    //
    // Quase todo teste daqui monta grupos que se decidem NA QUADRA — vitórias, saldo ou games
    // a favor —, e pra esses o ranking nunca é consultado. Estes dois dizem isso de forma
    // explícita, em vez de um `null` que passaria despercebido.
    //
    // ⚠️ Quem testa DESEMPATE (DesempateDoGrupoTests) monta os pontos de verdade. Um teste que
    // usasse isto pra afirmar quem classificou num empate perfeito estaria testando o sorteio.
    public static Task<Dictionary<int, int>> SemPontosDoRanking(IEnumerable<int> jogadorIds) =>
        Task.FromResult(jogadorIds.Distinct().ToDictionary(id => id, _ => 0));

    public static IEstatisticasService EstatisticasFalsas()
    {
        var falso = Substitute.For<IEstatisticasService>();
        falso.ObterPontosPorJogadorAsync(Arg.Any<IEnumerable<int>>())
            .Returns(call => SemPontosDoRanking(call.Arg<IEnumerable<int>>()));
        return falso;
    }

    // ── O TEXTO QUE O CÓDIGO DIZ, SEM O QUE O COMENTÁRIO EXPLICA ────────────────────────
    // São 104 arquivos de teste aqui que leem fonte com `File.ReadAllText` e procuram
    // substring. Esse padrão tem uma armadilha própria, e ela já mordeu QUATRO vezes numa
    // sessão só (10/09/2026): o comentário acima do código cita a coisa procurada — o pedido
    // do Felipe, o nome do método, a classe CSS — e o `Assert.Contains` acha ali, com o código
    // apagado. O teste fica verde defendendo a documentação em vez do comportamento.
    //
    // Pior: quando enfim falha, a saída mais barata é apagar o comentário. O conserto certo é
    // este — a busca passa a enxergar só o que EXECUTA.
    //
    // ⚠️ Só linha que COMEÇA com `//`, mais os blocos Razor `@* *@`: cortar no `//` do meio da
    // linha levaria junto o `https://` de uma URL dentro de string.
    public static string SemComentarios(string fonte)
    {
        var semRazor = Regex.Replace(fonte, @"@\*.*?\*@", "", RegexOptions.Singleline);
        return Regex.Replace(semRazor, @"^[ \t]*//.*$", "", RegexOptions.Multiline);
    }

    // Dá um placar à partida (games) e finaliza pelo fluxo real do controller.
    public static async Task FinalizarComPlacarAsync(
        DbPadelContext ctx, TorneiosController controller, Partida partida, int games1, int games2)
    {
        partida.GamesDupla1 = games1;
        partida.GamesDupla2 = games2;
        // O FinalizarPartida decide o vencedor por sets e desempata por games.
        partida.SetsDupla1 = games1 > games2 ? 1 : 0;
        partida.SetsDupla2 = games2 > games1 ? 1 : 0;
        await ctx.SaveChangesAsync();
        await controller.FinalizarPartida(partida.Id);
    }
}
