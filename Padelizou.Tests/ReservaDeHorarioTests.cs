using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using padelizou.Models;
using Padelizou.Services;
using JogoQueVem = Padelizou.Services.ProximasFasesDaChave.JogoQueVem;

namespace Padelizou.Tests;

// TROCAR O HORÁRIO DE UMA ELIMINATÓRIA QUE AINDA NÃO NASCEU (10/09/2026).
//
// 🗣️ Felipe, olhando as finais do Er com o selo "prévia": *"permita também trocar de horário as
// eliminatórias, não apenas as de chave"*. A troca de horário existia desde 31/07, mas só pra
// jogo REAL — e a Semifinal e a Final de um torneio de grupos só nascem quando a fase anterior
// fecha. Até lá são prévia, e a prévia não tinha botão nenhum.
//
// A troca do organizador vira uma RESERVA (Models/ReservaDeHorario): "a Final 1 desta categoria é
// às 22:00, na Quadra Central". Três lugares precisam obedecê-la, e cada um tem o próprio teste
// aqui: a prévia (é onde ele vê a troca), o robô que cria a rodada (é onde a troca vira jogo de
// verdade) e o reencaixe que o robô faz quando outra categoria avança (é onde ela sumiria calada).
public class ReservaDeHorarioTests
{
    private const int Duracao = 11;
    private static readonly DateTime Dia = new(2026, 9, 12);

    private static DateTime As(string hora) => DateTime.Parse($"2026-09-12 {hora}");

    private sealed record Cenario(DbPadelContext Ctx, Torneio Torneio, Jogador Organizador, Categoria A, Categoria B);

    // Duas categorias, UMA quadra, semifinais intercaladas: A1 20:00, B1 20:11, A2 20:22, B2 20:33.
    // As finais projetadas caem 20:44 (A) e 20:55 (B) — e são trocáveis entre si sem pôr nenhuma
    // antes da própria semifinal, que é a única troca que a regra não aceita.
    //
    // Com `faseDaB` = Quartas, a B tem quatro jogos e a Semifinal dela nasce DEPOIS da Final da A:
    // é o cenário em que o robô reencaixa a Final da A por estar "fora de ordem".
    private static Cenario Montar(string faseDaB = "Semifinal", bool porOrdem = false, string[]? quadras = null)
    {
        quadras ??= new[] { "Quadra Central" };
        var ctx = TestInfra.NovoContexto();

        var organizador = new Jogador { Nome = "Organizador", Cpf = "99900000099" };
        ctx.Jogadores.Add(organizador);

        var torneio = new Torneio
        {
            Nome = "Torneio da Reserva",
            Codigo = "RSV1",
            Status = "Fase de Grupos",
            DataInicio = Dia.AddHours(8),
            HoraInicioDoDia = new TimeSpan(8, 0, 0),
            HoraInicioDiasSeguintes = new TimeSpan(8, 0, 0),
            HoraFimDoDia = new TimeSpan(23, 0, 0),
            QuantidadeQuadras = quadras.Length,
            TempoPrevistoPartidaMinutos = Duracao,
            SemHorarioPrevisto = porOrdem,
        };
        ctx.Torneios.Add(torneio);

        var a = new Categoria { Nome = "3ª Feminina", Codigo = "C3F", Torneio = torneio };
        var b = new Categoria { Nome = "4ª Masculina", Codigo = "C4M", Torneio = torneio };
        ctx.Categorias.AddRange(a, b);
        ctx.SaveChanges();

        ctx.TorneioOrganizadores.Add(new TorneioOrganizador { TorneioId = torneio.Id, JogadorId = organizador.Id });
        foreach (var nome in quadras)
            ctx.Quadras.Add(new Quadra { TorneioId = torneio.Id, Nome = nome });

        int proximo = 1;
        Dupla Dupla(Categoria categoria)
        {
            var j1 = TestInfra.NovoJogador(proximo++);
            var j2 = TestInfra.NovoJogador(proximo++);
            ctx.Jogadores.AddRange(j1, j2);
            var dupla = new Dupla { Categoria = categoria, Jogador1 = j1, Jogador2 = j2 };
            ctx.Duplas.Add(dupla);
            return dupla;
        }

        void Jogo(Categoria categoria, string fase, string hora, string codigo) =>
            ctx.Partidas.Add(new Partida
            {
                TorneioId = torneio.Id,
                Categoria = categoria,
                Dupla1 = Dupla(categoria),
                Dupla2 = Dupla(categoria),
                Codigo = codigo,
                Status = "Agendada",
                Fase = fase,
                HorarioPrevisto = As(hora),
                NomeQuadra = quadras[0],
            });

        Jogo(a, "Semifinal", "20:00", "A1");
        Jogo(b, faseDaB, "20:11", "B1");
        Jogo(a, "Semifinal", "20:22", "A2");
        Jogo(b, faseDaB, "20:33", "B2");
        if (faseDaB == "Quartas de Final")
        {
            Jogo(b, faseDaB, "20:44", "B3");
            Jogo(b, faseDaB, "20:55", "B4");
        }

        ctx.SaveChanges();
        ctx.ChangeTracker.Clear();
        return new Cenario(ctx, torneio, organizador, a, b);
    }

    private static Padelizou.Controllers.TorneiosController Controller(Cenario c)
    {
        // Contexto limpo: em produção cada requisição nasce sem nada rastreado, e um teste que
        // enxerga navegação preenchida "de graça" não prova que a consulta a carregou.
        c.Ctx.ChangeTracker.Clear();
        return TestInfra.NovoTorneiosController(c.Ctx, c.Organizador.Id);
    }

