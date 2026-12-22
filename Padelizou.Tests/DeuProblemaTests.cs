using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// "DEU PROBLEMA?" — parte 1 (22/12/2026, mockup aprovado: *"Criar a parte 1"*): o botão, a pergunta
// e o que o sistema JÁ resolve, num lugar só. Nenhuma ação nova.
public class DeuProblemaTests
{
    private static readonly DateTime Hoje = new(2027, 1, 24);
    private static DateTime As(int hora, int dia = 0) => Hoje.AddDays(dia).AddHours(hora);

    private static Partida Jogo(int id, string status, DateTime? hora, int d1 = 1, int d2 = 2) =>
        new() { Id = id, Codigo = "J" + id, Status = status, HorarioPrevisto = hora, Dupla1Id = d1, Dupla2Id = d2 };

    // Finalizado já tem resultado (corrige-se pelo placar); jogo sem as duas duplas o W.O. recusa.
    [Fact]
    public void Wo_oferece_so_jogo_por_acabar_com_as_duas_duplas_e_o_mais_cedo_primeiro()
    {
        var jogos = new[]
        {
            Jogo(1, "Agendada", null), Jogo(2, "Agendada", As(12)), Jogo(3, "AoVivo", As(10)),
            Jogo(4, "Finalizada", As(9)), Jogo(5, "Agendada", As(11), 3, 3),
        };
        Assert.Equal([3, 2, 1], DeuProblema.PorAcabar(jogos).Select(j => j.Id));
    }

    // O InserirHorario recusa corte com jogo em quadra ou encerrado dali em diante: a tela só oferece
    // o que o servidor aceita.
    [Fact]
    public void Chuva_oferece_so_horario_que_o_servidor_aceita()
    {
        var jogos = new[]
        {
            Jogo(1, "Finalizada", As(9)), Jogo(2, "AoVivo", As(10)), Jogo(3, "Agendada", As(10)),
            Jogo(4, "Agendada", As(11)), Jogo(5, "Agendada", As(12)), Jogo(6, "Agendada", As(12)),
            Jogo(7, "Agendada", As(9, 1)),
        };
        var dia = DeuProblema.ParaEmpurrar(jogos, As(10));
        Assert.NotNull(dia);
        Assert.Equal(Hoje, dia.Data);
        Assert.Equal([TimeSpan.FromHours(11), TimeSpan.FromHours(12)], dia.Horas);

        // Hoje acabou: o próximo dia com jogo.
        Assert.Equal(Hoje.AddDays(1), DeuProblema.ParaEmpurrar([Jogo(1, "Finalizada", As(9)), Jogo(7, "Agendada", As(9, 1))], As(20))?.Data);
        Assert.Null(DeuProblema.ParaEmpurrar([Jogo(1, "Agendada", null)], As(10)));
    }

    [Fact]
    public void Quadra_parada_diz_o_que_acontece_em_cada_destino()
    {
        var parado = Jogo(1, "Agendada", As(11)); parado.NomeQuadra = "Quadra 2";
        var ocupa = Jogo(2, "Agendada", As(11)); ocupa.NomeQuadra = "Quadra 1";
        var destinos = DeuProblema.Destinos(parado, ["Quadra 1", "Quadra 2", "Quadra 3"], [parado, ocupa]);
        // A livre primeiro: trocar com a ocupada devolve um jogo pra quadra que parou.
        Assert.Equal([("Quadra 3", true), ("Quadra 1", false)], destinos.Select(d => (d.Quadra, d.Livre)));
    }

    [Fact]
    public async Task So_quem_organiza_abre_e_so_com_a_chave_no_ar()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, categoria, dono) = TestInfra.MontarTorneio(ctx, 4, "Fase de Grupos");
        var d = ctx.Duplas.OrderBy(x => x.Id).ToList();
        TestInfra.NovoJogo(ctx, categoria, d[0], d[1], "AoVivo", DateTime.Now);

        Assert.IsType<ForbidResult>(await TestInfra.NovoTorneiosController(ctx, d[0].Jogador1Id).DeuProblema(torneio.Id));
        Assert.IsType<NotFoundResult>(await TestInfra.NovoTorneiosController(ctx, dono.Id).DeuProblema(9999));

        foreach (var o in DeuProblema.Opcoes.Select(x => x.Chave).Append(null).Append("lixo"))
            Assert.IsType<ViewResult>(await TestInfra.NovoTorneiosController(ctx, dono.Id).DeuProblema(torneio.Id, o));

        torneio.Status = "Chaves em Sorteio";
        ctx.SaveChanges();
        Assert.IsType<RedirectToActionResult>(await TestInfra.NovoTorneiosController(ctx, dono.Id).DeuProblema(torneio.Id));
    }

    [Fact]
    public void O_cartao_do_dia_de_jogo_tem_o_botao_e_o_de_antes_nao()
    {
        ProximoPasso.Cartao? Cartao(string status) =>
            ProximoPasso.Montar(new Torneio { Id = 7, Nome = "Copa", Status = status, Formato = "Padrao" }, new(), As(10));
        Assert.Contains(Cartao("Fase de Grupos")?.Acoes ?? [], a => a.Destino.Acao == "DeuProblema");
        Assert.DoesNotContain(Cartao("Inscrições Abertas")?.Acoes ?? [], a => a.Destino.Acao == "DeuProblema");
    }

    // "Nada muda até você confirmar" é promessa da tela.
    [Fact]
    public void Toda_acao_da_tela_pergunta_antes()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        var views = Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views");
        var tela = TestInfra.SemComentarios(File.ReadAllText(Path.Combine(views, "Torneios", "DeuProblema.cshtml")));
        var forms = Regex.Matches(tela, @"<form\b[^>]*method=""post""[^>]*>");
        Assert.True(forms.Count >= 6);
        Assert.All(forms, f => Assert.Contains("data-confirmar=", f.Value));
    }
}
