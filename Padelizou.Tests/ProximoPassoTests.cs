using Microsoft.AspNetCore.Mvc;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Felipe, 22/12/2026: *"a minha ideia é que futuramente as pessoas criem seus torneios sem
// precisar de mim"* — o cartão "Seu próximo passo" (mockup aprovado).
public class ProximoPassoTests
{
    private static readonly DateTime Agora = new(2027, 1, 24, 10, 30, 0);

    private static Torneio Novo(string status, string formato = "Padrao") => new()
    {
        Id = 7, Nome = "Copa", Status = status, Formato = formato, AprovadoEm = Agora.AddDays(-30),
        PrecoInscricao = 60m, DataInicio = Agora.Date,
    };

    private static Categoria Categoria(string nome, int duplas, int semParceiro = 0, bool pago = true) => new()
    {
        Id = nome.GetHashCode(), Nome = nome,
        Duplas = Enumerable.Range(1, duplas).Select(i => new Dupla
        {
            Id = i, Jogador1Id = i * 2, Jogador2Id = i <= semParceiro ? null : i * 2 + 1, Pago = pago,
        }).ToList(),
    };

    private static ProximoPasso.Cartao Montar(Torneio t, ProximoPasso.Fatos? f = null) =>
        ProximoPasso.Montar(t, f ?? new ProximoPasso.Fatos(), Agora) ?? throw new Xunit.Sdk.XunitException("sem cartão");

    [Theory]
    [InlineData("Inscrições Abertas", 2)]
    [InlineData("Chaves em Sorteio", 4)]
    [InlineData(AprovacaoDeChaves.Pendente, 5)]
    [InlineData("Fase de Grupos", 6)]
    [InlineData("Finalizado", 8)]
    public void Cada_status_tem_a_sua_etapa(string status, int etapa)
    {
        var c = Montar(Novo(status));
        Assert.Equal(etapa, c.Etapa);
        Assert.Equal(7, c.Etapas.Count);
        Assert.NotEmpty(c.Acoes);
    }

    [Fact]
    public void Cancelado_nao_tem_proximo_passo() =>
        Assert.Null(ProximoPasso.Montar(Novo(CancelamentoDoTorneio.Status), new(), Agora));

    // Oculto e "nunca abriu" ainda são MONTAR: mandar divulgar um torneio que ninguém consegue
    // abrir seria pedir o passo errado.
    [Fact]
    public void Oculto_ou_que_nunca_abriu_ainda_esta_em_montar()
    {
        var oculto = Novo("Inscrições Abertas");
        oculto.Oculto = true;
        Assert.Equal(1, Montar(oculto).Etapa);
        // O formulário de dados nasce recolhido: o alvo é a casca, que o cartão abre antes de rolar.
        Assert.Contains(Montar(oculto).Acoes, a => a.Destino.Rolar == "#editarTorneioForm");

        var fechado = Montar(Novo("Chaves em Sorteio"), new() { NuncaAbriu = true });
        Assert.Equal(1, fechado.Etapa);
        Assert.Contains("ReabrirInscricoes", fechado.Acoes[0].Destino.Rolar);
    }

    [Fact]
    public void Quando_chega_a_data_prevista_o_passo_vira_encerrar()
    {
        var t = Novo("Inscrições Abertas");
        t.PrevisaoEncerramentoInscricoes = Agora.Date.AddDays(1);
        Assert.Equal(2, Montar(t).Etapa);
        t.PrevisaoEncerramentoInscricoes = Agora.Date;
        var c = Montar(t);
        Assert.Equal(3, c.Etapa);
        Assert.Contains("EncerrarInscricoes", c.Acoes[0].Destino.Rolar);
    }

    // No Americano as rodadas saem publicadas na hora: não existe "conferir e liberar".
    [Fact]
    public void Americano_pula_a_aprovacao_e_nao_promete_rascunho()
    {
        var c = Montar(Novo("Chaves em Sorteio", "Americano"));
        Assert.Equal(6, c.Etapas.Count);
        Assert.DoesNotContain(c.Etapas, e => e.Contains("liberar"));
        Assert.Contains("na hora", c.Frase);
        Assert.Equal(5, Montar(Novo("Fase de Grupos", "Americano")).Etapa);
        Assert.Equal(7, Montar(Novo("Finalizado", "Americano")).Etapa);
    }

