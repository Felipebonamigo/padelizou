using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// UM REGISTRO TORTO NÃO PODE PARAR O SERVIÇO PRA TODO MUNDO.
//
// Os serviços de fundo passam por uma lista e gravam item a item no MESMO contexto do banco. Dois
// tinham `try` por item, mas o item recusado continuava pendurado no contexto: a gravação seguinte
// levava ele junto e era recusada também, e daí em diante nenhuma outra categoria (ou partida)
// daquela passada entrava. Os outros dois nem `try` por item tinham.
public class UmRegistroTortoNaoParaOsOutrosTests
{
    [Fact]
    public async Task Varredura_da_chave_segue_pra_proxima_categoria()
    {
        int torta = 0;
        var recusa = new BancoQueRecusa(c => c.ChangeTracker.Entries<Partida>()
            .Any(e => e.State == EntityState.Added && e.Entity.CategoriaId == torta)) { Ligado = false };
        using var ctx = BancoQueRecusa.Contexto("varredura-" + Guid.NewGuid(), recusa);

        var categorias = new List<int>();
        for (int i = 0; i < 2; i++)
        {
            var (torneio, categoria, org) = TestInfra.MontarTorneio(ctx, 8);
            torneio.QuantidadeQuadras = 2;
            torneio.TempoPrevistoPartidaMinutos = 30;
            ctx.Quadras.AddRange(new Quadra { TorneioId = torneio.Id, Nome = "Q1" }, new Quadra { TorneioId = torneio.Id, Nome = "Q2" });
            await ctx.SaveChangesAsync();
            await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(torneio.Id);
            await TestInfra.NovoTorneiosController(ctx, org.Id).AprovarChaves(torneio.Id);
            var jogos = await ctx.Partidas.Where(p => p.CategoriaId == categoria.Id).OrderBy(p => p.Id).ToListAsync();
            for (int j = 0; j < jogos.Count; j++)
                await TestInfra.FinalizarComPlacarAsync(ctx, TestInfra.NovoTorneiosController(ctx, org.Id), jogos[j], 9, new[] { 0, 7, 2, 5, 1, 6 }[j % 6]);
            categorias.Add(categoria.Id);
        }

        // As duas chamadas do robô se perderam, e a primeira categoria tem algo que o banco recusa.
        ctx.Partidas.RemoveRange(ctx.Partidas.Where(p => !(p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo "))));
        await ctx.SaveChangesAsync();
        torta = categorias[0];
        recusa.Ligado = true;

        await TestInfra.NovaVarreduraDaChave(ctx).PassarAsync(default);

        Assert.Equal(1, recusa.Recusas);
        Assert.True(await ctx.Partidas.AnyAsync(p => p.CategoriaId == categorias[1]
                                                  && !(p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo "))));
    }

    [Fact]
    public async Task Varredura_do_padelimetro_segue_pra_proxima_partida()
    {
        var agora = new DateTime(2026, 11, 13, 20, 0, 0);
        int torta = 0;
        var recusa = new BancoQueRecusa(c => c.ChangeTracker.Entries<HistoricoDePadelimetro>()
            .Any(e => e.State == EntityState.Added && e.Entity.PartidaId == torta)) { Ligado = false };
        using var ctx = BancoQueRecusa.Contexto("padelimetro-" + Guid.NewGuid(), recusa);

        var partidas = new List<Partida>();
        for (int i = 0; i < 2; i++)
        {
            var torneio = new Torneio { Nome = $"T{i}", Codigo = $"TRT{i}", Status = "Em Andamento", DataInicio = agora.Date };
            var categoria = new Categoria { Nome = "5ª Categoria Masculina", Codigo = $"C{i}", Torneio = torneio };
            var j = Enumerable.Range(1, 4).Select(n => new Jogador { Nome = $"J{i}{n}", Cpf = $"6660000{i}0{n:00}" }).ToArray();
            var d1 = new Dupla { Categoria = categoria, Jogador1 = j[0], Jogador2 = j[1] };
            var d2 = new Dupla { Categoria = categoria, Jogador1 = j[2], Jogador2 = j[3] };
            ctx.AddRange(d1, d2);
            await ctx.SaveChangesAsync();
            var p = new Partida
            {
                CategoriaId = categoria.Id, TorneioId = torneio.Id, Dupla1Id = d1.Id, Dupla2Id = d2.Id, Codigo = $"P{i}",
                Status = "Finalizada", Fase = "Fase de Grupos", GamesDupla1 = 6, GamesDupla2 = 2, SetsDupla1 = 1, SetsDupla2 = 0,
                VencedorId = d1.Id, HorarioFimReal = agora.AddMinutes(-60 + i), PlacarMarcadoEm = agora.AddMinutes(-60 + i),
            };
            ctx.Partidas.Add(p);
            await ctx.SaveChangesAsync();
            partidas.Add(p);
        }
        torta = partidas[0].Id;
        recusa.Ligado = true;

        var aplicadas = await new VarreduraDoPadelimetro(ctx, new PadelimetroService(ctx),
            NullLogger<VarreduraDoPadelimetro>.Instance).PassarAsync(agora, default);

        Assert.Equal(new[] { partidas[1].Id }, aplicadas);
    }

    [Fact]
    public async Task Lembrete_do_jogo_da_semana_segue_pra_proxima_panelinha()
    {
        using var ctx = TestInfra.NovoContexto();
        var daqui = DateTime.Now.AddHours(3);
        var grupos = new List<GrupoPrivado>();
        for (int i = 1; i <= 2; i++)
        {
            var membro = new Jogador { Nome = $"Membro {i}", Cpf = $"8880000000{i}", Login = $"lemb{i}", NotificarAvisoJogo = true };
            ctx.Jogadores.Add(membro);
            await ctx.SaveChangesAsync();
            var grupo = new GrupoPrivado
            {
                Nome = $"Grupo {i}", CodigoConvite = $"LEMB0{i}", AdministradorId = membro.Id, EnviarLembrete24h = true,
                DiaSemanaFixo = (int)daqui.DayOfWeek, HorarioFixo = daqui.TimeOfDay,
            };
            ctx.GruposPrivados.Add(grupo);
            await ctx.SaveChangesAsync();
            ctx.JogadoresGrupo.Add(new JogadorGrupo { GrupoId = grupo.Id, JogadorId = membro.Id });
            await ctx.SaveChangesAsync();
            grupos.Add(grupo);
        }

        var deVerdade = new SessaoGrupoService(ctx);
        var sessoes = Substitute.For<ISessaoGrupoService>();
        sessoes.ObterOuCriarSessaoAsync(Arg.Is<GrupoPrivado>(g => g != null && g.Id == grupos[0].Id), null)
            .Returns<Task<SessaoGrupo>>(_ => throw new DbUpdateException("recusado"));
        sessoes.ObterOuCriarSessaoAsync(Arg.Is<GrupoPrivado>(g => g != null && g.Id == grupos[1].Id), null)
            .Returns(c => deVerdade.ObterOuCriarSessaoAsync(c.Arg<GrupoPrivado>(), null));
        var push = Substitute.For<IPushNotificationService>();

        await LembreteJogoBackgroundService.VarrerAsync(ctx, sessoes, push, NullLogger.Instance);

        await push.ReceivedWithAnyArgs(1).EnviarParaJogadorAsync(default, default!, default!);
    }

    [Fact]
    public async Task Cancelamento_por_plano_vencido_segue_pro_proximo_professor()
    {
        var agora = new DateTime(2026, 10, 1, 11, 0, 0);
        int torto = 0;
        var recusa = new BancoQueRecusa(c => c.ChangeTracker.Entries<Aula>()
            .Any(e => e.State == EntityState.Modified && e.Entity.ProfessorId == torto)) { Ligado = false };
        var banco = "cancelamento-" + Guid.NewGuid();
        using var ctx = BancoQueRecusa.Contexto(banco, recusa);
        var professores = new List<int>();
        for (int i = 1; i <= 2; i++)
        {
            var prof = new Jogador
            {
                Nome = $"Prof {i}", Login = $"prof{i}", Cpf = $"5550000000{i}", IsProfessor = true,
                PlanoProfessor = PlanoDoProfessor.Assinante, AssinaturaProfessorPagaAte = new DateTime(2026, 9, 1),
            };
            ctx.Jogadores.Add(prof);
            await ctx.SaveChangesAsync();
            var local = new LocalAula { ProfessorId = prof.Id, Nome = "Quadra", PrecoPadrao = 100, Ativo = true };
            ctx.LocaisAula.Add(local);
            await ctx.SaveChangesAsync();
            ctx.Aulas.Add(new Aula
            {
                ProfessorId = prof.Id, LocalAulaId = local.Id, DataHora = agora.AddDays(3), Preco = 100,
                NomeAlunoAvulso = "Visitante", Status = PoliticaAula.Confirmada,
            });
            await ctx.SaveChangesAsync();
            professores.Add(prof.Id);
        }
        torto = professores[0];
        recusa.Ligado = true;

        var total = await CancelamentoPorBloqueioBackgroundService.VarrerAsync(ctx, Substitute.For<IPushNotificationService>(),
            new PlanoProfessorSettings { BloqueioAPartirDe = new DateTime(2026, 1, 1) }, agora);

        Assert.Equal(1, total);
        using var leitura = BancoQueRecusa.Contexto(banco);
        Assert.Equal(PoliticaAula.Cancelada, (await leitura.Aulas.SingleAsync(a => a.ProfessorId == professores[1])).Status);
        Assert.Equal(PoliticaAula.Confirmada, (await leitura.Aulas.SingleAsync(a => a.ProfessorId == professores[0])).Status);
    }
}
