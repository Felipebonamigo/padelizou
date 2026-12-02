using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Xunit;

namespace Padelizou.Tests;

// INCLUIR OU EXCLUIR DUPLA DEPOIS DO SORTEIO (02/12/2026) — parte 2 de 3.
// 🗣️ Felipe: adicionar depois do sorteio *"avisa que terá que refazer o sorteio e chaveamento, e se o
// usuario aceitar, refaz o chaveamento"*; excluir *"somente antes de começar os jogos"*.
// Refaz SÓ a categoria da dupla; as outras ficam com os mesmos jogos e horários.
public class RefazerChaveDaCategoriaTests
{
    private static async Task<(DbPadelContext ctx, Torneio t, Categoria a, Categoria b, Jogador org)> SorteadoAsync(int duplasEmA = 6)
    {
        var ctx = TestInfra.NovoContexto();
        var (t, a, org) = TestInfra.MontarTorneio(ctx, duplasEmA);
        var b = new Categoria { Nome = "3ª Categoria Masculina", Codigo = "CAT3M", TorneioId = t.Id };
        ctx.Categorias.Add(b);
        for (int i = 0; i < 3; i++)
        {
            var j1 = TestInfra.NovoJogador(60 + i * 2); var j2 = TestInfra.NovoJogador(61 + i * 2);
            ctx.Jogadores.AddRange(j1, j2);
            ctx.Duplas.Add(new Dupla { Categoria = b, Jogador1 = j1, Jogador2 = j2 });
        }
        await ctx.SaveChangesAsync();
        await TestInfra.NovoTorneiosController(ctx, org.Id).GerarChaves(t.Id);
        Assert.True(await ctx.Partidas.AnyAsync(p => p.CategoriaId == a.Id));
        return (ctx, t, a, b, org);
    }

    private static async Task<List<(int Id, DateTime? Hora)>> JogosDe(DbPadelContext ctx, int categoriaId) =>
        (await ctx.Partidas.AsNoTracking().Where(p => p.CategoriaId == categoriaId).OrderBy(p => p.Id).ToListAsync())
            .Select(p => (p.Id, p.HorarioPrevisto)).ToList();

    [Fact]
    public async Task Excluir_depois_do_sorteio_aceitando_refazer_tira_a_dupla_e_resorteia_so_a_categoria()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync();
        using var _ = ctx;
        var daOutra = await JogosDe(ctx, b.Id);
        var alvo = await ctx.Duplas.Where(d => d.CategoriaId == a.Id).OrderBy(d => d.Id).FirstAsync();

        await TestInfra.NovoTorneiosController(ctx, org.Id).RemoverDupla(alvo.Id, refazerChave: true);