    [Fact]
    public void Inscricoes_apontam_quem_nao_pagou_sem_parceiro_e_categoria_vazia()
    {
        var t = Novo("Inscrições Abertas");
        t.Categorias = [Categoria("4ª Masculina", 6, semParceiro: 2, pago: false), Categoria("5ª Feminina", 2), Categoria("3ª Masculina", 0)];
        t.Categorias.First().Duplas.First().EmListaDeEspera = true;   // espera não é cobrada nem contada

        var c = Montar(t, new() { PodeVerPagamento = true });
        Assert.StartsWith("7 duplas inscritas", c.Frase);
        Assert.Contains(c.Pendencias, p => p.Texto == "5 duplas ainda não pagaram");
        Assert.Contains(c.Pendencias, p => p.Texto == "1 inscrito está sem parceiro");
        Assert.Contains(c.Pendencias, p => p.Texto == "A 5ª Feminina tem só 2 duplas");
        Assert.DoesNotContain(c.Pendencias, p => p.Texto.Contains("3ª Masculina"));

        Assert.DoesNotContain(Montar(t).Pendencias, p => p.Texto.Contains("pag"));
    }

    [Fact]
    public void Torneio_gratis_nao_cobra_ninguem()
    {
        var t = Novo("Inscrições Abertas");
        t.PrecoInscricao = 0;
        t.Categorias = [Categoria("4ª", 6, pago: false)];
        Assert.Empty(Montar(t, new() { PodeVerPagamento = true }).Pendencias);
    }

    // Sem o ok do Padelizou o torneio funciona por link mas não está na lista. Calar isso é o
    // organizador achar que ninguém se interessou.
    [Fact]
    public void Avisa_quando_ainda_nao_esta_na_lista()
    {
        var t = Novo("Inscrições Abertas");
        t.AprovadoEm = null;
        Assert.Contains(Montar(t).Pendencias, p => p.Texto.Contains("lista"));
        t.Restrito = true;   // restrito nunca se anuncia: não há o que esperar
        Assert.DoesNotContain(Montar(t).Pendencias, p => p.Texto.Contains("lista"));
    }

    // Sem parceiro ENTRA no sorteio (09/09/2026): dizer "fica de fora" seria mentira.
    [Fact]
    public void Antes_de_sortear_mostra_jogo_que_nao_cabe_espera_e_vaga_aberta()
    {
        var t = Novo("Chaves em Sorteio");
        t.Categorias = [Categoria("4ª", 6, semParceiro: 1)];
        t.Categorias.First().Duplas.Last().EmListaDeEspera = true;
        var c = Montar(t, new() { JogosQueNaoCabem = 4 });
        Assert.Contains(c.Pendencias, p => p.Texto == "4 jogos não cabem nos horários" && p.Destino?.Acao == "Planejamento");
        Assert.Contains(c.Pendencias, p => p.Texto.Contains("lista de espera") && p.Texto.Contains("fora"));
        Assert.Contains(c.Pendencias, p => p.Texto.Contains("sem parceiro") && p.Texto.Contains("W.O.") && !p.Texto.Contains("fora"));
    }

    [Fact]
    public void Taxa_so_aparece_pra_quem_ve_o_dinheiro()
    {
        var t = Novo("Chaves em Sorteio");
        var ve = Montar(t, new() { TaxaPendente = true, PodeVerDinheiro = true });
        Assert.Contains(ve.Pendencias, p => p.Destino?.Acao == "TaxaPlataforma");
        Assert.Contains("AdiarTaxaExterno", ve.Acoes[0].Destino.Rolar);
        var naoVe = Montar(t, new() { TaxaPendente = true });
        Assert.DoesNotContain(naoVe.Pendencias, p => p.Destino?.Acao == "TaxaPlataforma");
        Assert.Contains("Quem criou o torneio", naoVe.Frase);
    }

