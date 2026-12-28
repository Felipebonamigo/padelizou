using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using Padelizou.Services;
using Xunit;

namespace Padelizou.Tests;

// INCLUIR OU EXCLUIR DUPLA DEPOIS DO SORTEIO (02/12/2026) — parte 2 de 3.
// 🗣️ Felipe: adicionar depois do sorteio *"avisa que terá que refazer o sorteio e chaveamento, e se o
// usuario aceitar, refaz o chaveamento"*; excluir *"somente antes de começar os jogos"*.
// Refaz SÓ a categoria da dupla; as outras ficam com os mesmos jogos e horários.
public class RefazerChaveDaCategoriaTests
{
    private static async Task<(DbPadelContext ctx, Torneio t, Categoria a, Categoria b, Jogador org)> SorteadoAsync(
        int duplasEmA = 6, DateTime? inicio = null, Jogador? sozinho = null)
    {
        var ctx = TestInfra.NovoContexto();
        var (t, a, org) = TestInfra.MontarTorneio(ctx, duplasEmA);
        if (inicio is DateTime quando) (t.DataInicio, t.DataFim) = (quando, quando.AddDays(5));
        if (sozinho != null) ctx.Duplas.Add(new Dupla { Categoria = a, Jogador1 = sozinho });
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

    // ── COM O TORNEIO JÁ ANDANDO E COM A CHAVE JÁ PUBLICADA (25/12/2026) ────────────────────────
    // Refazer uma categoria encaixava os jogos novos a partir da abertura do torneio e só enxergava os
    // jogos que existem: marcava no passado, em cima do horário prometido à eliminatória de outra
    // categoria, e deixava a própria categoria sem promessa nenhuma.

    private static Task<List<ReservaDeHorario>> ReservasDe(DbPadelContext ctx, int categoriaId) =>
        ctx.ReservasDeHorario.AsNoTracking().Where(r => r.CategoriaId == categoriaId)
            .OrderBy(r => r.Fase).ThenBy(r => r.Numero).ToListAsync();

    private static async Task RefazerSemUmaDuplaAsync(DbPadelContext ctx, int categoriaId, int orgId)
    {
        var alvo = await ctx.Duplas.Where(d => d.CategoriaId == categoriaId).OrderBy(d => d.Id).FirstAsync();
        var controller = TestInfra.NovoTorneiosController(ctx, orgId);
        await controller.RemoverDupla(alvo.Id, refazerChave: true);
        Assert.Null(controller.TempData["Erro"]);
        Assert.False(await ctx.Duplas.AnyAsync(d => d.Id == alvo.Id));
    }

    [Fact]
    public async Task Refazer_com_o_torneio_andando_nao_marca_jogo_no_passado()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync(inicio: DateTime.Today.AddDays(-1).AddHours(9));
        using var _ = ctx;
        var jaJogado = await ctx.Partidas.Where(p => p.CategoriaId == b.Id).OrderBy(p => p.HorarioPrevisto).FirstAsync();
        jaJogado.Status = "Finalizada";
        await ctx.SaveChangesAsync();
        var agora = DateTime.Now;

        await RefazerSemUmaDuplaAsync(ctx, a.Id, org.Id);

        var novos = await ctx.Partidas.Where(p => p.CategoriaId == a.Id).ToListAsync();
        Assert.Equal(4, novos.Count);
        Assert.All(novos, p => Assert.True(p.HorarioPrevisto >= agora,
            $"{p.Codigo} foi marcado pra {p.HorarioPrevisto:dd/MM HH:mm}, e agora são {agora:dd/MM HH:mm}"));
    }

    [Fact]
    public async Task Refazer_nao_ocupa_o_horario_prometido_a_eliminatoria_de_outra_categoria()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync();
        using var _ = ctx;
        t.QuantidadeQuadras = 1;
        ctx.Quadras.Add(new Quadra { TorneioId = t.Id, Nome = "Quadra 1" });
        int passo = VagasDaGrade.Duracao(t);
        var daOutra = await ctx.Partidas.Where(p => p.CategoriaId == b.Id).OrderBy(p => p.Id).ToListAsync();
        Assert.Equal(3, daOutra.Count);
        for (int i = 0; i < daOutra.Count; i++)
            (daOutra[i].HorarioPrevisto, daOutra[i].NomeQuadra) = (t.AberturaDaGrade.AddMinutes(i * passo), "Quadra 1");
        var prometido = t.AberturaDaGrade.AddMinutes(4 * passo);
        ctx.ReservasDeHorario.Add(new ReservaDeHorario
        {
            CategoriaId = b.Id, Fase = "Final", Numero = 1, Horario = prometido, NomeQuadra = "Quadra 1",
        });
        await ctx.SaveChangesAsync();

        await RefazerSemUmaDuplaAsync(ctx, a.Id, org.Id);

