using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// O SORTEIO NÃO PÕE NO MESMO GRUPO DUAS DUPLAS SEM HORÁRIO EM COMUM (03/12/2026).
//
// 🗣️ Felipe, no torneio 32: *"eu havia solicitado para evitar os impedimentos, como critério, por
// que manteve impedimentos mesmo após o sorteio?"* — e, aprovando a proposta: *"ok, faça essa
// proposta, e deixe pronto para os próximos"*.
//
// 🕳️ Na 5ª Masculina o sorteio (só ranking, por faixas) pôs no Grupo B a 1091 (impedimento na
// sexta) e a 1122 (não pode o sábado inteiro). Os grupos acabam antes do mata-mata de sábado à
// noite, então aquele jogo tinha ZERO horários possíveis — nenhuma grade resolveria. Trocar a
// 1122 com qualquer dupla da MESMA faixa de outro grupo resolvia, sem mexer nos cabeças.
public class GruposSemConflitoTests
{
    private static readonly DateTime Sexta = new(2026, 12, 4);

    private static Torneio TorneioSextaASabado(int quadras = 2) => new()
    {
        Id = 1, Nome = "T", Codigo = "T1",
        DataInicio = Sexta, DataFim = Sexta.AddDays(1),
        HoraInicioDoDia = new TimeSpan(18, 0, 0), HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0),
        HoraFimDoDia = new TimeSpan(23, 0, 0),
        QuantidadeQuadras = quadras, TempoPrevistoPartidaMinutos = 50,
    };

    private static Dupla D(int id) => new() { Id = id, Categoria = new Categoria { Id = 1, Nome = "5ª", Codigo = "C5" } };

    // ── ATÉ ONDE OS GRUPOS PODEM IR ──────────────────────────────────────────────────────────

    // Sexta 18:00–23:00 (7 horários) + sábado 08:00–23:00 (19) com 2 quadras = 52 vagas. Com 8
    // vagas guardadas pro mata-mata, os grupos têm 44: até sábado 19:40.
    [Fact]
    public void Os_grupos_vao_ate_onde_o_mata_mata_ainda_cabe_depois()
    {
        var horarios = GruposSemConflito.HorariosDaFaseDeGrupos(TorneioSextaASabado(), 8, SedesDoTorneio.Nenhuma);

        Assert.NotNull(horarios);
        Assert.Equal(Sexta.AddHours(18), horarios!.First());
        Assert.Equal(Sexta.AddDays(1).AddHours(19).AddMinutes(40), horarios.Last());
        Assert.Equal(22, horarios.Count);
    }

    // Sem o último dia não há fim de grade — e sem fim não há conta honesta. Não ajusta nada.
    [Fact]
    public void Sem_data_final_nao_ha_janela()
    {
        var torneio = TorneioSextaASabado();
        torneio.DataFim = null;

        Assert.Null(GruposSemConflito.HorariosDaFaseDeGrupos(torneio, 8, SedesDoTorneio.Nenhuma));
    }

    // ── O PAR SEM HORÁRIO ────────────────────────────────────────────────────────────────────

    [Fact]
    public void Sem_sexta_contra_sem_sabado_nao_tem_horario_em_comum()
    {
        var torneio = TorneioSextaASabado();
        var semSexta = D(1); semSexta.ImpedimentoSextaNoite = true;
        var semSabado = D(2);
        semSabado.HorariosDoOrganizador.Add(new HorarioDaDupla
            { PodeJogar = false, Inicio = Sexta.AddDays(1), Fim = Sexta.AddDays(2) });
        var livre = D(3);

        var custo = GruposSemConflito.Custo(torneio,
            GruposSemConflito.HorariosDaFaseDeGrupos(torneio, 8, SedesDoTorneio.Nenhuma)!);

        Assert.Equal(GruposSemConflito.SemHorario, custo(semSexta, semSabado));
        Assert.Equal(0, custo(semSexta, livre));
        Assert.Equal(0, custo(semSabado, livre));
    }

    // "Os 2 jogos na sexta" contra impedimento na sexta: há horário sem impedimento (o sábado),
    // mas não pro pedido da outra. Pesa menos que o impedimento — é o favor, não a promessa.
    [Fact]
    public void Concentracao_que_nao_cabe_pesa_menos_que_impedimento()
    {
        var torneio = TorneioSextaASabado();
        var semSexta = D(1); semSexta.ImpedimentoSextaNoite = true;
        var soSexta = D(2); soSexta.ConcentrarJogosEm = TurnoDeConcentracao.SextaNoite;

        var custo = GruposSemConflito.Custo(torneio,
            GruposSemConflito.HorariosDaFaseDeGrupos(torneio, 8, SedesDoTorneio.Nenhuma)!);

        Assert.Equal(GruposSemConflito.ForaDoPedido, custo(semSexta, soSexta));
        Assert.True(GruposSemConflito.ForaDoPedido < GruposSemConflito.SemHorario);
    }

    // ── A TROCA ──────────────────────────────────────────────────────────────────────────────

    // Três grupos por faixa: A = 1,6,9 · B = 2,5,8 · C = 3,4,7 (posição = faixa). O par 2×5 não
    // tem horário. A troca é na MESMA posição (mesma faixa) e nunca mexe no cabeça (posição 0).
    [Fact]
    public void Troca_na_mesma_faixa_separa_o_par_sem_mexer_nos_cabecas()
    {
        var d = Enumerable.Range(1, 9).ToDictionary(i => i, D);
        var grupos = new List<List<Dupla>>
        {
            new() { d[1], d[6], d[9] },
            new() { d[2], d[5], d[8] },
            new() { d[3], d[4], d[7] },
        };
        int Custo(Dupla a, Dupla b) =>
            (a.Id, b.Id) is (2, 5) or (5, 2) ? GruposSemConflito.SemHorario : 0;

        var resultado = GruposSemConflito.Ajustar(grupos, 0, Custo);

        Assert.DoesNotContain(grupos, g => g.Contains(d[2]) && g.Contains(d[5]));
        Assert.Equal(new[] { 1, 2, 3 }, grupos.Select(g => g[0].Id));                  // cabeças no lugar
        var faixa = new Dictionary<int, int> { [1] = 0, [2] = 0, [3] = 0, [4] = 1, [5] = 1, [6] = 1, [7] = 2, [8] = 2, [9] = 2 };
        foreach (var g in grupos)
            for (int k = 0; k < g.Count; k++) Assert.Equal(k, faixa[g[k].Id]);         // cada um na sua faixa
        Assert.Single(resultado.Trocas);
        Assert.Empty(resultado.SemHorarioComum);
    }

    // Quando nenhuma troca resolve, nada se mexe à toa e o par sobra pra tela avisar.
    [Fact]
    public void Sem_troca_que_resolva_o_par_e_devolvido_pra_avisar()
    {
        var d = Enumerable.Range(1, 6).ToDictionary(i => i, D);
        var grupos = new List<List<Dupla>> { new() { d[1], d[4], d[6] }, new() { d[2], d[3], d[5] } };
        // O 4 não tem horário com NINGUÉM.
        int Custo(Dupla a, Dupla b) => a.Id == 4 || b.Id == 4 ? GruposSemConflito.SemHorario : 0;

        var resultado = GruposSemConflito.Ajustar(grupos, 0, Custo);

        Assert.Empty(resultado.Trocas);
        Assert.Equal(new[] { 1, 4, 6 }, grupos[0].Select(x => x.Id));
        Assert.NotEmpty(resultado.SemHorarioComum);
    }

    // Os grupos de 2 do começo (os melhores do ranking quando o total não fecha em 3) são todos
    // cabeças: ficam fora da troca.
    [Fact]
    public void Grupos_de_cabecas_antes_da_faixa_nao_entram_na_troca()
    {
        var d = Enumerable.Range(1, 8).ToDictionary(i => i, D);
        var grupos = new List<List<Dupla>>
        {
            new() { d[1], d[2] },                 // chave direta dos dois melhores
            new() { d[3], d[6], d[7] },
            new() { d[4], d[5], d[8] },
        };
        // O 2 não joga com o 1 — mas o grupo dele é de cabeças, e não se mexe.
        int Custo(Dupla a, Dupla b) => (a.Id, b.Id) is (1, 2) or (2, 1) ? GruposSemConflito.SemHorario : 0;

        GruposSemConflito.Ajustar(grupos, 1, Custo);

        Assert.Equal(new[] { 1, 2 }, grupos[0].Select(x => x.Id));
    }

    // ── PELO SORTEIO DE VERDADE ──────────────────────────────────────────────────────────────

    // 9 duplas com cabeça escolhido 1..9 (ordem fixa): Grupo B = 2, 5, 8. A 2 não joga sexta, a 5
    // não joga sábado — o torneio é sexta e sábado. Depois do sorteio as duas estão separadas, os
    // cabeças continuam em A, B e C, e a tela conta a troca.
    [Fact]
    public async Task O_sorteio_separa_quem_nao_tem_horario_em_comum_e_avisa()
    {
        using var ctx = TestInfra.NovoContexto();
        var org = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        ctx.Jogadores.Add(org);
        var torneio = TorneioSextaASabado();
        torneio.Id = 0;
        torneio.Status = "Chaves em Sorteio";
        ctx.Torneios.Add(torneio);
        var categoria = new Categoria { Nome = "5ª Categoria Masculina", Codigo = "C5M", Torneio = torneio };
        ctx.Categorias.Add(categoria);
        await ctx.SaveChangesAsync();
        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = org.Id });

        var duplas = new List<Dupla>();
        for (int i = 1; i <= 9; i++)
        {
            var j1 = TestInfra.NovoJogador(i * 2 + 10); var j2 = TestInfra.NovoJogador(i * 2 + 11);
            ctx.Jogadores.AddRange(j1, j2);
            var dupla = new Dupla { Categoria = categoria, Jogador1 = j1, Jogador2 = j2, CabecaDeChave = i };
            duplas.Add(dupla);
            ctx.Duplas.Add(dupla);
        }
        duplas[1].ImpedimentoSextaNoite = true;                                          // a 2
        duplas[4].HorariosDoOrganizador.Add(new HorarioDaDupla                         // a 5
            { PodeJogar = false, Inicio = Sexta.AddDays(1), Fim = Sexta.AddDays(2) });
        await ctx.SaveChangesAsync();

        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);
        await controller.GerarChaves(torneio.Id);

        var dois = await ctx.Duplas.FindAsync(duplas[1].Id);
        var cinco = await ctx.Duplas.FindAsync(duplas[4].Id);
        Assert.NotNull(dois?.Grupo);
        Assert.NotEqual(dois!.Grupo, cinco!.Grupo);
        Assert.Equal(new[] { "A", "B", "C" }, duplas.Take(3).Select(x => x.Grupo));     // cabeças no lugar

        // O jogo 2×5 não existe mais, e ninguém joga dentro do impedimento.
        var jogos = await ctx.Partidas.Where(p => p.TorneioId == torneio.Id).ToListAsync();
        Assert.DoesNotContain(jogos, p => new[] { p.Dupla1Id, p.Dupla2Id }.OrderBy(x => x)
            .SequenceEqual(new[] { duplas[1].Id, duplas[4].Id }.OrderBy(x => x)));

        var aviso = controller.TempData["Aviso"] as string;
        Assert.NotNull(aviso);
        Assert.Contains(cinco.NomeDeExibicao, aviso);
    }
}