    private static Partida Jogo(string status, DateTime? hora, string quadra = "Quadra 2", string? link = null) => new()
    {
        Status = status, HorarioPrevisto = hora, NomeQuadra = quadra, LinkTransmissao = link,
        HorarioInicioReal = status == "Agendada" ? null : hora,
    };

    [Fact]
    public void No_dia_aponta_jogo_atrasado_mesmo_depois_do_push()
    {
        var atrasado = Jogo("Agendada", Agora.AddMinutes(-30));
        atrasado.AvisoAtrasoEnviadoEm = Agora.AddMinutes(-10);   // o push já saiu, a quadra segue parada
        var c = Montar(Novo("Fase de Grupos"), new()
        {
            Partidas = [Jogo("AoVivo", Agora.AddMinutes(-20), "Quadra 1"), atrasado, Jogo("Agendada", Agora.AddMinutes(-5))],
        });
        Assert.Equal("1 jogo em quadra e 2 marcados para jogar.", c.Frase);
        Assert.Equal("O jogo das 10:00 na Quadra 2 ainda não começou", Assert.Single(c.Pendencias).Texto);
    }

    // Quem não transmite não pode ser cobrado de link em todo jogo.
    [Fact]
    public void Falta_de_link_so_aparece_em_torneio_que_transmite()
    {
        var semLink = Jogo("AoVivo", Agora, "Quadra 1");
        Assert.Empty(Montar(Novo("Fase de Grupos"), new() { Partidas = [semLink] }).Pendencias);
        var c = Montar(Novo("Fase de Grupos"), new()
        {
            Partidas = [semLink, Jogo("Finalizada", Agora, "Quadra 2", "https://youtu.be/abcdefg")],
        });
        Assert.Equal("A Quadra 1 está sem link de transmissão", Assert.Single(c.Pendencias).Texto);
    }

    [Fact]
    public void Antes_do_primeiro_jogo_diz_quando_comeca()
    {
        var c = Montar(Novo("Fase de Grupos"), new() { Partidas = [Jogo("Agendada", new DateTime(2027, 1, 26, 9, 0, 0))] });
        Assert.Contains("26/01 às 09:00", c.Frase);
    }

    [Fact]
    public async Task So_quem_organiza_recebe_o_cartao()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, dono) = TestInfra.MontarTorneio(ctx, 4, "Inscrições Abertas");
        var jogador = ctx.Duplas.First().Jogador1Id;

        var doDono = TestInfra.NovoTorneiosController(ctx, dono.Id);
        Assert.IsType<ViewResult>(await doDono.Details(torneio.Id, null, null));
        Assert.NotNull((object?)doDono.ViewBag.ProximoPasso);

        var doJogador = TestInfra.NovoTorneiosController(ctx, jogador);
        Assert.IsType<ViewResult>(await doJogador.Details(torneio.Id, null, null));
        Assert.Null((object?)doJogador.ViewBag.ProximoPasso);
    }

    // O cartão LEVA ao formulário do painel; não tem formulário próprio. Uma segunda cópia do
    // "Sortear" perderia as confirmações de lá na primeira mudança.
    [Fact]
    public void O_cartao_fica_antes_das_abas_e_nao_duplica_formulario()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var pasta = Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios");
        var details = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(pasta, "Details.cshtml")));
        int cartao = details.IndexOf("name=\"_ProximoPasso\"", StringComparison.Ordinal);
        Assert.True(cartao > 0 && cartao < details.IndexOf("id=\"torneioTabs\"", StringComparison.Ordinal));
        Assert.DoesNotContain("<form", TestInfra.SemComentarios(File.ReadAllText(Path.Combine(pasta, "_ProximoPasso.cshtml"))));

        Assert.Contains("class=\"collapse\" id=\"editarTorneioForm\"", details);
        Assert.Contains("bootstrap.Collapse", File.ReadAllText(Path.Combine(pasta, "_ProximoPasso.cshtml")));

        // Todo formulário que o serviço manda procurar existe de verdade na tela.
        foreach (var acao in new[] { "ReabrirInscricoes", "EncerrarInscricoes", "GerarChaves", "GerarRodadasAmericano", "AdiarTaxaExterno", "AprovarChaves", "Duplicar" })
            Assert.Contains($"asp-action=\"{acao}\"", details);
    }
}
