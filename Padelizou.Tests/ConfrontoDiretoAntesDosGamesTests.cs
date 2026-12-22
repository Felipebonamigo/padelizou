using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// 🗣️ Mila (Er), 05/12/2026, no grupo D da 5ª masculina da 3ª Etapa EPT: *"no confronto direto,
// quem passou foi o Jonas e o Cabeça, e o sistema passou o Maickel"*. Felipe: *"pode fazer"*.
// Três duplas com 1 vitória; o saldo tira Leonardo/Vicente em 1º (+2) e deixa Jonas/Fabiano e
// Gilberto/Maickel em −1. A régua decidia pelos games a favor (16 × 15) antes do confronto direto;
// agora, sobrando DUAS empatadas em vitórias e saldo, vale quem venceu o jogo entre elas.
public class ConfrontoDiretoAntesDosGamesTests
{
    private static Dupla D(int id) => new() { Id = id, Grupo = "D", Jogador1Id = id * 10, Jogador2Id = id * 10 + 1 };

    private static Partida J(int d1, int d2, int g1, int g2) => new()
    {
        Dupla1Id = d1, Dupla2Id = d2, GamesDupla1 = g1, GamesDupla2 = g2,
        SetsDupla1 = 0, SetsDupla2 = 0, Status = "Finalizada", Fase = "Grupo D",
        VencedorId = g1 > g2 ? d1 : d2,
    };

    [Fact]
    public void O_grupo_D_da_5a_masculina_passa_jonas_e_fabiano()
    {
        Dupla jonas = D(1112), leonardo = D(1120), gilberto = D(1256);
        var jogos = new List<Partida>
        {
            J(1256, 1120, 9, 8),   // Gilberto/Maickel 9 × 8 Leonardo/Vicente
            J(1256, 1112, 7, 9),   // Gilberto/Maickel 7 × 9 Jonas/Fabiano
            J(1120, 1112, 9, 6),   // Leonardo/Vicente 9 × 6 Jonas/Fabiano
        };

        var tabela = ClassificacaoDeGrupos.Ordenar(new[] { gilberto, jonas, leonardo }, jogos, new Dictionary<int, int>());

        Assert.Equal(new[] { 1120, 1112, 1256 }, tabela.Select(l => l.Dupla.Id));
    }

    [Fact]
    public void Sem_empate_em_saldo_os_games_a_favor_nao_mudam_de_lugar()
    {
        // A régua só muda pra DUAS empatadas em vitórias E saldo; o resto continua igual.
        Dupla a = D(1), b = D(2), c = D(3);
        var jogos = new List<Partida> { J(1, 2, 9, 0), J(2, 3, 9, 8), J(3, 1, 9, 8) };
        var tabela = ClassificacaoDeGrupos.Ordenar(new[] { a, b, c }, jogos, new Dictionary<int, int>());
        // a: +9 −1 = +8; b: −9 +1 = −8; c: −1 +1 = 0
        Assert.Equal(new[] { 1, 3, 2 }, tabela.Select(l => l.Dupla.Id));
    }
}