    // ATÉ ONDE O TORNEIO JÁ CHEGOU (25/12/2026): o jogo das 18:00 resolvido às 13:30 — W.O. ou jogo
    // adiantado — levava o relógio pras 18:00, e toda promessa entre 14:00 e 18:00 deixava de valer. O que
    // acaba na hora ou atrasado continua contando pela hora prevista.
    [Theory]
    [InlineData("13:30", "14:00", EncerramentoPorWo.Motivo)]
    [InlineData("18:15", "18:00", EncerramentoPorWo.Motivo)]
    [InlineData("13:30", "14:00", null)]
    [InlineData("18:50", "18:00", null)]
    public void Jogo_resolvido_antes_da_hora_nao_adianta_o_relogio(string acabouAs, string relogio, string? motivo)
    {
        var jogos = new[]
        {
            new Partida { Status = "AoVivo", HorarioPrevisto = As("14:00") },
            new Partida
            {
                Status = "Finalizada", MotivoDoEncerramento = motivo,
                HorarioPrevisto = As("18:00"), HorarioFimReal = As(acabouAs),
            },
        };

        Assert.Equal(As(relogio), ReservasDeHorario.RelogioDoTorneio(jogos));
    }

    [Theory]
    [InlineData("13:30", "13:30")]   // chamado antes da hora: o torneio está às 13:30
    [InlineData("19:10", "18:00")]   // atrasado: vale a hora prevista
    public void Jogo_em_quadra_antes_da_hora_nao_adianta_o_relogio(string entrouAs, string relogio) =>
        Assert.Equal(As(relogio), ReservasDeHorario.RelogioDoTorneio(
            [new Partida { Status = "AoVivo", HorarioPrevisto = As("18:00"), HorarioInicioReal = As(entrouAs) }]));

    // A prévia como a aba Jogos entrega — pelo mesmo caminho da tela.
    private static async Task<List<JogoQueVem>> PreviaAsync(Cenario c)
    {
        var controller = Controller(c);
        Assert.IsType<ViewResult>(await controller.Jogos(c.Torneio.Id, null, null));
        return (List<JogoQueVem>)controller.ViewBag.JogosQueVem;
    }

    private static JogoQueVem FinalDa(List<JogoQueVem> previa, Categoria categoria) =>
        previa.Single(j => j.Fase == "Final" && j.CategoriaId == categoria.Id);

    private static string Previa(Categoria categoria, string fase, int numero) =>
        ReferenciaDoJogo.Prevista(categoria.Id, fase, numero).ToString();

    private static Task<Partida> JogoAsync(Cenario c, string codigo) =>
        c.Ctx.Partidas.SingleAsync(p => p.Codigo == codigo);

    private static Task<List<ReservaDeHorario>> ReservasAsync(Cenario c) =>
        c.Ctx.ReservasDeHorario.OrderBy(r => r.CategoriaId).ToListAsync();

    // Só as reservas de jogos que AINDA VÃO NASCER (prévias). Desde 22/11/2026 o jogo real movido à
    // mão também tem a dele (ReservasDeHorario.FixarNaMao) — é ela que o segura no lugar.
    private static async Task<List<ReservaDeHorario>> ReservasDePreviasAsync(Cenario c)
    {
        var existem = ReservasDeHorario.JogosQueExistem(
            await c.Ctx.Partidas.AsNoTracking().Where(p => p.TorneioId == c.Torneio.Id).ToListAsync());
        return (await ReservasAsync(c)).Where(r => !existem.Contains((r.CategoriaId, r.Fase, r.Numero))).ToList();
    }

    private static async Task ReservarAsync(Cenario c, Categoria categoria, string fase, int numero, string hora,
        string quadra = "Quadra Central")
    {
        c.Ctx.ReservasDeHorario.Add(new ReservaDeHorario
        {
            CategoriaId = categoria.Id,
            Fase = fase,
            Numero = numero,
            Horario = As(hora),
            NomeQuadra = quadra,
        });
        await c.Ctx.SaveChangesAsync();
        c.Ctx.ChangeTracker.Clear();
    }

    private static async Task FinalizarAsync(Cenario c, params string[] codigos)
    {
        var controller = Controller(c);
        foreach (var codigo in codigos)
            await TestInfra.FinalizarComPlacarAsync(c.Ctx, controller, await JogoAsync(c, codigo), 9, 3);
        c.Ctx.ChangeTracker.Clear();
    }

    // O cenário promete 20:44 e 20:55: os outros testes contam com esses números, e este é o que
    // os ancora — se a grade mudar de régua, cai aqui primeiro, com o motivo certo.
    [Fact]
    public async Task O_cenario_projeta_as_duas_finais_uma_atras_da_outra()
    {
        var c = Montar();

        var previa = await PreviaAsync(c);

        Assert.Equal(As("20:44"), FinalDa(previa, c.A).Horario);
        Assert.Equal(As("20:55"), FinalDa(previa, c.B).Horario);
        Assert.All(previa, j => Assert.Equal("Quadra Central", j.Quadra));
    }

    // ═══ A TROCA ═══

    [Fact]
    public async Task Trocar_duas_previas_grava_as_reservas_e_a_previa_obedece()
    {
        var c = Montar();
        var antes = await PreviaAsync(c);
        var finalA = FinalDa(antes, c.A);
        var finalB = FinalDa(antes, c.B);

        var controller = Controller(c);
        await controller.TrocarHorario(c.Torneio.Id, Previa(c.A, "Final", 1), Previa(c.B, "Final", 1));

        Assert.Null(controller.TempData["Erro"]);

        var reservas = await ReservasAsync(c);
        Assert.Equal(2, reservas.Count);
        Assert.Equal(finalB.Horario, reservas.Single(r => r.CategoriaId == c.A.Id).Horario);
        Assert.Equal(finalA.Horario, reservas.Single(r => r.CategoriaId == c.B.Id).Horario);

        var depois = await PreviaAsync(c);
        Assert.Equal(finalB.Horario, FinalDa(depois, c.A).Horario);
        Assert.Equal(finalA.Horario, FinalDa(depois, c.B).Horario);
    }