        var novos = await ctx.Partidas.Where(p => p.CategoriaId == a.Id).OrderBy(p => p.HorarioPrevisto).ToListAsync();
        Assert.Equal(new[] { 3, 5, 6, 7 },
            novos.Select(p => (int)(p.HorarioPrevisto!.Value - t.AberturaDaGrade).TotalMinutes / passo));
        Assert.Equal(prometido, Assert.Single(await ReservasDe(ctx, b.Id)).Horario);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refazer_com_a_chave_publicada_promete_de_novo_as_eliminatorias_da_categoria(bool publicada)
    {
        var (ctx, t, a, b, org) = await SorteadoAsync();
        using var _ = ctx;
        if (publicada) await TestInfra.NovoTorneiosController(ctx, org.Id).AprovarChaves(t.Id);
        var daOutra = (await ReservasDe(ctx, b.Id)).Select(r => (r.Fase, r.Numero, r.Horario, r.NomeQuadra)).ToList();
        Assert.Equal(publicada ? 1 : 0, daOutra.Count);

        await RefazerSemUmaDuplaAsync(ctx, a.Id, org.Id);

        var salva = await ctx.Categorias.AsNoTracking().SingleAsync(c => c.Id == a.Id);
        var promessas = await ReservasDe(ctx, a.Id);
        if (publicada)
        {
            // 5 duplas: grupo de 2 e grupo de 3 → quatro classificadas → duas semifinais e a final.
            Assert.NotNull(salva.CruzamentoDoMataMata);
            Assert.Equal(new[] { ("Final", 1), ("Semifinal", 1), ("Semifinal", 2) }, promessas.Select(r => (r.Fase, r.Numero)));
        }
        else
        {
            // Enquanto espera aprovação ela ainda é rascunho: quem congela é o Aprovar.
            Assert.Null(salva.CruzamentoDoMataMata);
            Assert.Empty(promessas);
        }
        Assert.Equal(daOutra, (await ReservasDe(ctx, b.Id)).Select(r => (r.Fase, r.Numero, r.Horario, r.NomeQuadra)));
    }

    [Fact]
    public async Task Refazer_guarda_a_escolha_de_dar_a_folga_aos_melhores()
    {
        var (ctx, t, a, b, org) = await SorteadoAsync();
        using var _ = ctx;
        a.CruzamentoDoMataMata = AberturaPelaCampanha.Marca;
        await ctx.SaveChangesAsync();

        await RefazerSemUmaDuplaAsync(ctx, a.Id, org.Id);

        Assert.True(AberturaPelaCampanha.Ligada(await ctx.Categorias.AsNoTracking().SingleAsync(c => c.Id == a.Id)));
    }

    // O InMemory não tem chave estrangeira: o Postgres recusa apagar a dupla que ainda tem jogo.
    private static void RecusarApagarDuplaComJogo(DbPadelContext ctx) => ctx.SavingChanges += (_, _) =>
    {
        var saindo = ctx.ChangeTracker.Entries<Dupla>().Where(e => e.State == EntityState.Deleted)
            .Select(e => e.Entity.Id).ToHashSet();
        if (saindo.Count == 0) return;
        var jogosSaindo = ctx.ChangeTracker.Entries<Partida>().Where(e => e.State == EntityState.Deleted)
            .Select(e => e.Entity.Id).ToHashSet();
        if (ctx.Partidas.AsNoTracking().AsEnumerable().Any(p => !jogosSaindo.Contains(p.Id)
                && (saindo.Contains(p.Dupla1Id) || saindo.Contains(p.Dupla2Id))))
            throw new DbUpdateException("violates foreign key constraint FK__Partida__Dupla1I");
    };

    [Fact]
    public async Task Juntar_a_inscricao_sozinha_que_ja_esta_na_chave_refaz_a_chave_antes_de_apagar_a_sozinha()
    {
        var x = TestInfra.NovoJogador(91); x.Cpf = "11144477735"; x.Nome = "Felipe Bonamigo";
        var (ctx, t, a, b, org) = await SorteadoAsync(duplasEmA: 5, sozinho: x);
        using var _ = ctx;
        var sozinha = await ctx.Duplas.SingleAsync(d => d.Jogador1Id == x.Id);
        Assert.True(await ctx.Partidas.AnyAsync(p => p.Dupla1Id == sozinha.Id || p.Dupla2Id == sozinha.Id));
        var y = TestInfra.NovoJogador(92); y.Cpf = "52998224725"; y.Nome = "Maickel Klein";
        ctx.Jogadores.Add(y);
        await ctx.SaveChangesAsync();
        RecusarApagarDuplaComJogo(ctx);

        await TestInfra.NovoDuplasController(ctx, org.Id).Create(
            torneioId: t.Id, categoriaId: a.Id,
            nome1: x.Nome, cpf1: x.Cpf, celular1: null, cidade1: null, estado1: null,
            nome2: y.Nome, cpf2: y.Cpf, celular2: null, cidade2: null, estado2: null,
            impQuintaNoite: false, impSextaNoite: false, impSabadoManha: false, impSabadoTarde: false,
            juntarComInscricaoSolo: true, refazerChave: true);

        ctx.ChangeTracker.Clear();
        var junta = await ctx.Duplas.SingleAsync(d => d.CategoriaId == a.Id && d.Jogador1Id == x.Id);
        Assert.Equal(y.Id, junta.Jogador2Id);
        var jogos = await ctx.Partidas.Where(p => p.CategoriaId == a.Id).ToListAsync();
        Assert.Equal(6, jogos.Count);
        Assert.Contains(jogos, p => p.Dupla1Id == junta.Id || p.Dupla2Id == junta.Id);
        Assert.DoesNotContain(jogos, p => p.Dupla1Id == sozinha.Id || p.Dupla2Id == sozinha.Id);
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
