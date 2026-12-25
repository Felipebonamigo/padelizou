using Padelizou.Models;
using Padelizou.Services;

namespace Padelizou.Tests;

// IMPEDIMENTO DEPOIS DO SORTEIO (02/12/2026). 🗣️ Felipe: *"faça com que o sistema tente organizar
// para que ela encaixe no horario possivel trocando com algum outro sem impedimento, mas trocando
// apenas os jogos dessa dupla com um outro, sem trocar todos"*.
public class TrocaPeloImpedimentoTests
{
    private static readonly DateTime Sab = new(2026, 7, 4);
    private static readonly TimeSpan Hora = TimeSpan.FromMinutes(50);

    // Dupla N tem as pessoas 10N+1 e 10N+2.
    private static Dictionary<int, int[]> Ocupantes(params int[] duplas) =>
        duplas.ToDictionary(d => d, d => new[] { d * 10 + 1, d * 10 + 2 });

    private static Partida Jogo(int id, int d1, int d2, DateTime quando, string quadra, string fase = "Grupo A",
        string status = "Agendada") =>
        new() { Id = id, TorneioId = 1, Dupla1Id = d1, Dupla2Id = d2, HorarioPrevisto = quando, NomeQuadra = quadra, Fase = fase, Status = status, CategoriaId = 1 };

    private static Dictionary<int, (DateTime Inicio, DateTime Fim)[]> ManhaDe(params int[] duplas) =>
        duplas.ToDictionary(d => d, _ => new[] { (Sab.AddHours(8), Sab.AddHours(12)) });

    private static TrocaPeloImpedimento.Resultado Rodar(List<Partida> jogos, int dupla,
        Dictionary<int, (DateTime Inicio, DateTime Fim)[]> janelas) =>
        TrocaPeloImpedimento.Resolver(jogos, dupla, janelas, Ocupantes(1, 2, 3, 4, 5, 6, 7, 8), _ => Hora);

    [Fact]
    public void O_jogo_que_caiu_no_impedimento_troca_de_horario_e_quadra_com_outro_jogo()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        var outro = Jogo(2, 3, 4, Sab.AddHours(14), "Q2");

        var r = Rodar(new List<Partida> { meu, outro }, 1, ManhaDe(1));