    [Fact]
    public async Task Trocar_previa_com_jogo_real_move_o_real_e_reserva_a_previa()
    {
        // A Semifinal 2 da B (real, 20:33) troca com a Final da A (prévia, 20:44): o jogo real
        // recebe o slot projetado, e a prévia recebe o slot que era do jogo real.
        var c = Montar();
        var antes = await PreviaAsync(c);
        var finalA = FinalDa(antes, c.A);
        var b2 = await JogoAsync(c, "B2");

        var controller = Controller(c);
        await controller.TrocarHorario(c.Torneio.Id, b2.Id.ToString(), Previa(c.A, "Final", 1));

        Assert.Null(controller.TempData["Erro"]);
        c.Ctx.ChangeTracker.Clear();

        Assert.Equal(finalA.Horario, (await JogoAsync(c, "B2")).HorarioPrevisto);

        var reserva = Assert.Single(await ReservasDePreviasAsync(c));
        Assert.Equal(c.A.Id, reserva.CategoriaId);
        Assert.Equal("Final", reserva.Fase);
        Assert.Equal(1, reserva.Numero);
        Assert.Equal(As("20:33"), reserva.Horario);
        Assert.Equal("Quadra Central", reserva.NomeQuadra);

        Assert.Equal(As("20:33"), FinalDa(await PreviaAsync(c), c.A).Horario);
    }

    // ═══ O ROBÔ ═══

    [Fact]
    public async Task A_final_nasce_no_horario_e_na_quadra_reservados()
    {
        var c = Montar();
        await ReservarAsync(c, c.A, "Final", 1, "22:00");

        await FinalizarAsync(c, "A1", "A2");

        var final = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        Assert.Equal(As("22:00"), final.HorarioPrevisto);
        Assert.Equal("Quadra Central", final.NomeQuadra);
    }