        Assert.False(await ctx.Duplas.AnyAsync(d => d.Id == alvo.Id));
        var novos = await ctx.Partidas.Where(p => p.CategoriaId == a.Id).ToListAsync();
        Assert.Equal(4, novos.Count);   // 5 duplas: um grupo de 2 (1 jogo) e um de 3 (3 jogos)
        Assert.DoesNotContain(novos, p => p.Dupla1Id == alvo.Id || p.Dupla2Id == alvo.Id);
        Assert.All(novos, p => Assert.NotNull(p.HorarioPrevisto));
        Assert.Equal(daOutra, await JogosDe(ctx, b.Id));
        Assert.Equal(2, await ctx.Set<padelizou.Models.GrupoTorneio>().CountAsync(g => g.CategoriaId == a.Id));
    }

    [Fact]
    public async Task Sem_aceitar_refazer_nada_muda()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync();
        using var _ = ctx;
        var antes = await JogosDe(ctx, a.Id);
        var alvo = await ctx.Duplas.Where(d => d.CategoriaId == a.Id).FirstAsync();

        await TestInfra.NovoTorneiosController(ctx, org.Id).RemoverDupla(alvo.Id);

        Assert.True(await ctx.Duplas.AnyAsync(d => d.Id == alvo.Id));
        Assert.Equal(antes, await JogosDe(ctx, a.Id));
    }

    [Fact]
    public async Task Com_jogo_da_categoria_ja_comecado_nao_exclui_nem_refaz()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync();
        using var _ = ctx;
        var jogo = await ctx.Partidas.FirstAsync(p => p.CategoriaId == a.Id);
        jogo.Status = "Em Andamento";
        await ctx.SaveChangesAsync();
        var antes = await JogosDe(ctx, a.Id);
        var alvo = await ctx.Duplas.Where(d => d.CategoriaId == a.Id).FirstAsync();

        var controller = TestInfra.NovoTorneiosController(ctx, org.Id);
        await controller.RemoverDupla(alvo.Id, refazerChave: true);

        Assert.True(await ctx.Duplas.AnyAsync(d => d.Id == alvo.Id));
        Assert.Equal(antes, await JogosDe(ctx, a.Id));
        Assert.NotNull(controller.TempData["Erro"]);
    }

    [Fact]
    public async Task Incluir_depois_do_sorteio_aceitando_refazer_poe_a_dupla_na_chave()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync(duplasEmA: 5);
        using var _ = ctx;
        var daOutra = await JogosDe(ctx, b.Id);
        var x = TestInfra.NovoJogador(91); x.Cpf = "11144477735"; x.Nome = "Felipe Bonamigo";
        var y = TestInfra.NovoJogador(92); y.Cpf = "52998224725"; y.Nome = "Maickel Klein";
        ctx.Jogadores.AddRange(x, y);
        await ctx.SaveChangesAsync();

        await TestInfra.NovoDuplasController(ctx, org.Id).Create(
            torneioId: t.Id, categoriaId: a.Id,
            nome1: x.Nome, cpf1: x.Cpf, celular1: null, cidade1: null, estado1: null,
            nome2: y.Nome, cpf2: y.Cpf, celular2: null, cidade2: null, estado2: null,
            impQuintaNoite: false, impSextaNoite: false, impSabadoManha: false, impSabadoTarde: false,
            refazerChave: true);

        var nova = await ctx.Duplas.SingleAsync(d => d.CategoriaId == a.Id && d.Jogador1Id == x.Id);
        var jogos = await ctx.Partidas.Where(p => p.CategoriaId == a.Id).ToListAsync();
        Assert.Equal(6, jogos.Count);   // 6 duplas: dois grupos de 3
        Assert.Contains(jogos, p => p.Dupla1Id == nova.Id || p.Dupla2Id == nova.Id);
        Assert.Equal(daOutra, await JogosDe(ctx, b.Id));
    }

    [Fact]
    public async Task Incluir_depois_do_sorteio_sem_aceitar_refazer_nao_inscreve()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync(duplasEmA: 5);
        using var _ = ctx;
        var x = TestInfra.NovoJogador(91); x.Cpf = "11144477735"; x.Nome = "Felipe Bonamigo";
        var y = TestInfra.NovoJogador(92); y.Cpf = "52998224725"; y.Nome = "Maickel Klein";
        ctx.Jogadores.AddRange(x, y);
        await ctx.SaveChangesAsync();

        await TestInfra.NovoDuplasController(ctx, org.Id).Create(
            torneioId: t.Id, categoriaId: a.Id,
            nome1: x.Nome, cpf1: x.Cpf, celular1: null, cidade1: null, estado1: null,
            nome2: y.Nome, cpf2: y.Cpf, celular2: null, cidade2: null, estado2: null,
            impQuintaNoite: false, impSextaNoite: false, impSabadoManha: false, impSabadoTarde: false);

        Assert.False(await ctx.Duplas.AnyAsync(d => d.Jogador1Id == x.Id));
    }

    private static string Tela()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".github", "workflows"))) dir = dir.Parent;
        return TestInfra.SemComentarios(File.ReadAllText(Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException(), "Padelizou", "Views", "Torneios", "Details.cshtml")));
    }

    [Fact]
    public void O_card_oferece_excluir_e_refazer_a_chave_depois_do_sorteio()
    {
        var t = Tela();
        int i = t.IndexOf("<details class=\"pdz-alterar-dupla", StringComparison.Ordinal);
        var bloco = t.Substring(i, t.IndexOf("data-fim-alterar-dupla", i, StringComparison.Ordinal) - i);
        Assert.Contains("name=\"refazerChave\" value=\"true\"", bloco);
    }

    [Fact]
    public void A_inscricao_pelo_organizador_pede_confirmacao_de_refazer_a_chave_depois_do_sorteio()
    {
        var t = Tela();
        int aba = t.IndexOf("id=\"inscricao\" role=\"tabpanel\"", StringComparison.Ordinal);
        int fim = t.IndexOf("role=\"tabpanel\"", aba + 30, StringComparison.Ordinal);
        var painel = t.Substring(aba, (fim > 0 ? fim : t.Length) - aba);
        Assert.Contains("name=\"refazerChave\"", painel);
    }
}