        Assert.Equal(Sab.AddHours(14), meu.HorarioPrevisto);
        Assert.Equal("Q2", meu.NomeQuadra);
        Assert.Equal(Sab.AddHours(9), outro.HorarioPrevisto);
        Assert.Equal("Q1", outro.NomeQuadra);
        Assert.Single(r.Trocas);
        Assert.Empty(r.SemTroca);
    }

    [Fact]
    public void Nao_troca_com_jogo_de_quem_tambem_nao_pode_no_horario_de_origem()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        var deImpedido = Jogo(2, 3, 4, Sab.AddHours(14), "Q2");
        var livre = Jogo(3, 5, 6, Sab.AddHours(16), "Q1");

        Rodar(new List<Partida> { meu, deImpedido, livre }, 1, ManhaDe(1, 3));

        Assert.Equal(Sab.AddHours(16), meu.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(14), deImpedido.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(9), livre.HorarioPrevisto);
    }

    [Fact]
    public void Nao_troca_pra_um_horario_em_que_alguem_da_dupla_ja_joga()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        // dupla 2 já joga às 14h, num jogo que não serve de par (outra etapa): só ocupa.
        var outroDaDupla2 = Jogo(2, 2, 7, Sab.AddHours(14), "Q1", fase: "Quartas de Final");
        var as14 = Jogo(3, 3, 4, Sab.AddHours(14), "Q2");
        var as16 = Jogo(4, 5, 6, Sab.AddHours(16), "Q2");

        Rodar(new List<Partida> { meu, outroDaDupla2, as14, as16 }, 1, ManhaDe(1));

        Assert.Equal(Sab.AddHours(16), meu.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(14), as14.HorarioPrevisto);
    }

    [Fact]
    public void Sem_troca_possivel_nada_se_mexe_e_o_jogo_volta_na_lista()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        var tambemDeManha = Jogo(2, 3, 4, Sab.AddHours(10), "Q2");

        var r = Rodar(new List<Partida> { meu, tambemDeManha }, 1, ManhaDe(1));

        Assert.Equal(Sab.AddHours(9), meu.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(10), tambemDeManha.HorarioPrevisto);
        Assert.Same(meu, Assert.Single(r.SemTroca));
        Assert.Empty(r.Trocas);
    }

    [Fact]
    public void So_os_jogos_da_dupla_e_o_parceiro_de_troca_mudam_o_mais_perto_e_o_escolhido()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        var foraDaJanela = Jogo(2, 3, 4, Sab.AddHours(12), "Q1");
        var longe = Jogo(3, 5, 6, Sab.AddHours(18), "Q2");
        var meuDaTarde = Jogo(4, 1, 7, Sab.AddHours(15), "Q2");   // já fora do impedimento: fica

        Rodar(new List<Partida> { meu, foraDaJanela, longe, meuDaTarde }, 1, ManhaDe(1));

        Assert.Equal(Sab.AddHours(12), meu.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(9), foraDaJanela.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(18), longe.HorarioPrevisto);
        Assert.Equal(Sab.AddHours(15), meuDaTarde.HorarioPrevisto);
    }

    [Fact]
    public void Jogo_que_ja_comecou_nunca_entra_na_troca()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        var emQuadra = Jogo(2, 3, 4, Sab.AddHours(14), "Q2", status: "Em Andamento");

        var r = Rodar(new List<Partida> { meu, emQuadra }, 1, ManhaDe(1));

        Assert.Equal(Sab.AddHours(14), emQuadra.HorarioPrevisto);
        Assert.Single(r.SemTroca);
    }

    [Fact]
    public void Jogo_de_grupo_nao_troca_com_mata_mata()
    {
        // A fase segura a ordem da chave: trocar grupo com quartas poria a quartas antes do grupo.
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        var quartas = Jogo(2, 3, 4, Sab.AddHours(14), "Q2", fase: "Quartas de Final");

        var r = Rodar(new List<Partida> { meu, quartas }, 1, ManhaDe(1));

        Assert.Equal(Sab.AddHours(9), meu.HorarioPrevisto);
        Assert.Single(r.SemTroca);
    }

    // ── A VAGA É HORA, QUADRA, CLUBE E LUGAR NA LINHA (25/12/2026) ──────────────────────────────
    // Esta troca levava só hora e quadra. No torneio "por ordem" a quadra é nula e o clube do jogo é
    // tudo que diz onde ele é: o jogo ia pra hora do outro clube com o nome do clube de antes.

    [Fact]
    public void O_clube_e_o_lugar_na_linha_vao_junto_com_a_hora()
    {
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Q1");
        (meu.ClubeId, meu.OrdemNoHorario) = (1, 3);
        var outro = Jogo(2, 3, 4, Sab.AddHours(14), "Q2");
        (outro.ClubeId, outro.OrdemNoHorario) = (2, 1);

        Rodar(new List<Partida> { meu, outro }, 1, ManhaDe(1));

        Assert.Equal((2, 1), (meu.ClubeId!.Value, meu.OrdemNoHorario!.Value));
        Assert.Equal((1, 3), (outro.ClubeId!.Value, outro.OrdemNoHorario!.Value));
    }

    [Fact]
    public void Categoria_que_fica_em_casa_nao_troca_com_jogo_do_clube_alugado()
    {
        var sedes = SedesDoTorneio.Montar(clubePrincipalId: 1, minutosParaTrocarDeClube: 0,
            new[] { new Quadra { Nome = "Arena 1", ClubeId = 1 }, new Quadra { Nome = "Alugada 1", ClubeId = 2 } },
            new[]
            {
                new Categoria { Id = 1, Nome = "3ª Masculina", Codigo = "C3", PodeJogarNaSedeExtra = false },
                new Categoria { Id = 2, Nome = "5ª Masculina", Codigo = "C5" },
            });
        Assert.True(sedes.MaisDeUmClube);
        var meu = Jogo(1, 1, 2, Sab.AddHours(9), "Arena 1");
        var noAlugado = Jogo(2, 3, 4, Sab.AddHours(14), "Alugada 1");
        noAlugado.CategoriaId = 2;
        var emCasa = Jogo(3, 5, 6, Sab.AddHours(16), "Arena 1");

        TrocaPeloImpedimento.Resolver(new List<Partida> { meu, noAlugado, emCasa }, 1, ManhaDe(1),
            Ocupantes(1, 2, 3, 4, 5, 6), _ => Hora, sedes);

        Assert.Equal((Sab.AddHours(16), "Arena 1"), (meu.HorarioPrevisto!.Value, meu.NomeQuadra));
        Assert.Equal((Sab.AddHours(14), "Alugada 1"), (noAlugado.HorarioPrevisto!.Value, noAlugado.NomeQuadra));
    }
}