    [Fact]
    public async Task A_reserva_sobrevive_quando_a_rodada_de_outra_categoria_nasce()
    {
        // A Final da A nasce às 22:00 (reserva). Depois as Quartas da B fecham e a Semifinal da B
        // nasce — posto MENOR que a final, então o robô reencaixa tudo que ficou "fora de ordem",
        // e a Final da A está nessa lista. Sem reaplicar a reserva ali, a escolha do organizador
        // sumia calada, exatamente no momento em que o torneio anda.
        var c = Montar(faseDaB: "Quartas de Final");
        await ReservarAsync(c, c.A, "Final", 1, "22:00");

        await FinalizarAsync(c, "A1", "A2");
        Assert.Equal(As("22:00"),
            (await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final")).HorarioPrevisto);

        await FinalizarAsync(c, "B1", "B2", "B3", "B4");

        var semisDaB = await c.Ctx.Partidas.Where(p => p.CategoriaId == c.B.Id && p.Fase == "Semifinal").ToListAsync();
        Assert.Equal(2, semisDaB.Count);   // a rodada nova nasceu — é ela que dispara o reencaixe

        var final = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        Assert.Equal(As("22:00"), final.HorarioPrevisto);
        Assert.Equal("Quadra Central", final.NomeQuadra);
    }

    // ═══ QUEM APAGA A RESERVA ═══

    // ⚠️ DECISÃO REVERTIDA EM 14/09/2026 — E ESTE TESTE FOI REESCRITO, NÃO APAGADO.
    //
    // Ele fixava "recalcular apaga as reservas e não deixa nenhuma": a reserva era um remendo por
    // cima da grade, como a troca de dois jogos reais, e o recálculo desfazia os dois.
    //
    // 🗣️ Felipe, depois do 2ª Etapa ER PADEL TOUR: *"o chaveamento fixo, os horarios fixos"*. Com
    // a grade prevista virando promessa gravada na aprovação da chave, "não deixar nenhuma"
    // passou a ser um BURACO: depois de recalcular, os horários voltariam a poder mudar sozinhos
    // no nascimento — aberto justamente pelo botão que existe pra arrumar a grade.
    //
    // ✅ Perguntado sobre exatamente esse ponto, ele escolheu *"recalcula e RE-GRAVA a promessa"*.
    // O que este teste garante agora é o que a regra antiga protegia — que a reserva ANTIGA não
    // sobreviva ao recálculo — sem deixar o torneio sem promessa nenhuma.
    [Fact]
    public async Task Refazer_grade_apaga_a_reserva_antiga_e_grava_a_promessa_nova()
    {
        var c = Montar();
        await ReservarAsync(c, c.A, "Final", 1, "22:00");

        // Desde 10/10/2026 o recálculo só roda com a chave NÃO pública (GradePublicadaNaoSeRefazTests):
        // aqui ela é recolhida antes, que é o caminho que sobrou pra chegar até ele.
        (await c.Ctx.Torneios.SingleAsync(t => t.Id == c.Torneio.Id)).Status = AprovacaoDeChaves.Pendente;
        await c.Ctx.SaveChangesAsync();
        await Controller(c).RefazerGrade(c.Torneio.Id);

        var reservas = await ReservasAsync(c);

        // Antes: `Assert.Empty`. A reserva das 22:00 não sobrevive — o remendo foi desfeito...
        Assert.DoesNotContain(reservas, r => r.Horario == As("22:00"));

        // ...mas o torneio NÃO fica sem promessa: a grade recalculada vira o novo compromisso.
        Assert.NotEmpty(reservas);
    }

    [Fact]
    public async Task Desfazer_o_sorteio_apaga_as_reservas()
    {
        var c = Montar();
        await ReservarAsync(c, c.A, "Final", 1, "22:00");

        var torneio = await c.Ctx.Torneios.SingleAsync(t => t.Id == c.Torneio.Id);
        torneio.Status = AprovacaoDeChaves.Pendente;
        await c.Ctx.SaveChangesAsync();

        await Controller(c).DesfazerSorteio(c.Torneio.Id);

        Assert.Empty(await c.Ctx.Partidas.ToListAsync());
        Assert.Empty(await ReservasAsync(c));
    }

    // ═══ A CONSULTA VIRA SQL? ═══
    //
    // O InMemory da suíte não traduz nada (ver TraducaoDasConsultasDePalpiteTests): a consulta
    // que atravessa a categoria pra chegar no torneio é compilada aqui contra o Npgsql, sem banco.
    [Fact]
    public void As_reservas_de_um_torneio_viram_SQL()
    {
        var options = new DbContextOptionsBuilder<DbPadelContext>()
            .UseNpgsql("Host=127.0.0.1;Port=59999;Database=nao_existe;Username=x;Password=x")
            .Options;
        using var ctx = new DbPadelContext(options);

        Assert.Contains("SELECT", ReservasDeHorario.DoTorneio(ctx, 1).ToQueryString());
    }

    // ═══ A RESERVA QUE DEIXOU DE SER POSSÍVEL ═══

    [Fact]
    public async Task Troca_que_poria_a_final_antes_da_propria_semifinal_e_recusada()
    {
        // A Semifinal 2 da A (real, 20:22) com a Final da A (prévia, 20:44): a final ficaria às
        // 20:22 e a semi que a decide iria pras 20:44 — a final antes da própria semi. A troca é
        // conferida na prévia antes de gravar, e recusada: nada muda e nada é reservado.
        var c = Montar();
        var a2 = await JogoAsync(c, "A2");

        var controller = Controller(c);
        await controller.TrocarHorario(c.Torneio.Id, a2.Id.ToString(), Previa(c.A, "Final", 1));

        Assert.NotNull(controller.TempData["Erro"]);
        c.Ctx.ChangeTracker.Clear();
        Assert.Equal(As("20:22"), (await JogoAsync(c, "A2")).HorarioPrevisto);
        Assert.Empty(await ReservasAsync(c));
    }

    [Fact]
    public async Task A_reserva_antes_do_fim_da_semifinal_nao_vale_no_robo_e_o_jogo_volta_pra_grade()
    {
        // A reserva foi feita quando cabia; o torneio atrasou e a Semifinal 2 da A foi remarcada
        // pra depois dela. Quando a final nasce, a reserva não pode valer — seria marcar a final
        // com os finalistas ainda em quadra — e o jogo volta pra grade, na primeira vaga possível.
        var c = Montar();
        await ReservarAsync(c, c.A, "Final", 1, "20:40");

        var a2 = await JogoAsync(c, "A2");
        a2.HorarioPrevisto = As("21:06");
        await c.Ctx.SaveChangesAsync();

        await FinalizarAsync(c, "A1", "A2");

        var final = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        Assert.NotNull(final.HorarioPrevisto);
        Assert.True(final.HorarioPrevisto >= As("21:17"),
            $"a final nasceu {final.HorarioPrevisto:HH:mm}, antes de a semifinal das 21:06 acabar");
    }

    // ═══ O QUE A REVISÃO ADVERSARIAL ACHOU (10/09/2026) ═══

    [Fact]
    public async Task A_reserva_nao_desfaz_a_troca_feita_depois_de_o_jogo_nascer()
    {
        // A Final da A nasce às 22:00 pela reserva. O organizador então troca a Final (real) com a
        // Quartas 4 da B: Final 20:55, B4 22:00. Quando as Quartas da B fecham e a Semifinal da B
        // nasce, a Final da A é reencaixada por estar fora de ordem — e a reserva de 22:00, que
        // continua no banco, NÃO pode voltar por cima da troca: a quadra das 22:00 agora é da B4.
        // A reserva só vale enquanto o jogo estiver nela; se ele saiu, ela some.
        var c = Montar(faseDaB: "Quartas de Final");
        await ReservarAsync(c, c.A, "Final", 1, "22:00");
        await FinalizarAsync(c, "A1", "A2");

        var finalA = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        var b4 = await JogoAsync(c, "B4");
        await Controller(c).TrocarHorario(c.Torneio.Id, finalA.Id.ToString(), b4.Id.ToString());
        c.Ctx.ChangeTracker.Clear();
        Assert.Equal(As("20:55"), (await c.Ctx.Partidas.SingleAsync(p => p.Id == finalA.Id)).HorarioPrevisto);

        await FinalizarAsync(c, "B1", "B2", "B3", "B4");

        // Desde 22/11/2026 a troca feita na mão também PRENDE o jogo: ele não volta pra reserva das
        // 22:00 e nem é reencaixado pelo robô — fica onde o organizador pôs.
        var final = await c.Ctx.Partidas.SingleAsync(p => p.Id == finalA.Id);
        Assert.Equal(As("20:55"), final.HorarioPrevisto);
        Assert.Empty(await ReservasDePreviasAsync(c));
    }

    // ═══ HORÁRIO NA MÃO (10/09/2026) ═══
    //
    // 🗣️ *"permita tambem, trocar o horario na mão, na lista de jogos"*: a prévia também aceita
    // uma hora digitada — vira a mesma reserva da troca ⇄, conferida do mesmo jeito.
    [Fact]
    public async Task Definir_a_hora_de_uma_previa_na_mao_vira_reserva()
    {
        var c = Montar();
        var controller = Controller(c);

        await controller.DefinirHorario(c.Torneio.Id, Previa(c.A, "Final", 1), As("21:30"));

        Assert.Null(controller.TempData["Erro"]);
        var reserva = Assert.Single(await ReservasAsync(c));
        Assert.Equal(c.A.Id, reserva.CategoriaId);
        Assert.Equal("Final", reserva.Fase);
        Assert.Equal(1, reserva.Numero);
        Assert.Equal(As("21:30"), reserva.Horario);
        Assert.Null(reserva.NomeQuadra);
        Assert.Equal(As("21:30"), FinalDa(await PreviaAsync(c), c.A).Horario);
    }

    [Fact]
    public async Task Definir_a_previa_antes_da_fase_anterior_terminar_e_recusado()
    {
        var c = Montar();
        var controller = Controller(c);

        await controller.DefinirHorario(c.Torneio.Id, Previa(c.A, "Final", 1), As("18:00"));

        Assert.Contains("fase anterior", (string?)controller.TempData["Erro"] ?? "");
        Assert.Empty(await ReservasAsync(c));
    }

    // 10/09/2026, ensaio do Er numa app de verdade: no "por ordem" os 43 jogos reais estavam sem
    // quadra (é o modo: a Mesa chama), e os três que tinham trocado com uma prévia apareciam com
    // "Arena 1"/"Arena 4" — a QUADRA PROJETADA da prévia, que é só o jeito de a projeção contar
    // vagas, carimbada num jogo real. O jogador via "Er Padel · Arena 4" num jogo e "Er Padel"
    // nos outros, e o ICS idem. No por ordem, o jogo real que recebe o slot de uma prévia fica
    // com a hora e o clube dele — e sem quadra, como todos os outros.
    [Fact]
    public async Task No_torneio_por_ordem_a_troca_real_com_previa_nao_carimba_quadra_no_jogo_real()
    {
        var c = Montar(porOrdem: true);
        // Como o por ordem grava de verdade: hora e clube, quadra nula.
        foreach (var jogo in await c.Ctx.Partidas.ToListAsync()) jogo.NomeQuadra = null;
        await c.Ctx.SaveChangesAsync();

        var antes = await PreviaAsync(c);
        var finalA = FinalDa(antes, c.A);
        Assert.NotNull(finalA.Quadra);   // a projeção tem quadra — é ela que não pode vazar
        var b2 = await JogoAsync(c, "B2");

        var controller = Controller(c);
        await controller.TrocarHorario(c.Torneio.Id, b2.Id.ToString(), Previa(c.A, "Final", 1));

        Assert.Null(controller.TempData["Erro"]);
        c.Ctx.ChangeTracker.Clear();

        var depois = await JogoAsync(c, "B2");
        Assert.Equal(finalA.Horario, depois.HorarioPrevisto);
        Assert.Null(depois.NomeQuadra);

        var reserva = Assert.Single(await ReservasDePreviasAsync(c));
        Assert.Equal(As("20:33"), reserva.Horario);
        Assert.Null(reserva.NomeQuadra);
    }

    [Fact]
    public async Task No_torneio_por_ordem_a_previa_troca_e_a_final_nasce_na_hora_reservada_sem_quadra()
    {
        // O "por ordem" tem hora desde 09/09 (Services/OrdemDeLiberacao): a Mesa decide a QUADRA,
        // o horário existe. É o torneio do Er — e foi nele que o botão não apareceu (10/09/2026),
        // porque a primeira versão travava a troca com prévia no por ordem: o robô saía antes de
        // dar hora à rodada nova. Agora o robô faz o que o sorteio faz: a final nasce na hora
        // reservada, sem quadra (a Mesa chama) e com o clube carimbado.
        var c = Montar(porOrdem: true);
        var antes = await PreviaAsync(c);
        var finalA = FinalDa(antes, c.A);
        var finalB = FinalDa(antes, c.B);

        var controller = Controller(c);
        await controller.TrocarHorario(c.Torneio.Id, Previa(c.A, "Final", 1), Previa(c.B, "Final", 1));

        Assert.Null(controller.TempData["Erro"]);
        Assert.Equal(2, (await ReservasAsync(c)).Count);

        await FinalizarAsync(c, "A1", "A2");

        var final = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        Assert.Equal(finalB.Horario, final.HorarioPrevisto);
        Assert.Null(final.NomeQuadra);
        Assert.NotNull(finalA.Horario);   // a prévia tinha hora — é o que faz a troca existir
    }

    [Fact]
    public async Task Mudar_de_quadra_pra_uma_quadra_reservada_troca_de_quadra_com_a_reserva()
    {
        // "Mudar de quadra" só enxergava jogos reais: a Quadra 1 das 22:00 parecia livre, mas
        // estava reservada pra Final da A. Sem isto, o jogo real ia pra lá e a final nascia em
        // cima dele — dois jogos na mesma quadra no mesmo minuto, a única coisa que a grade não
        // pode produzir. A mesma regra do jogo real: quadra com dono TROCA de dono.
        var c = Montar(quadras: new[] { "Quadra 1", "Quadra 2" });
        await ReservarAsync(c, c.A, "Final", 1, "22:00", quadra: "Quadra 1");

        var b2 = await JogoAsync(c, "B2");
        b2.HorarioPrevisto = As("22:00");
        b2.NomeQuadra = "Quadra 2";
        await c.Ctx.SaveChangesAsync();

        await Controller(c).TrocarQuadra(c.Torneio.Id, b2.Id, "Quadra 1");
        c.Ctx.ChangeTracker.Clear();

        Assert.Equal("Quadra 1", (await JogoAsync(c, "B2")).NomeQuadra);
        var reserva = Assert.Single(await ReservasDePreviasAsync(c));
        Assert.Equal("Quadra 2", reserva.NomeQuadra);
    }

    // ═══ MUDAR A QUADRA DE UMA PRÉVIA (19/11/2026) ═══
    // 🗣️ Felipe, na prévia das quartas da Wallau: *"Permita aqui trocar a quadra também, lembrando
    // que tem que trocar por outra quadra e no mesmo horário"*. O horário não muda nunca: quadra
    // livre vira reserva da prévia; quadra com jogo naquele horário troca com ele.

    private static string OutraQuadra(string? atual) => atual == "Quadra 1" ? "Quadra 2" : "Quadra 1";

    [Fact]
    public async Task Mudar_a_quadra_de_uma_previa_pra_quadra_livre_reserva_no_mesmo_horario()
    {
        var c = Montar(quadras: new[] { "Quadra 1", "Quadra 2" });
        var antes = FinalDa(await PreviaAsync(c), c.A);
        var destino = OutraQuadra(antes.Quadra);
        var previaDeAntes = await PreviaAsync(c);
        Assert.DoesNotContain(previaDeAntes, j => j.Horario == antes.Horario && j.Quadra == destino);

        var controller = Controller(c);
        await controller.TrocarQuadra(c.Torneio.Id, 0, destino, previa: Previa(c.A, "Final", 1));

        Assert.Null(controller.TempData["Erro"]);
        var depois = FinalDa(await PreviaAsync(c), c.A);
        Assert.Equal(antes.Horario, depois.Horario);
        Assert.Equal(destino, depois.Quadra);
        var reserva = Assert.Single(await ReservasDePreviasAsync(c));
        Assert.Equal((antes.Horario, destino), (reserva.Horario, reserva.NomeQuadra));
    }

    [Fact]
    public async Task Mudar_a_quadra_de_uma_previa_pra_quadra_com_jogo_no_mesmo_horario_troca_as_duas()
    {
        var c = Montar(quadras: new[] { "Quadra 1", "Quadra 2" });
        var antes = FinalDa(await PreviaAsync(c), c.A);
        var destino = OutraQuadra(antes.Quadra);

        // Um jogo real da OUTRA categoria no mesmo horário, na quadra de destino.
        var b2 = await JogoAsync(c, "B2");
        b2.HorarioPrevisto = antes.Horario;
        b2.NomeQuadra = destino;
        await c.Ctx.SaveChangesAsync();
        var antesComOReal = FinalDa(await PreviaAsync(c), c.A);
        Assert.Equal(antes.Horario, antesComOReal.Horario);

        var controller = Controller(c);
        await controller.TrocarQuadra(c.Torneio.Id, 0, destino, previa: Previa(c.A, "Final", 1));
        c.Ctx.ChangeTracker.Clear();

        Assert.Null(controller.TempData["Erro"]);
        var real = await JogoAsync(c, "B2");
        Assert.Equal(antes.Horario, real.HorarioPrevisto);
        Assert.Equal(antesComOReal.Quadra, real.NomeQuadra);
        var depois = FinalDa(await PreviaAsync(c), c.A);
        Assert.Equal((antes.Horario, destino), (depois.Horario, depois.Quadra));
    }

    [Fact]
    public async Task Mudar_a_previa_pra_quadra_que_ela_ja_esta_ou_que_nao_existe_e_recusado()
    {
        var c = Montar(quadras: new[] { "Quadra 1", "Quadra 2" });
        var antes = FinalDa(await PreviaAsync(c), c.A);

        var mesma = Controller(c);
        await mesma.TrocarQuadra(c.Torneio.Id, 0, antes.Quadra!, previa: Previa(c.A, "Final", 1));
        Assert.NotNull(mesma.TempData["Erro"]);

        var inexistente = Controller(c);
        await inexistente.TrocarQuadra(c.Torneio.Id, 0, "Quadra 9", previa: Previa(c.A, "Final", 1));
        Assert.NotNull(inexistente.TempData["Erro"]);

        Assert.Empty(await ReservasAsync(c));
    }

    [Fact]
    public async Task Troca_que_faz_outra_reserva_deixar_de_valer_apaga_a_reserva_e_avisa()
    {
        // A Final da A está reservada pras 21:00 (vale: a Semifinal 2 da A acaba 20:33). Aí o
        // organizador troca a Semifinal 2 da A (20:22) com a Quartas 4 da B (20:55): a semi passa
        // a acabar 21:06, e a reserva das 21:00 deixa de valer. Ela não pode ficar no banco
        // calada — a prévia e o robô a ignorariam e o organizador só descobriria olhando. A
        // troca acontece, a reserva morta some, e a mensagem diz.
        var c = Montar(faseDaB: "Quartas de Final");
        await ReservarAsync(c, c.A, "Final", 1, "21:00");
        var a2 = await JogoAsync(c, "A2");
        var b4 = await JogoAsync(c, "B4");

        var controller = Controller(c);
        await controller.TrocarHorario(c.Torneio.Id, a2.Id.ToString(), b4.Id.ToString());

        Assert.Null(controller.TempData["Erro"]);
        c.Ctx.ChangeTracker.Clear();
        Assert.Equal(As("20:55"), (await JogoAsync(c, "A2")).HorarioPrevisto);
        Assert.Empty(await ReservasDePreviasAsync(c));

        // ⚠️ NA MENSAGEM DE SUCESSO, e não num TempData["Aviso"] à parte: a página Jogos (de onde
        // o organizador troca) só mostra Sucesso e Erro — o aviso separado era descartado calado.
        var mensagem = Assert.IsType<string>(controller.TempData["Sucesso"]);
        Assert.Contains("deixou de valer", mensagem);
        Assert.Contains("3ª Feminina", mensagem);
    }

    // ⚠️ A REGRA VIROU AO CONTRÁRIO EM 22/11/2026 (Wallau). Até aqui a reserva com a pessoa em
    // outro jogo MORRIA e o jogo ia "pra grade" — a primeira quadra livre do torneio. 🗣️ Rafael:
    // *"do nada, um jogo que era às 22:20 mudou pra amanhã 13h"* — a Quartas 3 da 4ª, com o Matheus
    // Gerlach também na Quartas 1 da 3ª às 22:20, foi parar DEPOIS da própria semifinal. Decisão do
    // Felipe: **manter o horário prometido e avisar o organizador** — quem resolve é ele, na mão.
    [Fact]
    public async Task A_reserva_vale_mesmo_com_a_pessoa_em_outro_jogo_e_o_organizador_e_avisado()
    {
        // O jogador P joga na A e na B. A Final da A está reservada pras 22:00 na Quadra 1, e a B
        // tem um jogo com P às 22:00 na Quadra 2 (a prévia não sabe quem joga, então não tinha como
        // evitar).
        var c = Montar(quadras: new[] { "Quadra 1", "Quadra 2" });
        await ReservarAsync(c, c.A, "Final", 1, "22:00", quadra: "Quadra 1");

        var a1 = await c.Ctx.Partidas.Include(p => p.Dupla1).SingleAsync(p => p.Codigo == "A1");
        var b2 = await c.Ctx.Partidas.Include(p => p.Dupla1).SingleAsync(p => p.Codigo == "B2");
        a1.Dupla1.Jogador1Id = b2.Dupla1.Jogador1Id;   // P joga nas duas categorias
        b2.HorarioPrevisto = As("22:00");
        b2.NomeQuadra = "Quadra 2";
        await c.Ctx.SaveChangesAsync();

        await FinalizarAsync(c, "A1", "A2");           // a Dupla1 da A1 (com P) vence e vai pra final

        var final = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        Assert.Equal(As("22:00"), final.HorarioPrevisto);   // o prometido não se mexe
        Assert.Equal("Quadra 1", final.NomeQuadra);

        // E quem organiza vê o conflito na aba Jogos, com o nome do jogo.
        c.Ctx.ChangeTracker.Clear();
        var controller = Controller(c);
        Assert.IsType<ViewResult>(await controller.Jogos(c.Torneio.Id, null, null));
        List<string> avisos = Assert.IsType<List<string>>((object?)controller.ViewBag.PessoasEmDoisJogos);
        Assert.Contains(avisos, a => a.Contains("Final", StringComparison.Ordinal));
    }

    // ═══ JOGO MOVIDO À MÃO NÃO É MOVIDO DE NOVO (22/11/2026, Wallau) ═══
    //
    // 🗣️ Felipe: *"Se foi movido pelo organizador, não mova novamente"*. Até aqui a troca na mão
    // matava a reserva do jogo (horário ≠ reserva → morta), e sem reserva ele virava "fora de ordem"
    // na próxima rodada que nascesse em qualquer categoria — e o robô o remarcava. Agora a mão do
    // organizador VIRA a promessa: o jogo fica onde ele pôs.
    //
    // O cenário: Final da A nasce, o organizador a põe às 22:30 (Quadra Central, uma quadra só). Aí
    // as Quartas da B acabam e a Semifinal da B nasce — e a Final da A, posto maior, fica "fora de
    // ordem" em relação a ela.
    private async Task<Partida> FinalDaAMovidaAsync(Cenario c, Func<Padelizou.Controllers.TorneiosController, Partida, Task> mover)
    {
        await FinalizarAsync(c, "A1", "A2");
        var final = await c.Ctx.Partidas.SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        await mover(Controller(c), final);
        c.Ctx.ChangeTracker.Clear();
        return await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == final.Id);
    }

    [Fact]
    public async Task Jogo_com_horario_definido_a_mao_nao_e_remarcado_quando_outra_categoria_avanca()
    {
        var c = Montar(faseDaB: "Quartas de Final");
        var movida = await FinalDaAMovidaAsync(c, (ctrl, final) =>
            ctrl.DefinirHorario(c.Torneio.Id, ReferenciaDoJogo.Real(final.Id).ToString(), As("22:30")));
        Assert.Equal(As("22:30"), movida.HorarioPrevisto);

        await FinalizarAsync(c, "B1", "B2", "B3", "B4");   // nasce a Semifinal da B

        var depois = await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == movida.Id);
        Assert.Equal(As("22:30"), depois.HorarioPrevisto);
        Assert.Equal(movida.NomeQuadra, depois.NomeQuadra);
    }

