using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using static Padelizou.Services.ProximasFasesDaChave;

namespace Padelizou.Tests;

// A FINAL NUNCA VEM ANTES DE JOGO DE GRUPO.
//
// 🗣️ Felipe, 02/12/2026, com o print da 3ª Etapa EPT (torneio 32): a Final da 4ª e a da 7ª às
// 21h20 de sábado e jogos de grupo de outras categorias às 08h de domingo — *"aqui tem chave
// depois de final, isso nao pode, as finais tem q seguir o padrão, e ir pro final do torneio"*;
// e depois: *"a final nunca pode ser antes de jogo de grupo"*.
//
// A régua do retardatário (OrdemDasFases.FimDoBloco, 09/09/2026) continua valendo pras outras
// eliminatórias — a noite de sábado não fica vazia por causa de um grupo de domingo —, mas a
// FINAL espera o último jogo de grupo do torneio inteiro. Mesmos três lugares: grade, prévia e
// Conferir grade.
public class FinalDepoisDosGruposTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4);
    private static readonly DateTime Sabado = new(2026, 12, 5);
    private static readonly DateTime Domingo = new(2026, 12, 6);
    private static readonly TimeSpan FimDoDia = new(23, 0, 0);
    private static readonly TimeSpan Abertura = new(8, 0, 0);
    private const int Duracao = 50;

    private static IEnumerable<DateTime> Rodadas(DateTime de, DateTime ate)
    {
        for (var h = de; h <= ate; h = h.AddMinutes(Duracao)) yield return h;
    }

    private static DateTime UltimoGrupoDeSabado => Sabado.AddHours(16).AddMinutes(20);
    // O jogo de grupo de domingo — três deles, menos que uma rodada das 6 quadras do torneio.
    private static DateTime UltimoGrupoDeDomingo => Domingo.AddHours(8).AddMinutes(50);

    private static List<VagaOcupada> GruposReais() =>
        Rodadas(Sabado.AddHours(8), UltimoGrupoDeSabado)
            .SelectMany(h => new[] { new VagaOcupada(h, null, "Grupo A"), new VagaOcupada(h, null, "Grupo B") })
            .Append(new VagaOcupada(Domingo.AddHours(8), null, "Grupo C"))
            .Append(new VagaOcupada(Domingo.AddHours(8), null, "Grupo C"))
            .Append(new VagaOcupada(UltimoGrupoDeDomingo, null, "Grupo C"))
            .ToList();

    [Fact]
    public void A_previa_poe_a_final_depois_do_ultimo_jogo_de_grupo()
    {
        var cadeia = ProximasFasesDaChave.MontarDosGrupos(
            new[] { "Grupo A", "Grupo B" }, 2, UltimoGrupoDeSabado, "4ª");

        var jogos = ProximasFasesDaChave.Agendar(
            new[] { cadeia },
            new ConfiguracaoDaGrade(Duracao, 6, Array.Empty<string>(), FimDoDia, Abertura),
            GruposReais());

        var final = Assert.Single(jogos, j => j.Fase == "Final");
        Assert.True(final.Horario > UltimoGrupoDeDomingo,
            $"a Final da 4ª ficou {final.Horario:dd/MM HH:mm}, antes do jogo de grupo de {UltimoGrupoDeDomingo:dd/MM HH:mm}");

        // E a semi continua aproveitando a noite de sábado (a régua do retardatário).
        Assert.All(jogos.Where(j => j.Fase == "Semifinal"),
            s => Assert.True(s.Horario < Domingo, $"a Semifinal foi pra {s.Horario:dd/MM HH:mm}"));
    }

    private static Torneio Torneio() => new()
    {
        Nome = "Er", Codigo = "ER",
        DataInicio = Sexta, DataFim = Domingo,
        QuantidadeQuadras = 6,
        TempoPrevistoPartidaMinutos = Duracao,
        HoraInicioDoDia = new TimeSpan(18, 0, 0),
        HoraInicioDiasSeguintes = Abertura,
        HoraFimDoDia = FimDoDia,
    };

    private static Partida Jogo(int categoria, int d1, int d2, DateTime? quando, string fase, string? quadra = null) =>
        new() { Codigo = "X", Fase = fase, CategoriaId = categoria, Dupla1Id = d1, Dupla2Id = d2,
                HorarioPrevisto = quando, NomeQuadra = quadra, Status = "Agendada" };

    [Fact]
    public void A_grade_poe_a_final_depois_do_ultimo_jogo_de_grupo()
    {
        var jaMarcados = Rodadas(Sabado.AddHours(8), UltimoGrupoDeSabado)
            .Select(h => Jogo(1, 11, 12, h, "Grupo A", "Q1"))
            .Append(Jogo(1, 13, 14, UltimoGrupoDeDomingo, "Grupo B", "Q1"))
            // A categoria 2 jogou a semi às 18h de sábado.
            .Append(Jogo(2, 21, 22, Sabado.AddHours(18), "Semifinal", "Q2"))
            .Append(Jogo(2, 23, 24, Sabado.AddHours(18), "Semifinal", "Q1"))
            .ToList();

        var final = Jogo(2, 21, 23, null, "Final");

        var ocupantes = new Dictionary<int, int[]>
        {
            [11] = new[] { 111, 112 }, [12] = new[] { 121, 122 }, [13] = new[] { 131, 132 }, [14] = new[] { 141, 142 },
            [21] = new[] { 211, 212 }, [22] = new[] { 221, 222 }, [23] = new[] { 231, 232 }, [24] = new[] { 241, 242 },
        };

        LevasDaGrade.Encaixar(Torneio(), new List<Partida> { final }, Sexta.AddHours(18), jaMarcados,
            new LevasDaGrade.Restricoes(ocupantes, new[] { "Q1", "Q2" }));

        Assert.NotNull(final.HorarioPrevisto);
        Assert.True(final.HorarioPrevisto > UltimoGrupoDeDomingo,
            $"a Final ficou {final.HorarioPrevisto:dd/MM HH:mm}, antes do jogo de grupo de {UltimoGrupoDeDomingo:dd/MM HH:mm}");
    }

    private static Dupla Dupla(int id, int j1, int j2) =>
        new() { Id = id, Jogador1Id = j1, Jogador2Id = j2, Categoria = new Categoria { Id = 1, Nome = "4ª", Codigo = "C4" } };

    // Trocada na mão (a reserva do organizador vale), a final antes de jogo de grupo fica — mas o
    // Conferir grade avisa.
    [Fact]
    public void Conferir_grade_avisa_a_final_antes_de_jogo_de_grupo()
    {
        var duplas = new[] { Dupla(1, 10, 11), Dupla(2, 20, 21), Dupla(3, 30, 31), Dupla(4, 40, 41) };

        var jogos = Rodadas(Sabado.AddHours(8), UltimoGrupoDeSabado)
            .Select(h => Jogo(1, 1, 2, h, "Grupo A"))
            .Append(Jogo(1, 3, 4, UltimoGrupoDeDomingo, "Grupo B"))
            .Append(Jogo(1, 1, 3, Sabado.AddHours(21).AddMinutes(20), "Final"))
            .ToList();

        var achados = AuditoriaDaGrade.Conferir(Torneio(), jogos, duplas, SedesDoTorneio.Nenhuma);

        var achado = Assert.Single(achados, a => a.Regra == AuditoriaDaGrade.FaseForaDeOrdem);
        Assert.Contains("Final", achado.Descricao);
        Assert.Contains("06/12 às 08:50", achado.Descricao);
    }

    // ⚠️ E QUANDO A ORDEM ENTRE CATEGORIAS CEDE (11/11/2026), A FINAL NÃO CEDE JUNTO.
    // 🗣️ Felipe, refeito o sorteio do torneio 32: *"continuou igual"* — a Final da 4ª às 21h20 de
    // sábado e jogos de grupo no domingo de manhã. Com a ordem inteira, nove jogos de grupo no
    // domingo seguravam TODO o mata-mata e não cabia até 18h50; a prévia então refazia SEM barreira
    // nenhuma entre categorias, e a final voltava pro sábado. Cede a ordem das outras fases; a
    // final continua depois do último jogo de grupo. Mesmo cenário do teste de 11/11
    // (GradeNuncaPassaDoFimDoTorneioTests.Mata_mata_de_quem_acabou_os_grupos_nao_espera...).
    [Fact]
    public async Task Quando_a_ordem_entre_categorias_cede_a_final_continua_depois_do_ultimo_grupo()
    {
        var sabado = new DateTime(2026, 11, 14);
        var ctx = TestInfra.NovoContexto();
        var (torneio, _, org) = TestInfra.MontarTorneio(ctx, 6);
        torneio.DataInicio = sabado;
        torneio.DataFim = sabado.AddDays(1);
        torneio.HoraInicioDoDia = new TimeSpan(10, 0, 0);
        torneio.HoraInicioDiasSeguintes = new TimeSpan(10, 0, 0);
        torneio.HoraFimDoDia = new TimeSpan(21, 0, 0);
        torneio.HorariosPorDia = $"{sabado.AddDays(1):yyyy-MM-dd}=10:00-11:40";
        torneio.QuantidadeQuadras = 1;
        torneio.TempoPrevistoPartidaMinutos = 50;
        ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = "Quadra A" });
        var outra = new Categoria { Nome = "Outra", Codigo = "OUT", Torneio = torneio };
        ctx.Categorias.Add(outra);
        for (int i = 0; i < 3; i++)
        {
            var j1 = TestInfra.NovoJogador(700 + i * 2); var j2 = TestInfra.NovoJogador(701 + i * 2);
            ctx.Jogadores.AddRange(j1, j2);
            ctx.Duplas.Add(new Dupla { Categoria = outra, Jogador1 = j1, Jogador2 = j2,
                ImpedimentoSabadoManha = i == 0, ImpedimentoSabadoTarde = i == 0 });
        }
        await ctx.SaveChangesAsync();

        await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(torneio.Id);
        await TestInfra.NovoTorneiosController(ctx, org.Id).AprovarChaves(torneio.Id, avisarJogadores: false);

        var ultimoGrupo = ctx.Partidas.AsNoTracking()
            .Where(p => p.TorneioId == torneio.Id && p.HorarioPrevisto != null).AsEnumerable()
            .Where(p => FasesTorneio.EhFaseDeGrupos(p.Fase)).Max(p => p.HorarioPrevisto!.Value);
        var finais = ctx.ReservasDeHorario.AsNoTracking()
            .Where(r => r.Categoria.TorneioId == torneio.Id && r.Fase == "Final").ToList();

        Assert.NotEmpty(finais);
        Assert.All(finais, f => Assert.True(f.Horario > ultimoGrupo,
            $"Final prometida pra {f.Horario:ddd dd/MM HH:mm}, antes do jogo de grupo de {ultimoGrupo:ddd dd/MM HH:mm}"));
    }
}
