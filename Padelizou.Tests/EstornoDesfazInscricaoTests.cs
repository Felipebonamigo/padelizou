using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O estorno mexia SÓ no dinheiro: a dupla continuava inscrita, continuava marcada como paga e
// a lista de espera não andava. Enquanto ninguém arrumasse na mão, o torneio tinha uma vaga
// ocupada por quem já havia recebido o dinheiro de volta.
public class EstornoDesfazInscricaoTests
{
    private static PagamentoInscricaoService Servico(DbPadelContext ctx, IPushNotificationService? push = null)
    {
        var asaas = Substitute.For<IAsaasService>();
        asaas.Configurado.Returns(true);
        return new PagamentoInscricaoService(
            ctx, asaas, Options.Create(new AsaasSettings()),
            NullLogger<PagamentoInscricaoService>.Instance,
            push ?? Substitute.For<IPushNotificationService>(),
            Options.Create(new TaxasExibicao()),
            Options.Create(new PlanoProfessorSettings()));
    }

    private static async Task<(Torneio torneio, Categoria categoria)> TorneioComCategoriaAsync(DbPadelContext ctx)
    {
        var torneio = new Torneio { Nome = "Copa Teste", Codigo = "C1", Status = "Inscrições Abertas", PrecoInscricao = 100m };
        ctx.Torneios.Add(torneio);
        await ctx.SaveChangesAsync();

        var categoria = new Categoria { Nome = "2ª Categoria Masculina", Codigo = "CAT1", TorneioId = torneio.Id };
        ctx.Categorias.Add(categoria);
        await ctx.SaveChangesAsync();

        return (torneio, categoria);
    }

    private static Jogador Jogador(DbPadelContext ctx, string nome, string cpf)
    {
        var j = new Jogador { Nome = nome, Cpf = cpf };
        ctx.Jogadores.Add(j);
        ctx.SaveChanges();
        return j;
    }

    private static Pagamento PagamentoDe(Dupla dupla, int torneioId, int categoriaId, int jogador1, int? jogador2) =>
        new()
        {
            Tipo = "TorneioDupla",
            Status = "Estornado",
            Valor = 200m,
            ReferenciaId = dupla.Id,
            DadosInscricao = JsonSerializer.Serialize(new DadosInscricaoTorneio(
                torneioId, categoriaId, jogador1, jogador2, false, false, false, false, false)),
        };

