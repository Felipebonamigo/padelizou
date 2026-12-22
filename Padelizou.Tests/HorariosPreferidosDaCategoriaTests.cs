using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// CATEGORIA COM REGRA PRÓPRIA — PR 3: "TENTAR COLOCAR ESSES JOGOS ENTRE OS HORÁRIOS" (01/12/2026).
// 🗣️ Felipe: *"adicione um 'tentar colocar esses jogos entre os horários:' igual dos impedimentos,
// para poder colocar mais ou menos o horário que quiser esses jogos — é uma categoria mais 'de
// zoeira'"*. Vale pra toda dupla da categoria pela MESMA porta do "pode jogar entre" da dupla
// (ConcentracaoDeJogos.Da): fase de grupos, e cede no aperto.
public class HorariosPreferidosDaCategoriaTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4, 18, 0, 0);

    private static (Torneio, Dupla) Montar(string? preferidos)
    {
        var t = new Torneio { Id = 1, Nome = "T", Codigo = "T", DataInicio = Sexta, DataFim = Sexta.Date.AddDays(2) };
        var c = new Categoria { Id = 1, Nome = "Professor e Aluno", Codigo = "PA", Torneio = t, HorariosPreferidos = preferidos };
        var d = new Dupla { Id = 7, Jogador1Id = 1, Jogador2Id = 2, Categoria = c };
        c.Duplas.Add(d);
        t.Categorias.Add(c);
        return (t, d);
    }

    [Fact]
    public void Le_as_faixas_gravadas()
    {
        var faixas = HorariosPreferidosDaCategoria.Ler("2026-12-05T20:00/2026-12-05T23:00;2026-12-06T09:00/2026-12-06T11:00");
        Assert.Equal(new[]
        {
            (new DateTime(2026, 12, 5, 20, 0, 0), new DateTime(2026, 12, 5, 23, 0, 0)),
            (new DateTime(2026, 12, 6, 9, 0, 0), new DateTime(2026, 12, 6, 11, 0, 0)),
        }, faixas);
    }

    [Fact]
    public void Texto_torto_nao_vira_faixa_e_nao_derruba_nada()
    {
        Assert.Empty(HorariosPreferidosDaCategoria.Ler("lixo;2026-12-05T23:00/2026-12-05T20:00;"));
        Assert.Empty(HorariosPreferidosDaCategoria.Ler(null));
    }

    [Fact]
    public void A_dupla_da_categoria_so_fica_livre_dentro_da_faixa()
    {
        var (t, d) = Montar("2026-12-05T20:00/2026-12-05T23:00");

        var proibido = ConcentracaoDeJogos.PorDupla(t)[d.Id];

        bool Proibido(DateTime h) => proibido.Any(j => h >= j.Inicio && h < j.Fim);
        Assert.True(Proibido(new DateTime(2026, 12, 4, 19, 0, 0)));
        Assert.False(Proibido(new DateTime(2026, 12, 5, 21, 0, 0)));
        Assert.True(Proibido(new DateTime(2026, 12, 6, 9, 0, 0)));
    }

    [Fact]
    public void A_grade_vai_ate_a_faixa_pra_que_ela_aconteca()
    {
        var (t, d) = Montar("2026-12-06T15:00/2026-12-06T18:00");
        Assert.Equal(new DateTime(2026, 12, 6, 18, 0, 0), ConcentracaoDeJogos.AteQuandoAGradePrecisaIr(t, new[] { d }));
    }

    [Fact]
    public void Categoria_sem_faixa_nao_muda_nada()
    {
        var (t, d) = Montar(null);
        Assert.False(ConcentracaoDeJogos.PorDupla(t).ContainsKey(d.Id));
    }

    // Ponta a ponta: o sorteio de verdade (GerarChaves) põe os jogos da categoria na faixa dela.
    [Fact]
    public async Task O_sorteio_poe_os_jogos_da_categoria_dentro_da_faixa()
    {
        using var ctx = TestInfra.NovoContexto();
        var (torneio, cat, org) = TestInfra.MontarTorneio(ctx, 4);
        torneio.DataInicio = new DateTime(2026, 12, 5, 8, 0, 0);
        torneio.DataFim = new DateTime(2026, 12, 6);
        torneio.QuantidadeQuadras = 2;
        torneio.TempoPrevistoPartidaMinutos = 60;
        torneio.HoraInicioDoDia = new TimeSpan(8, 0, 0);
        torneio.HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0);
        torneio.HoraFimDoDia = new TimeSpan(22, 0, 0);
        cat.TodosContraTodos = true;
        cat.HorariosPreferidos = "2026-12-05T18:00/2026-12-05T21:00";
        ctx.SaveChanges();

        await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(torneio.Id);

        var horarios = ctx.Partidas.Where(p => p.CategoriaId == cat.Id).Select(p => p.HorarioPrevisto).ToList();
        Assert.Equal(6, horarios.Count);
        Assert.All(horarios, h => Assert.True(h >= new DateTime(2026, 12, 5, 18, 0, 0) && h < new DateTime(2026, 12, 5, 21, 0, 0),
            $"jogo às {h:dd/MM HH:mm}, fora da faixa da categoria"));
    }
}
