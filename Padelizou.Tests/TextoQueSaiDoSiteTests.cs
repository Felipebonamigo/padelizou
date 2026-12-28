using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// O QUE SAI DO SITE — e-mail, planilha e link — LEVA O TEXTO DAS PESSOAS COMO TEXTO (25/12/2026).
//
// Lá fora não existe o Razor escapando por nós: o e-mail é HTML montado em string, a planilha
// executa célula que começa com "=", e o href abre o que estiver escrito nele. Quem digitou o nome,
// o local ou o link foi um usuário.
public class TextoQueSaiDoSiteTests
{
    // ── E-mail ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Nome_vai_pro_email_como_texto()
    {
        using var ctx = TestInfra.NovoContexto();
        ctx.Jogadores.Add(new Jogador
        {
            Id = 1, Nome = "Ana <b>Dupla</b>", Cpf = "10000000001", Login = "ana", Email = "ana@x.com", SenhaHash = "x",
        });
        ctx.SaveChanges();
        var email = Substitute.For<IEmailService>();

        await TestInfra.NovoAuthController(ctx, email: email).EsqueciSenha("ana");

        await email.Received(1).EnviarAsync("ana@x.com", Arg.Any<string>(), Arg.Any<string>(),
            Arg.Is<string>(corpo => corpo != null && corpo.Contains("Ana &lt;b&gt;Dupla&lt;/b&gt;") && !corpo.Contains("<b>")));
    }

    // Todo corpo de e-mail do projeto, pelo código: texto que veio de gente passa por HtmlEncode.
    [Fact]
    public void Todo_corpo_de_email_escapa_o_que_foi_digitado()
    {
        var culpados = new List<string>();
        int corpos = 0;

        foreach (var pasta in new[] { "Controllers", "Services" })
            foreach (var arquivo in Directory.EnumerateFiles(CadaUmNoSeuTests.Pasta(pasta), "*.cs", SearchOption.AllDirectories))
            {
                var fonte = File.ReadAllText(arquivo);
                foreach (Match m in Regex.Matches(fonte, @"\$@?""(?:[^""]|"""")*<(?:p|li|strong|h2|ul)\b(?:[^""]|"""")*""(?!"")"))
                {
                    corpos++;
                    foreach (Match valor in Regex.Matches(m.Value, @"\{([^{}]*)\}"))
                        if (Regex.IsMatch(valor.Groups[1].Value, @"\b(Nome\w*|ComoChamar|Local|Acompanhantes|Observacoes|Motivo|titulo|corpo|quem|mensagem)\b")
                            && !valor.Groups[1].Value.Contains("HtmlEncode("))
                            culpados.Add($"{Path.GetFileName(arquivo)}:{fonte.AsSpan(0, m.Index + valor.Index).Count('\n') + 1}  {valor.Value}");
                }
            }

        Assert.True(corpos > 8, $"Só achei {corpos} corpos de e-mail — a varredura parou de enxergar.");
        Assert.True(culpados.Count == 0, "Texto digitado entrando cru em e-mail:\n  " + string.Join("\n  ", culpados));
    }