    [Fact]
    public async Task Estorno_apaga_a_inscricao_da_dupla()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria) = await TorneioComCategoriaAsync(ctx);
        var a = Jogador(ctx, "Ana", "11144477735");
        var b = Jogador(ctx, "Bia", "22255588896");

        var dupla = new Dupla { CategoriaId = categoria.Id, Jogador1Id = a.Id, Jogador2Id = b.Id, Codigo = "D1", Pago = true };
        ctx.Duplas.Add(dupla);
        await ctx.SaveChangesAsync();

        var pagamento = PagamentoDe(dupla, torneio.Id, categoria.Id, a.Id, b.Id);
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        Assert.True(await Servico(ctx).DesfazerAsync(pagamento));
        Assert.Empty(await ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).ToListAsync());
    }

    [Fact]
    public async Task A_vaga_que_abriu_chama_a_proxima_da_fila()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria) = await TorneioComCategoriaAsync(ctx);
        var a = Jogador(ctx, "Ana", "11144477735");
        var b = Jogador(ctx, "Bia", "22255588896");
        var c = Jogador(ctx, "Caio", "33366699957");
        var d = Jogador(ctx, "Duda", "44477700018");

        var confirmada = new Dupla { CategoriaId = categoria.Id, Jogador1Id = a.Id, Jogador2Id = b.Id, Codigo = "D1", Pago = true };
        var naEspera = new Dupla { CategoriaId = categoria.Id, Jogador1Id = c.Id, Jogador2Id = d.Id, Codigo = "D2", EmListaDeEspera = true };
        ctx.Duplas.AddRange(confirmada, naEspera);
        await ctx.SaveChangesAsync();

        var pagamento = PagamentoDe(confirmada, torneio.Id, categoria.Id, a.Id, b.Id);
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        var push = Substitute.For<IPushNotificationService>();
        await Servico(ctx, push).DesfazerAsync(pagamento);

        var promovida = await ctx.Duplas.FirstAsync(x => x.Id == naEspera.Id);
        Assert.False(promovida.EmListaDeEspera);

        // Ser promovido em silêncio é o mesmo que não ser promovido: quem entra na lista de
        // espera justamente não fica olhando a página.
        // O canal fica em Arg.Any de propósito: o que importa aqui é que o aviso saiu, não por
        // onde. Prender o valor faz este teste quebrar toda vez que alguém mexer no alcance.
        await push.Received().EnviarParaJogadorAsync(c.Id,
            Arg.Is<string>(t => t != null && t.Contains("vaga")), Arg.Any<string>(), Arg.Any<string?>(),
            Arg.Any<AlcanceDoAviso>());
    }

    // Achado da análise de sistema de 21/08/2026: ChamarDaListaDeEsperaAsync só olhava Duplas
    // — numa categoria de Americano a fila de espera nunca era chamada, mesmo com a vaga
    // aberta por um estorno. Mesmo teste acima, mas com InscricaoAmericana.
    private static Pagamento PagamentoDeAmericana(InscricaoAmericana inscricao, int torneioId, int categoriaId, int jogadorId) =>
        new()
        {
            Tipo = "TorneioIndividual",
            Status = "Estornado",
            Valor = 100m,
            ReferenciaId = inscricao.Id,
            DadosInscricao = JsonSerializer.Serialize(new DadosInscricaoTorneio(
                torneioId, categoriaId, jogadorId, null, false, false, false, false, SemParceiro: false)),
        };

    [Fact]
    public async Task A_vaga_que_abriu_numa_categoria_de_americano_tambem_chama_a_proxima_da_fila()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria) = await TorneioComCategoriaAsync(ctx);
        var a = Jogador(ctx, "Ana", "11144477735");
        var c = Jogador(ctx, "Caio", "33366699957");

        var confirmada = new InscricaoAmericana { CategoriaId = categoria.Id, JogadorId = a.Id, Pago = true };
        var naEspera = new InscricaoAmericana { CategoriaId = categoria.Id, JogadorId = c.Id, EmListaDeEspera = true };
        ctx.InscricoesAmericanas.AddRange(confirmada, naEspera);
        await ctx.SaveChangesAsync();

        var pagamento = PagamentoDeAmericana(confirmada, torneio.Id, categoria.Id, a.Id);
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        var push = Substitute.For<IPushNotificationService>();
        await Servico(ctx, push).DesfazerAsync(pagamento);

        var promovida = await ctx.InscricoesAmericanas.FirstAsync(x => x.Id == naEspera.Id);
        Assert.False(promovida.EmListaDeEspera);

        await push.Received().EnviarParaJogadorAsync(c.Id,
            Arg.Is<string>(t => t != null && t.Contains("vaga")), Arg.Any<string>(), Arg.Any<string?>(),
            Arg.Any<AlcanceDoAviso>());
    }

    [Fact]
    public async Task Quem_estava_na_espera_nao_promove_ninguem_ao_sair()
    {
        // A vaga dele já não era uma vaga: promover aqui furaria o limite da categoria.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria) = await TorneioComCategoriaAsync(ctx);
        var a = Jogador(ctx, "Ana", "11144477735");
        var b = Jogador(ctx, "Bia", "22255588896");
        var c = Jogador(ctx, "Caio", "33366699957");
        var d = Jogador(ctx, "Duda", "44477700018");

        var saindo = new Dupla { CategoriaId = categoria.Id, Jogador1Id = a.Id, Jogador2Id = b.Id, Codigo = "D1", EmListaDeEspera = true, Pago = true };
        var atras = new Dupla { CategoriaId = categoria.Id, Jogador1Id = c.Id, Jogador2Id = d.Id, Codigo = "D2", EmListaDeEspera = true };
        ctx.Duplas.AddRange(saindo, atras);
        await ctx.SaveChangesAsync();

        var pagamento = PagamentoDe(saindo, torneio.Id, categoria.Id, a.Id, b.Id);
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        await Servico(ctx).DesfazerAsync(pagamento);

        var continua = await ctx.Duplas.FirstAsync(x => x.Id == atras.Id);
        Assert.True(continua.EmListaDeEspera);
    }

    [Fact]
    public async Task Reenvio_do_webhook_nao_apaga_outra_coisa()
    {
        // O Asaas reenvia o mesmo evento até receber 200. Na segunda passada a inscrição já
        // não existe — e o id dela não pode acabar apagando a inscrição de outra pessoa.
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria) = await TorneioComCategoriaAsync(ctx);
        var a = Jogador(ctx, "Ana", "11144477735");
        var b = Jogador(ctx, "Bia", "22255588896");

        var dupla = new Dupla { CategoriaId = categoria.Id, Jogador1Id = a.Id, Jogador2Id = b.Id, Codigo = "D1", Pago = true };
        ctx.Duplas.Add(dupla);
        await ctx.SaveChangesAsync();

        var pagamento = PagamentoDe(dupla, torneio.Id, categoria.Id, a.Id, b.Id);
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        Assert.True(await Servico(ctx).DesfazerAsync(pagamento));
        Assert.False(await Servico(ctx).DesfazerAsync(pagamento));
    }

    [Fact]
    public async Task Pagamento_que_nunca_virou_inscricao_nao_desfaz_nada()
    {
        using var ctx = TestInfra.NovoContexto();
        var pagamento = new Pagamento { Tipo = "TorneioDupla", Status = "Estornado", Valor = 100m, ReferenciaId = null };
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        Assert.False(await Servico(ctx).DesfazerAsync(pagamento));
    }

    [Theory]
    [InlineData("Aula")]
    [InlineData("Jogo")]
    [InlineData("TaxaTorneio")]
    [InlineData("AssinaturaProfessor")]
    public async Task Outros_tipos_nao_sao_desfeitos_no_chute(string tipo)
    {
        // Cada um tem regra própria (vaga de aula, quadra reservada, chave destravada, mês de
        // assinatura). Desfazer errado destrói dado — estes ficam registrados no log.
        using var ctx = TestInfra.NovoContexto();
        var pagamento = new Pagamento { Tipo = tipo, Status = "Estornado", Valor = 100m, ReferenciaId = 1 };
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();

        Assert.False(await Servico(ctx).DesfazerAsync(pagamento));
    }

    // ── DEPOIS DO SORTEIO (26/12/2026) ────────────────────────────────────────────────────
    //
    // O jogo aponta pra dupla: apagá-la o banco recusa, o aviso do Asaas falhava em toda tentativa e a
    // fila dele podia parar. O dinheiro volta, a dupla fica na chave como não paga e quem organiza decide.

    private static async Task<(Pagamento Pagamento, Dupla Dupla, Torneio Torneio, Jogador Org)> SorteadaAsync(DbPadelContext ctx,
        bool comJogo = true, string? grupo = "A", bool espera = false, bool chaveDireta = false)
    {
        var (torneio, categoria) = await TorneioComCategoriaAsync(ctx);
        torneio.Status = "Fase de Grupos";
        categoria.ChaveDireta = chaveDireta;
        var a = Jogador(ctx, "Ana Lima", "11144477735");
        var b = Jogador(ctx, "Bia Souza", "22255588896");
        var org = Jogador(ctx, "Quem Organiza", "33366699957");
        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = org.Id });
        var dupla = new Dupla { CategoriaId = categoria.Id, Jogador1Id = a.Id, Jogador2Id = b.Id, Codigo = "D1", Pago = true, Grupo = grupo, EmListaDeEspera = espera };
        var outra = new Dupla { CategoriaId = categoria.Id, Jogador1Id = org.Id, Codigo = "D2", Grupo = "A" };
        var terceira = new Dupla { CategoriaId = categoria.Id, Jogador1Id = org.Id, Codigo = "D3", Grupo = "A" };
        ctx.Duplas.AddRange(dupla, outra, terceira);
        await ctx.SaveChangesAsync();
        ctx.Partidas.Add(new Partida
        {
            TorneioId = torneio.Id, CategoriaId = categoria.Id, Codigo = "J1", Fase = chaveDireta ? "Semifinal" : "Grupo A",
            Status = "Agendada", Dupla1Id = comJogo ? dupla.Id : terceira.Id, Dupla2Id = outra.Id,
        });
        var pagamento = PagamentoDe(dupla, torneio.Id, categoria.Id, a.Id, b.Id);
        ctx.Pagamentos.Add(pagamento);
        await ctx.SaveChangesAsync();
        return (pagamento, dupla, torneio, org);
    }

    [Theory]
    [InlineData(true, "A", false)]
    [InlineData(false, null, true)]   // passou direto na chave: sem jogo ainda, mas com lugar
    public async Task Depois_do_sorteio_a_dupla_fica_na_chave_como_nao_paga(bool comJogo, string? grupo, bool chaveDireta)
    {
        using var ctx = TestInfra.NovoContexto();
        var (pagamento, dupla, _, org) = await SorteadaAsync(ctx, comJogo, grupo, chaveDireta: chaveDireta);
        var push = Substitute.For<IPushNotificationService>();

        Assert.True(await Servico(ctx, push).DesfazerAsync(pagamento));
        await Servico(ctx, push).DesfazerAsync(pagamento);   // o Asaas repete o aviso

        var ficou = await ctx.Duplas.SingleAsync(d => d.Id == dupla.Id);
        Assert.False(ficou.Pago);
        Assert.Null(ficou.PagoEm);

        // Quem organiza decide, então precisa saber. Uma vez só.
        await push.Received(1).EnviarParaJogadorAsync(org.Id, Arg.Any<string>(),
            Arg.Is<string>(t => t != null && t.Contains("continua na chave")), Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
        // E ninguém lê que a inscrição foi desfeita, porque não foi.
        await push.DidNotReceive().EnviarParaJogadorAsync(Arg.Any<int>(), Arg.Any<string>(),
            Arg.Is<string>(t => t != null && t.Contains("desfeita")), Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
    }

    [Theory]
    [InlineData(true)]    // na fila de espera
    [InlineData(false)]   // entrou depois do sorteio, sem grupo e sem jogo
    public async Task Quem_nao_tem_lugar_na_chave_continua_saindo(bool espera)
    {
        using var ctx = TestInfra.NovoContexto();
        var (pagamento, dupla, _, _) = await SorteadaAsync(ctx, comJogo: false, grupo: null, espera: espera);

        await Servico(ctx).DesfazerAsync(pagamento);

        Assert.False(await ctx.Duplas.AnyAsync(d => d.Id == dupla.Id));
    }

    [Fact]
    public async Task Torneio_cancelado_nao_pede_decisao_a_quem_organiza()
    {
        using var ctx = TestInfra.NovoContexto();
        var (pagamento, _, torneio, org) = await SorteadaAsync(ctx);
        torneio.CanceladoEm = DateTime.Now;
        await ctx.SaveChangesAsync();
        var push = Substitute.For<IPushNotificationService>();

        await Servico(ctx, push).DesfazerAsync(pagamento);

        await push.DidNotReceive().EnviarParaJogadorAsync(org.Id, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<AlcanceDoAviso>());
    }

    [Fact]
    public async Task No_americano_individual_quem_ja_tem_jogo_tambem_fica()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, dupla, torneio, _) = await SorteadaAsync(ctx);
        var inscricao = new InscricaoAmericana { CategoriaId = dupla.CategoriaId, JogadorId = dupla.Jogador1Id, Pago = true };
        ctx.InscricoesAmericanas.Add(inscricao);
        await ctx.SaveChangesAsync();

        await Servico(ctx).DesfazerAsync(PagamentoDeAmericana(inscricao, torneio.Id, dupla.CategoriaId, dupla.Jogador1Id));

        Assert.False((await ctx.InscricoesAmericanas.SingleAsync()).Pago);
    }

    [Fact]
    public async Task A_lista_de_quem_organiza_sabe_quem_foi_estornado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (_, dupla, _, _) = await SorteadaAsync(ctx);
        Assert.Equal([dupla.Id], await CobrancaDaDupla.EstornadasDe(ctx, new[] { dupla.Id, 999 }).ToListAsync());
    }
}
