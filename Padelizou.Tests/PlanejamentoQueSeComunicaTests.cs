using Microsoft.AspNetCore.Mvc;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using Xunit;

namespace Padelizou.Tests;

// A PÁGINA DO PLANEJAMENTO QUE SE COMUNICA (02/12/2026).
// 🗣️ Felipe, com o Planejamento do 3ª Etapa EPT: *"ela não se comunica entre os componentes, está meio
// confusa"* — e, aprovado o mockup e a análise: *"pode gravar a data final junto, faça tudo"*.
// Cada teste é um lugar em que dois blocos da página diziam coisas diferentes.
public class PlanejamentoQueSeComunicaTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4);
    private static readonly DateTime Domingo = new(2026, 12, 6);

    // O EPT do print: 2 quadras de sex 18:00 a dom 19:40, sexta abre 18h, os demais 8h, último jogo 23h.
    private static List<Quadra> ArenasDoEpt() => new()
    {
        new() { Id = 1, Nome = "Arena Nclass", DisponivelDe = Sexta.AddHours(18), DisponivelAte = Domingo.AddHours(19).AddMinutes(40) },
        new() { Id = 2, Nome = "Arena Loja 7", DisponivelDe = Sexta.AddHours(18), DisponivelAte = Domingo.AddHours(19).AddMinutes(40) },
    };

    private static PlanejamentoDeQuadras.Plano PlanoDoEpt(int jogos = 86) => PlanejamentoDeQuadras.Montar(
        Sexta.AddHours(18), new TimeSpan(8, 0, 0), new TimeSpan(23, 0, 0), ArenasDoEpt(), 50, jogos, ate: Domingo);

    // ── 1. O DIA SABE QUANTAS QUADRAS ESTÃO ABERTAS ───────────────────────────────────────────
    [Fact]
    public void O_domingo_diz_que_as_quadras_fecham_19h40()
    {
        var domingo = PlanoDoEpt().Dias[2];
        Assert.Equal(19, domingo.Rodadas);
        Assert.Equal(15, domingo.RodadasComQuadra);
        Assert.Equal(2, domingo.QuadrasAbertas);
        Assert.Equal(new TimeSpan(19, 40, 0), domingo.QuadrasFecham);

        var sabado = PlanoDoEpt().Dias[1];
        Assert.Equal(19, sabado.RodadasComQuadra);
        Assert.Null(sabado.QuadrasFecham);   // abertas o dia todo
    }

    // ── 2. A SAÍDA "ESTENDER O ÚLTIMO DIA" ────────────────────────────────────────────────────
    [Fact]
    public void Faltando_4_as_2_quadras_vao_ate_21h20_no_domingo()
    {
        var saida = PlanejamentoDeQuadras.EstenderUltimoDia(PlanoDoEpt(), ArenasDoEpt(), 50);
        Assert.Equal((2, new TimeSpan(21, 20, 0)), saida);
    }

    [Fact]
    public void Sem_falta_ou_sem_espaco_no_expediente_nao_ha_extensao()
    {
        Assert.Null(PlanejamentoDeQuadras.EstenderUltimoDia(PlanoDoEpt(80), ArenasDoEpt(), 50));
        // Faltando 40, nem até 23h do domingo dá.
        Assert.Null(PlanejamentoDeQuadras.EstenderUltimoDia(PlanoDoEpt(122), ArenasDoEpt(), 50));
    }

    // ── 3. A PRÉVIA POR FASE RESPEITA A JANELA DAS QUADRAS ────────────────────────────────────
    [Fact]
    public void A_previa_nao_marca_jogo_com_a_quadra_fechada()
    {
        var t = new Torneio { Id = 1, Nome = "T", Codigo = "T", DataInicio = Sexta.AddHours(18), DataFim = Domingo,
            QuantidadeQuadras = 2, TempoPrevistoPartidaMinutos = 50,
            HoraInicioDoDia = new TimeSpan(18, 0, 0), HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0), HoraFimDoDia = new TimeSpan(23, 0, 0) };
        // Quadras só até sábado 12h: o resto da grade NÃO existe.
        var quadras = ArenasDoEpt();
        quadras.ForEach(q => q.DisponivelAte = Sexta.AddDays(1).AddHours(12));
        var c = new Categoria { Id = 1, Nome = "4ª", Codigo = "4", Torneio = t };
        for (int i = 0; i < 16; i++) c.Duplas.Add(new Dupla { Id = 100 + i, Jogador1Id = 2 * i + 1, Jogador2Id = 2 * i + 2, Categoria = c });
        t.Categorias.Add(c);
        var sedes = SedesDoTorneio.Montar(0, 0, quadras, t.Categorias);

        var previa = PreviaPorFase.Montar(t, quadras.Select(q => q.Nome).ToList(), sedes);

        Assert.All(previa.Where(l => l.Ate != null), l => Assert.True(l.Ate <= Sexta.AddDays(1).AddHours(12),
            $"{l.Fase} marcada até {l.Ate:dd/MM HH:mm}, com as quadras fechadas"));
        Assert.Contains(previa, l => l.De == null);   // o que não coube fica sem horário — e aparece
    }

    // ── 4. A PRÉVIA SEGUE A SIMULAÇÃO ─────────────────────────────────────────────────────────
    [Fact]
    public async Task A_previa_segue_o_horario_girado_na_tela()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6, status: "Inscrições Abertas");
        torneio.DataInicio = Sexta; torneio.DataFim = Domingo;
        torneio.HoraInicioDoDia = new TimeSpan(18, 0, 0);
        ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = "Quadra A" });
        ctx.SaveChanges();

        var vm = Assert.IsType<PlanejamentoDeQuadrasVM>(Assert.IsType<ViewResult>(
            await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(torneio.Id, horaInicio: new TimeSpan(20, 0, 0))).Model);

        Assert.Equal(Sexta.AddHours(20), vm.PreviaPorFase!.Min(l => l.De));
    }

    // ── 5. O APLICAR GRAVA A DATA FINAL ───────────────────────────────────────────────────────
    [Fact]
    public async Task Aplicar_grava_o_ultimo_dia_e_recusa_um_antes_do_primeiro()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        torneio.DataInicio = Sexta; torneio.DataFim = Domingo;
        ctx.SaveChanges();

        await TestInfra.NovoTorneiosController(ctx, org.Id).AplicarPlanejamento(torneio.Id, ate: Domingo.AddDays(1));
        Assert.Equal(Domingo.AddDays(1), ctx.Torneios.First(t => t.Id == torneio.Id).DataFim);

        var c = TestInfra.NovoTorneiosController(ctx, org.Id);
        await c.AplicarPlanejamento(torneio.Id, ate: Sexta.AddDays(-1));
        Assert.Equal(Domingo.AddDays(1), ctx.Torneios.First(t => t.Id == torneio.Id).DataFim);
        Assert.NotNull(c.TempData["Erro"]);
    }

    // ── 6. SALVAR OU TIRAR QUADRA NÃO APAGA A SIMULAÇÃO ───────────────────────────────────────
    [Fact]
    public async Task Salvar_e_remover_quadra_voltam_pra_mesma_simulacao()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");
        var q = new Quadra { TorneioId = torneio.Id, Nome = "Quadra A" };
        ctx.Quadras.Add(q);
        ctx.SaveChanges();

        var salvar = Assert.IsType<RedirectResult>(await TestInfra.NovoTorneiosController(ctx, org.Id)
            .SalvarQuadraDoPlanejamento(torneio.Id, null, "Quadra B", null, null, null, voltar: "?duracao=60&horaFim=22%3A00"));
        Assert.EndsWith("?duracao=60&horaFim=22%3A00", salvar.Url);

        var remover = Assert.IsType<RedirectResult>(await TestInfra.NovoTorneiosController(ctx, org.Id)
            .RemoverQuadraDoPlanejamento(torneio.Id, q.Id, voltar: "?duracao=60"));
        Assert.EndsWith("?duracao=60", remover.Url);
    }

    [Fact]
    public async Task Voltar_que_nao_e_query_da_propria_pagina_e_ignorado()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 0, status: "Inscrições Abertas");

        var r = await TestInfra.NovoTorneiosController(ctx, org.Id)
            .SalvarQuadraDoPlanejamento(torneio.Id, null, "Quadra B", null, null, null, voltar: "//golpe.com/x");
        Assert.IsType<RedirectToActionResult>(r);
    }

    // A linha "adicionar quadra" já vem com a janela da última; o "+N jogos" tem que ser o dessa janela
    // (o render de verdade, 02/12/2026, mostrou "+45" numa janela que rende 41).
    [Fact]
    public async Task A_quadra_nova_promete_o_que_a_janela_dela_rende()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, qtdDuplas: 6, status: "Inscrições Abertas");
        torneio.DataInicio = Sexta.AddHours(18); torneio.DataFim = Domingo;
        torneio.HoraInicioDoDia = new TimeSpan(18, 0, 0);
        torneio.HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0);
        torneio.HoraFimDoDia = new TimeSpan(23, 0, 0);
        torneio.TempoPrevistoPartidaMinutos = 50;
        foreach (var q in ArenasDoEpt()) { q.Id = 0; q.TorneioId = torneio.Id; ctx.Quadras.Add(q); }
        ctx.SaveChanges();

        var vm = Assert.IsType<PlanejamentoDeQuadrasVM>(Assert.IsType<ViewResult>(
            await TestInfra.NovoTorneiosController(ctx, org.Id).Planejamento(torneio.Id)).Model);

        Assert.Equal(Domingo.AddHours(19).AddMinutes(40), vm.NovaQuadra.Ate);
        Assert.Equal(41, vm.RendeDaNovaQuadra);
        Assert.All(vm.RendePorDiaDaQuadra.Values, r => Assert.Equal(new[] { 7, 19, 15 }, r));
    }

    // ── 7. A TELA ─────────────────────────────────────────────────────────────────────────────
    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Planejamento.cshtml")));
    }

    [Fact]
    public void A_tela_segue_a_ordem_resultado_dias_quadras_previa_gravar()
    {
        var t = Tela();
        int resultado = t.IndexOf("id=\"resultado-do-planejamento\"", StringComparison.Ordinal);
        int dias = t.IndexOf("id=\"dia-a-dia\"", StringComparison.Ordinal);
        int quadras = t.IndexOf("id=\"quadras-do-torneio\"", StringComparison.Ordinal);
        int previa = t.IndexOf("id=\"previa-por-fase\"", StringComparison.Ordinal);
        int gravar = t.IndexOf("id=\"aplicar-horarios\"", StringComparison.Ordinal);
        Assert.True(resultado >= 0 && resultado < dias && dias < quadras && quadras < previa && previa < gravar,
            $"ordem: resultado {resultado}, dias {dias}, quadras {quadras}, prévia {previa}, gravar {gravar}");
    }

    [Fact]
    public void A_tela_nao_promete_o_que_o_botao_nao_faz()
    {
        var t = Tela();
        Assert.DoesNotContain("Nenhum dos dois remarca", t);
        Assert.Contains("remarca os jogos", t);                 // o aviso verdadeiro do Aplicar
        Assert.DoesNotContain("8:00, 8:50, 9:40, 10:30", t);     // o exemplo fixo que não era do torneio
        Assert.Contains("name=\"ate\" value=", t);               // o último dia vai no Aplicar
        Assert.Contains("'ate'", t);                             // e o script copia o da tela
        Assert.Contains("name=\"voltar\"", t);                   // salvar/remover quadra levam a simulação
        Assert.Contains("Aberta de", t);
        Assert.Contains("QuadrasFecham", t);
        Assert.Contains("EstenderUltimoDia", t);
    }
}