    [Fact]
    public async Task Jogo_com_quadra_trocada_a_mao_nao_e_remarcado_quando_outra_categoria_avanca()
    {
        var c = Montar(faseDaB: "Quartas de Final", quadras: new[] { "Quadra 1", "Quadra 2" });
        var movida = await FinalDaAMovidaAsync(c, (ctrl, final) =>
            ctrl.TrocarQuadra(c.Torneio.Id, final.Id, OutraQuadra(final.NomeQuadra)));

        await FinalizarAsync(c, "B1", "B2", "B3", "B4");

        var depois = await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == movida.Id);
        Assert.Equal(movida.HorarioPrevisto, depois.HorarioPrevisto);
        Assert.Equal(movida.NomeQuadra, depois.NomeQuadra);
    }

    [Fact]
    public async Task Jogos_trocados_de_horario_a_mao_nao_sao_remarcados_quando_outra_categoria_avanca()
    {
        // A Final da A troca de horário com a Quartas 4 da B (jogo real, 20:55).
        var c = Montar(faseDaB: "Quartas de Final");
        var b4 = await JogoAsync(c, "B4");
        var movida = await FinalDaAMovidaAsync(c, (ctrl, final) =>
            ctrl.TrocarHorario(c.Torneio.Id, final.Id.ToString(), b4.Id.ToString()));
        Assert.Equal(As("20:55"), movida.HorarioPrevisto);

        // As quartas da B acabam e as semis dela nascem — a Final da A fica fora de ordem.
        await FinalizarAsync(c, "B1", "B2", "B3", "B4");

        var depois = await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == movida.Id);
        Assert.Equal(As("20:55"), depois.HorarioPrevisto);
    }

    [Fact]
    public async Task Jogo_que_atrasou_na_hora_prometida_nao_e_remarcado_sozinho()
    {
        // A Final da A nasce na reserva das 20:44. O torneio anda (as quartas da B são jogadas e
        // encerradas depois disso, o relógio do torneio passa das 20:44) e a Final ainda não entrou
        // em quadra. Quando a Semifinal da B nasce, a Final não pode ser remarcada pelo robô.
        var c = Montar(faseDaB: "Quartas de Final");
        await ReservarAsync(c, c.A, "Final", 1, "21:30");
        await FinalizarAsync(c, "A1", "A2");
        var final = await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.CategoriaId == c.A.Id && p.Fase == "Final");
        Assert.Equal(As("21:30"), final.HorarioPrevisto);

        // As quartas da B são jogadas tarde: o relógio do torneio passa das 21:30.
        foreach (var codigo in new[] { "B1", "B2", "B3", "B4" })
        {
            var jogo = await c.Ctx.Partidas.SingleAsync(p => p.Codigo == codigo);
            jogo.HorarioPrevisto = As("21:40");
        }
        await c.Ctx.SaveChangesAsync();
        c.Ctx.ChangeTracker.Clear();
        await FinalizarAsync(c, "B1", "B2", "B3", "B4");

        var depois = await c.Ctx.Partidas.AsNoTracking().SingleAsync(p => p.Id == final.Id);
        Assert.Equal(As("21:30"), depois.HorarioPrevisto);
    }

    [Fact]
    public async Task A_rodada_de_outra_categoria_nao_ocupa_o_slot_reservado_pra_um_jogo_que_ainda_vai_nascer()
    {
        // Uma quadra. A Final da A está reservada pras 21:06, e a A ainda está na semifinal. As
        // Quartas da B fecham primeiro e a Semifinal da B nasce: sem enxergar a reserva, o encaixe
        // a poria justamente às 21:06 — e a final nasceria em cima dela. A reserva de um jogo que
        // ainda vai nascer entra no encaixe como jogo marcado (ReservasDeHorario.AindaPorNascer).
        var c = Montar(faseDaB: "Quartas de Final");
        await ReservarAsync(c, c.A, "Final", 1, "21:06");

        await FinalizarAsync(c, "B1", "B2", "B3", "B4");

        var semisDaB = await c.Ctx.Partidas.Where(p => p.CategoriaId == c.B.Id && p.Fase == "Semifinal").ToListAsync();
        Assert.Equal(2, semisDaB.Count);
        Assert.All(semisDaB, s => Assert.NotNull(s.HorarioPrevisto));
        Assert.DoesNotContain(semisDaB, s => s.HorarioPrevisto == As("21:06"));
        Assert.Single(await ReservasAsync(c));         // a reserva continua viva, esperando a final
    }

    // ═══ OS HORÁRIOS QUE A TELA OFERECE (10/09/2026) ═══
    //
    // 🗣️ *"ao alterar o horario, deixe para que fique mais facil seguindo a ordem padrão do jogo
    // (nesse torneio é de 50 em 50 min)"*. A régua mora em Services/HorariosDaGrade e está
    // travada lá; o que MORA AQUI é a ligação — a lista precisa sair da ação com os horários
    // deste torneio, com a ocupação lida dos jogos e com o horário das PRÉVIAS incluído, senão
    // abrir o modal numa prévia mostra o seletor sem nada marcado.
    [Fact]
    public async Task A_tela_oferece_os_horarios_da_grade_com_a_ocupacao_e_os_das_previas()
    {
        var c = Montar();
        var previa = FinalDa(await PreviaAsync(c), c.B);

        var controller = Controller(c);
        Assert.IsType<ViewResult>(await controller.Jogos(c.Torneio.Id, null, null));
        var slots = (List<HorariosDaGrade.Slot>)controller.ViewBag.SlotsDaGrade;

        // O passo é o do torneio (11 min aqui), começando na abertura da grade.
        Assert.Equal(Dia.AddHours(8), slots[0].Horario);
        Assert.Equal(Dia.AddHours(8).AddMinutes(Duracao), slots[1].Horario);

        // A ocupação vem dos jogos reais: às 20:00 está o A1, e a quadra é uma só.
        var vinteEmPonto = slots.Single(s => s.Horario == As("20:00"));
        Assert.Equal(1, vinteEmPonto.Ocupadas);
        Assert.True(vinteEmPonto.Lotado);

        // E o horário da prévia está lá pra poder ser o "atual" do seletor.
        Assert.Contains(previa.Horario!.Value, slots.Select(s => s.Horario));
    }
}