    // ── O link da transmissão ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("https://youtube.com/live/abc", "https://youtube.com/live/abc")]
    [InlineData("  youtube.com/live/abc ", "https://youtube.com/live/abc")]
    [InlineData("http://camera.clube.com.br/1", "http://camera.clube.com.br/1")]
    [InlineData("javascript:void(0)", null)]
    [InlineData("data:text/html,oi", null)]
    [InlineData("na quadra 2", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Link_da_transmissao_e_endereco_de_pagina(string? digitado, string? esperado) =>
        Assert.Equal(esperado, TransmissaoDaQuadra.Endereco(digitado));

    [Fact]
    public async Task Link_que_nao_e_endereco_nao_entra_e_o_placar_nao_se_perde()
    {
        using var ctx = TestInfra.NovoContexto();
        var (partida, organizador) = Jogo(ctx, "https://youtube.com/live/antigo");

        var controller = TestInfra.NovoPartidasController(ctx, organizador.Id);
        await controller.ControlePlacar(partida.Id, "AoVivo", 4, 2, null, "javascript:void(0)");

        Assert.Equal((4, 2), (partida.GamesDupla1, partida.GamesDupla2));
        Assert.Equal("https://youtube.com/live/antigo", partida.LinkTransmissao);
        Assert.Contains("transmissão", (string?)controller.TempData["Erro"]);
    }

    [Fact]
    public async Task Na_largada_vale_a_mesma_regra_do_link()
    {
        using var ctx = TestInfra.NovoContexto();
        var (partida, organizador) = Jogo(ctx, null, "Agendada");

        await TestInfra.NovoPartidasController(ctx, organizador.Id)
            .ColocarNoAr(partida.Id, linkTransmissao: "javascript:void(0)");
        Assert.Equal(("AoVivo", null), (partida.Status, partida.LinkTransmissao));

        await TestInfra.NovoPartidasController(ctx, organizador.Id)
            .ColocarNoAr(partida.Id, linkTransmissao: "youtube.com/live/novo");
        Assert.Equal("https://youtube.com/live/novo", partida.LinkTransmissao);
    }

    [Fact]
    public void Nenhuma_tela_poe_o_link_da_transmissao_direto_no_href()
    {
        var culpadas = Directory.EnumerateFiles(CadaUmNoSeuTests.Pasta("Views"), "*.cshtml", SearchOption.AllDirectories)
            .Where(a => Regex.IsMatch(File.ReadAllText(a), @"href=""@[\w.]*LinkTransmissao"""))
            .Select(Path.GetFileName).ToList();

        Assert.True(culpadas.Count == 0, "Link da transmissão sem conferir em: " + string.Join(", ", culpadas));
    }

    private static (Partida, Jogador) Jogo(DbPadelContext ctx, string? link, string status = "AoVivo")
    {
        var (torneio, categoria, organizador) = TestInfra.MontarTorneio(ctx, qtdDuplas: 2, status: "Fase de Grupos");
        var duplas = ctx.Duplas.Where(d => d.CategoriaId == categoria.Id).OrderBy(d => d.Id).ToList();
        var partida = new Partida
        {
            TorneioId = torneio.Id, CategoriaId = categoria.Id, Codigo = "P1", Fase = "Grupo A", Status = status,
            Dupla1Id = duplas[0].Id, Dupla2Id = duplas[1].Id, LinkTransmissao = link,
        };
        ctx.Partidas.Add(partida);
        ctx.SaveChanges();
        return (partida, organizador);
    }

    // ── A planilha ────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+55 51", "'+55 51")]
    [InlineData("-3", "'-3")]
    [InlineData("@casa", "'@casa")]
    [InlineData("-", "-")]
    [InlineData("Ana & Bia", "Ana & Bia")]
    [InlineData("(51) 99999-0000", "(51) 99999-0000")]
    [InlineData("", "")]
    public void Celula_que_a_planilha_leria_como_conta_vai_como_texto(string valor, string esperado) =>
        Assert.Equal(esperado, CelulaDePlanilha.ComoTexto(valor));

    [Fact]
    public async Task As_planilhas_do_site_passam_por_la()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, _, organizador) = TestInfra.MontarTorneio(ctx, qtdDuplas: 1);
        ctx.Duplas.First().Jogador1.Nome = "=Ana";
        ctx.SaveChanges();

        var arquivo = Assert.IsType<FileContentResult>(
            await TestInfra.NovoTorneiosController(ctx, organizador.Id).RelatorioDuplasCsv(torneio.Id));
        var linhas = System.Text.Encoding.UTF8.GetString(arquivo.FileContents);
        Assert.Contains("\"'=", linhas);
        Assert.DoesNotContain("\"=", linhas);

        // As outras duas, pelo código: quem escreve célula usa a mesma função.
        foreach (var fonte in new[] { "Controllers/PagamentosController.cs", "Services/ListaDeJogosCompartilhavel.cs" })
            Assert.Contains("CelulaDePlanilha.ComoTexto(",
                File.ReadAllText(Path.Combine(CadaUmNoSeuTests.Pasta(""), fonte)));
    }
}
