using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// DUAS PESSOAS ABRINDO A SEMANA DA PANELINHA AO MESMO TEMPO: NINGUÉM VÊ ERRO.
//
// 🐛 Produção, 05/12/2026: `DbUpdateException em GET /Grupos/Semana`. A sessão da semana nasce no
// primeiro acesso, e o primeiro acesso costuma ser de várias pessoas juntas: o aviso do jogo
// chega pra panelinha inteira no mesmo minuto. As duas leem "ainda não existe", as duas inserem,
// e o índice único (GrupoId, DataHora) recusa a segunda. O índice está certo; quem perde a
// corrida é que tem que usar a sessão de quem chegou primeiro.
public class CorridaNaSemanaDaPanelinhaTests
{
    private static async Task<GrupoPrivado> PanelinhaAsync(string banco)
    {
        using var ctx = BancoQueRecusa.Contexto(banco);
        var membros = Enumerable.Range(1, 3)
            .Select(i => new Jogador { Nome = $"Membro {i}", Cpf = $"7770000000{i}", Login = $"corrida{i}" }).ToList();
        ctx.Jogadores.AddRange(membros);
        await ctx.SaveChangesAsync();

        var grupo = new GrupoPrivado
        {
            Nome = "Quintas no OK", CodigoConvite = "CORR01", AdministradorId = membros[0].Id,
            DiaSemanaFixo = 4, HorarioFixo = new TimeSpan(19, 0, 0),
        };
        ctx.GruposPrivados.Add(grupo);
        await ctx.SaveChangesAsync();
        ctx.JogadoresGrupo.AddRange(membros.Select(m => new JogadorGrupo { GrupoId = grupo.Id, JogadorId = m.Id }));
        await ctx.SaveChangesAsync();
        return grupo;
    }

    private static bool VaiInserir<T>(DbContext ctx) where T : class =>
        ctx.ChangeTracker.Entries<T>().Any(e => e.State == EntityState.Added);

    [Fact]
    public async Task Quem_perde_a_corrida_usa_a_sessao_de_quem_chegou_primeiro()
    {
        var banco = "corrida-" + Guid.NewGuid();
        var grupo = await PanelinhaAsync(banco);

        // O rival faz o caminho inteiro (sessão + confirmações) antes deste INSERT.
        async Task Rival()
        {
            using var dele = BancoQueRecusa.Contexto(banco);
            await new SessaoGrupoService(dele).ObterOuCriarSessaoAsync(grupo, null);
        }

        using var ctx = BancoQueRecusa.Contexto(banco,
            new BancoQueRecusa(VaiInserir<SessaoGrupo>, Rival, vezes: 1));
        var sessao = await new SessaoGrupoService(ctx).ObterOuCriarSessaoAsync(grupo, null);

        Assert.Equal(3, sessao.Confirmacoes.Count);
        Assert.All(sessao.Confirmacoes, c => Assert.NotNull(c.Jogador));
        using var leitura = BancoQueRecusa.Contexto(banco);
        Assert.Equal(1, await leitura.SessoesGrupo.CountAsync());
        Assert.Equal(3, await leitura.ConfirmacoesSessao.CountAsync());
    }

    // O segundo ponto da mesma corrida: a sessão já existe, e as duas requisições vão pôr a lista.
    [Fact]
    public async Task Quem_perde_a_corrida_da_lista_nao_repete_ninguem()
    {
        var banco = "corrida-lista-" + Guid.NewGuid();
        var grupo = await PanelinhaAsync(banco);
        var quando = SessaoGrupoService.ProximaOcorrencia(4, new TimeSpan(19, 0, 0));
        using (var ctx0 = BancoQueRecusa.Contexto(banco))
        {
            ctx0.SessoesGrupo.Add(new SessaoGrupo { GrupoId = grupo.Id, DataHora = quando });
            await ctx0.SaveChangesAsync();
        }

        async Task Rival()
        {
            using var dele = BancoQueRecusa.Contexto(banco);
            await new SessaoGrupoService(dele).ObterOuCriarSessaoAsync(grupo, null);
        }

        using var ctx = BancoQueRecusa.Contexto(banco,
            new BancoQueRecusa(VaiInserir<ConfirmacaoSessao>, Rival, vezes: 1));
        var sessao = await new SessaoGrupoService(ctx).ObterOuCriarSessaoAsync(grupo, null);

        Assert.Equal(3, sessao.Confirmacoes.Count);
        using var leitura = BancoQueRecusa.Contexto(banco);
        Assert.Equal(3, await leitura.ConfirmacoesSessao.CountAsync());
    }

    // Erro de banco que NÃO é a corrida continua aparecendo: engolir tudo trocaria um 500 que
    // avisa por uma tela vazia que ninguém explica.
    [Fact]
    public async Task Erro_que_nao_e_corrida_continua_subindo()
    {
        var banco = "corrida-nao-" + Guid.NewGuid();
        var grupo = await PanelinhaAsync(banco);

        using var ctx = BancoQueRecusa.Contexto(banco, new BancoQueRecusa(VaiInserir<SessaoGrupo>));

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            new SessaoGrupoService(ctx).ObterOuCriarSessaoAsync(grupo, null));
    }
}
