using Microsoft.EntityFrameworkCore;
using Padelizou.Models;
using padelizou.Models;

namespace Padelizou.Services;

// O SORTEIO DE UMA CATEGORIA (02/12/2026) — o corpo que morava dentro do laço do
// TorneiosController.GerarChaves, tirado de lá SEM mudar uma linha da regra, pra ter um dono só:
// o GerarChaves sorteia todas as categorias com ele, e o "refazer a chave da categoria" (incluir
// ou excluir dupla depois do sorteio — 🗣️ Felipe: *"avisa que terá que refazer o sorteio e
// chaveamento, e se o usuario aceitar, refaz o chaveamento"*) sorteia só uma, com as outras
// categorias intactas.
public class ChaveDaCategoria
{
    private readonly DbPadelContext _context;
    private readonly IEstatisticasService _estatisticas;

    public ChaveDaCategoria(DbPadelContext context, IEstatisticasService estatisticas)
    {
        _context = context;
        _estatisticas = estatisticas;
    }

    // Grava os grupos da categoria e põe os jogos dela em `jogosPraAgendar` (sem horário).
    // Devolve o motivo quando a categoria não pode ser sorteada; nulo quando sorteou ou não há
    // o que sortear (menos de 2 duplas, DTN).
    //
    // `horariosDosGrupos` (03/12/2026, Services/GruposSemConflito): os horários em que a fase de
    // grupos pode acontecer. Com eles, o sorteio troca de grupo — na mesma faixa, nunca o cabeça —
    // a dupla que cairia com outra sem horário em comum, e escreve em `avisos` o que trocou e o
    // que não deu pra separar. Nulo: os grupos saem só pelo ranking, como antes.
    public async Task<string?> SortearAsync(Torneio torneio, Categoria categoria,
        IReadOnlyDictionary<int, int> pontosPorJogador, List<Partida> jogosPraAgendar,
        IReadOnlyList<DateTime>? horariosDosGrupos = null, List<string>? avisos = null)
    {
        // Treta: DTN e Finalíssima não se sorteiam — o robô as monta (Services/ChaveDtn).
        // A DTN pode estar aqui VAZIA, criada pra prévia: tratá-la como chave direta
        // recusaria o sorteio inteiro por "duplas insuficientes".
        if (categoria.PapelDaChave != null) return null;

        // ---- Ramo de TIMES: grupos definidos pelo organizador, sorteio aleatório ----
        // (time não tem ranking de pontos — cabeça de chave aqui seria loteria fingida)
        if (categoria.DeTimes)
        {
            var times = categoria.Duplas.Where(d => d.EhTime && !d.EmListaDeEspera).ToList();
            if (times.Count < 2) return null;

            var embaralhados = times.OrderBy(_ => Guid.NewGuid()).ToList();
            var gruposDeTimes = CategoriaDeTimes.Distribuir(embaralhados, categoria.QuantidadeGrupos!.Value);

            var gruposDeTimesCriados = new List<GrupoTorneio>();
            for (int i = 0; i < gruposDeTimes.Count; i++)
            {
                var novoGrupo = new GrupoTorneio { CategoriaId = categoria.Id, Nome = $"Grupo {(char)('A' + i)}" };
                _context.Add(novoGrupo);
                gruposDeTimesCriados.Add(novoGrupo);
            }
            await _context.SaveChangesAsync();

            for (int i = 0; i < gruposDeTimes.Count; i++)
            {
                char letra = (char)('A' + i);
                foreach (var time in gruposDeTimes[i])
                {
                    time.GrupoTorneioId = gruposDeTimesCriados[i].Id;
                    time.Grupo = letra.ToString();
                }

                // Todos contra todos dentro do grupo — a mesma Partida das duplas.
                for (int a = 0; a < gruposDeTimes[i].Count; a++)
                {
                    for (int b = a + 1; b < gruposDeTimes[i].Count; b++)
                    {
                        jogosPraAgendar.Add(new Partida
                        {
                            TorneioId = torneio.Id,
                            CategoriaId = categoria.Id,
                            Dupla1Id = gruposDeTimes[i][a].Id,
                            Dupla2Id = gruposDeTimes[i][b].Id,
                            Fase = $"Grupo {letra}",
                            Status = "Agendada",
                            Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper()
                        });
                    }
                }
            }
            return null;   // o caminho de duplas abaixo não vale pra times
        }
        // Quem entra no sorteio: todo mundo com vaga confirmada. Desde 09/09/2026 a
        // inscrição SEM PARCEIRO entra também, ocupando a vaga dela com a segunda posição
        // em aberto (ver Services/ForaDoSorteio) — só a lista de espera fica fora.
        var duplas = categoria.Duplas.Where(d => !ForaDoSorteio.FicaDeFora(d)).ToList();

        // CORREÇÃO DA REGRA DE OURO:
        // O mínimo para ter jogo não é 3, é 2 duplas (Para uma chave final direta)!
        if (duplas.Count < 2) return null;

        // ---- Ramo de CHAVE DIRETA: mata-mata puro, sem grupo nenhum ----
        // Sorteio limpo, sem cabeça de chave: as duplas aqui são remontadas
        // misturando categorias, então ninguém tem campanha comparável — semear por
        // ranking seria dar ares de critério a um chute.
        if (categoria.ChaveDireta)
        {
            if (ChaveamentoMataMata.ProblemaNaChaveDireta(duplas.Count) is { } problemaChave)
            {
                return $"{categoria.Nome}: {problemaChave}";
            }

            var sorteadas = duplas.OrderBy(_ => Guid.NewGuid()).Select(d => d.Id).ToList();
            var primeiraRodada = ChaveamentoMataMata.MontarChaveDireta(sorteadas);

            jogosPraAgendar.AddRange(primeiraRodada.Confrontos.Select(confronto => new Partida
            {
                TorneioId = torneio.Id,
                CategoriaId = categoria.Id,
                Dupla1Id = confronto.Dupla1Id,
                Dupla2Id = confronto.Dupla2Id,
                Fase = primeiraRodada.Fase,
                Status = "Agendada",
                Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper()
            }));

            // Quem pegou bye não ganha partida agora — é a AUSÊNCIA de partida que
            // o robô lê depois pra somá-lo aos vencedores da primeira rodada.
            return null;
        }

        if (ChaveamentoMataMata.ProblemaNosGrupos(duplas.Count, categoria.QuantidadeGrupos, categoria.TodosContraTodos)
            is { } problemaGrupos)
        {
            return $"{categoria.Nome}: {problemaGrupos}";
        }

        // ORDENAÇÃO PELO RANKING (Define os Cabeças de Chave)
        //
        // ⚠️ O `ThenBy(Guid)` É O SORTEIO, e sem ele NÃO HAVIA SORTEIO NENHUM aqui
        // (09/09/2026 — Felipe: "por que que toda vez q eu gero o sorteio, esta vindo
        // igual, o chaveamento, os horarios dos jogos e tudo mais?"). Daqui pra baixo
        // tudo é função PURA desta lista: os grupos de 2 do resto, o zigue-zague, a
        // letra do grupo, os confrontos — e a grade de horários por tabela, já que ela
        // nasce da lista de jogos e de `AberturaDaGrade`, que é data fixa.
        //
        // E `OrderByDescending` do LINQ é ordenação ESTÁVEL: o empate preservava a
        // ordem de carga do EF, então com quase todo mundo em 0 ponto a chave saía na
        // ordem de INSCRIÇÃO, igual a cada clique. Os `OrderBy(Guid.NewGuid())` que
        // sorteiam de verdade só existiam nos ramos de times e de chave direta.
        //
        // ⚠️ SORTEIA O DESEMPATE, NÃO A ORDEM INTEIRA: quem tem ranking continua
        // semeado por ranking, que é o que impede dois favoritos no mesmo grupo.
        // ⚠️ O SEGUNDO JOGADOR PODE NÃO EXISTIR (09/09/2026): dupla inscrita sozinha
        // entra na chave com a vaga em aberto. Aqui morava `d.Jogador2Id!.Value`, e o
        // `!` só calava o compilador — no primeiro sorteio com inscrição sozinha isso
        // era `InvalidOperationException` e um 500 na cara do organizador, antes de
        // gravar grupo nenhum. Quem tem meia dupla soma meia semeadura, que é o certo:
        // o ranking dela é só o do jogador que existe.
        //
        // 11/11/2026: os cabeças ESCOLHIDOS pelo organizador vêm antes do ranking — a
        // régua inteira mora em Services/CabecasDeChave.
        var duplasOrdenadas = CabecasDeChave.Ordenar(duplas,
            d => pontosPorJogador.GetValueOrDefault(d.Jogador1Id)
                 + (d.Jogador2Id is int parceiro ? pontosPorJogador.GetValueOrDefault(parceiro) : 0));

        // O normal dos torneios é fechar em grupos de 3 duplas. Quando o total não é
        // múltiplo de 3, os melhores rankeados resolvem em grupo(s) de 2 (chave direta),
        // e o restante (sempre múltiplo de 3 depois disso) fecha em grupos de 3 normalmente:
        //   - sobra 2 (ex: 14 duplas): 1º x 2º vira um grupo de 2 só, o resto (12) fecha em 4 grupos de 3.
        //   - sobra 1 (ex: 13 duplas): os 4 melhores viram 2 grupos de 2 (1º x 4º e 2º x 3º),
        //     o resto (9) fecha em 3 grupos de 3.
        int n = duplasOrdenadas.Count;
        var gruposDeDuplas = new List<List<Dupla>>();
        // Quantos grupos do começo são só de cabeças (os de 2, quando o total não fecha em 3) —
        // esses ficam fora do ajuste de horário. Grupo único também: não há com quem trocar.
        int primeiroGrupoPorFaixa = 0;

        // QUANTOS GRUPOS, quando o organizador disse (Services/SorteioDosGrupos, 27/11/2026):
        // a mesma régua de faixas, em N grupos. Número que não fecha (menos de 2 duplas
        // por grupo) cai na regra de sempre em vez de travar o sorteio.
        // TODOS CONTRA TODOS (01/12/2026, Categoria.TodosContraTodos): um grupo só, com todo
        // mundo — e o robô não monta mata-mata nenhum depois dele.
        if (categoria.TodosContraTodos)
        {
            gruposDeDuplas.Add(duplasOrdenadas);
        }
        else if (categoria.QuantidadeGrupos is int quantosGrupos && SorteioDosGrupos.Valido(quantosGrupos, n))
        {
            gruposDeDuplas.AddRange(SorteioDosGrupos.EmGrupos(duplasOrdenadas, quantosGrupos));
        }
        else if (n < 3)
        {
            gruposDeDuplas.Add(duplasOrdenadas); // 2 duplas: só dá pra ter a chave direta 1x2
        }
        else
        {
            int resto = n % 3;
            List<Dupla> restantes;

            if (resto == 1)
            {
                gruposDeDuplas.Add(new List<Dupla> { duplasOrdenadas[0], duplasOrdenadas[3] });
                gruposDeDuplas.Add(new List<Dupla> { duplasOrdenadas[1], duplasOrdenadas[2] });
                restantes = duplasOrdenadas.Skip(4).ToList();
                primeiroGrupoPorFaixa = 2;
            }
            else if (resto == 2)
            {
                gruposDeDuplas.Add(new List<Dupla> { duplasOrdenadas[0], duplasOrdenadas[1] });
                restantes = duplasOrdenadas.Skip(2).ToList();
                primeiroGrupoPorFaixa = 1;
            }
            else
            {
                restantes = duplasOrdenadas;
            }

            int numGruposDeTres = restantes.Count / 3;
            if (numGruposDeTres > 0)
            {
                var bucket = new List<Dupla>[numGruposDeTres];
                for (int i = 0; i < numGruposDeTres; i++) bucket[i] = new List<Dupla>();

                // DISTRIBUIÇÃO POR FAIXAS (1 cabeça de chave forte/médio/fraco por grupo).
                //
                // A lista chega ordenada do melhor pro pior e é fatiada em FAIXAS de
                // `numGruposDeTres`. A primeira faixa abre os grupos na ordem (o 1º do
                // ranking abre o Grupo A); TODA faixa seguinte entra INVERTIDA, então o
                // grupo do cabeça mais forte recebe o PIOR de cada faixa.
                //
                // ⚠️ ISTO NÃO É A SERPENTINA CLÁSSICA, e a diferença foi pedida pelo
                // Felipe (09/09/2026): "Grupo A (1º do ranking, 9º do ranking e 6º) /
                // Grupo B (2º, 8º, 5º) / Grupo C (3º, 7º, 4º)". A serpentina (A→C, C→A,
                // A→C) recomeçava em A na terceira faixa e dava Grupo A = 1º, 6º, 7º
                // contra Grupo C = 3º, 4º, 9º — somando as colocações, o grupo do LÍDER
                // saía o mais forte (14) e o do 3º cabeça o mais fraco (16). Ser cabeça
                // de chave PUNIA. O equilíbrio aqui é o mesmo (as somas continuam
                // 14/15/16), só que agora a favor de quem se classificou melhor, que é
                // a convenção de todo torneio semeado.
                for (int posicao = 0; posicao < restantes.Count; posicao++)
                {
                    int dentroDaFaixa = posicao % numGruposDeTres;
                    int grupoIndex = posicao < numGruposDeTres
                        ? dentroDaFaixa                                 // 1ª faixa: A, B, C…
                        : numGruposDeTres - 1 - dentroDaFaixa;          // as demais: …C, B, A
                    bucket[grupoIndex].Add(restantes[posicao]);
                }
                gruposDeDuplas.AddRange(bucket);
            }
        }

        // ── NINGUÉM NO MESMO GRUPO SEM HORÁRIO EM COMUM (03/12/2026, Services/GruposSemConflito) ──
        // Os grupos por faixa (bucket e "N grupos") guardam a faixa na POSIÇÃO de cada dupla no
        // grupo — é isso que deixa a troca de mesma posição manter cabeças e equilíbrio.
        if (horariosDosGrupos is { Count: > 0 } && !categoria.TodosContraTodos
            && gruposDeDuplas.Count - primeiroGrupoPorFaixa > 1)
        {
            var ajuste = GruposSemConflito.Ajustar(gruposDeDuplas, primeiroGrupoPorFaixa,
                GruposSemConflito.Custo(torneio, horariosDosGrupos));

            foreach (var (saiu, entrou) in ajuste.Trocas)
                avisos?.Add($"{categoria.Nome}: {saiu.NomeDeExibicao} trocou de grupo com "
                    + $"{entrou.NomeDeExibicao} (mesma faixa do ranking), pra que todo jogo do grupo "
                    + "tenha um horário que sirva às duas duplas.");
            foreach (var (a, b) in ajuste.SemHorarioComum)
                avisos?.Add($"{categoria.Nome}: {a.NomeDeExibicao} × {b.NomeDeExibicao} não têm horário em "
                    + "comum antes do mata-mata e nenhuma troca de grupo resolveu — o jogo vai cair "
                    + "dentro de um impedimento. Confira antes de publicar.");
        }

        var gruposCriados = new List<GrupoTorneio>();
        for (int i = 0; i < gruposDeDuplas.Count; i++)
        {
            char letra = (char)('A' + i);
            var novoGrupo = new GrupoTorneio { CategoriaId = categoria.Id, Nome = $"Grupo {letra}" };
            _context.Add(novoGrupo);
            gruposCriados.Add(novoGrupo);
        }
        await _context.SaveChangesAsync();

        // Vincula as duplas aos grupos E gera os jogos. Antes, este passo só setava o
        // GrupoTorneioId: as duplas ficavam com Grupo(str) nulo e NENHUMA partida era
        // criada, então o torneio travava em "Fase de Grupos" sem jogos pra registrar e
        // sem como avançar pro mata-mata (que agrupa por dupla.Grupo).
        for (int i = 0; i < gruposDeDuplas.Count; i++)
        {
            char letra = (char)('A' + i);
            var duplasDoGrupo = gruposDeDuplas[i];

            foreach (var dupla in duplasDoGrupo)
            {
                dupla.GrupoTorneioId = gruposCriados[i].Id;
                dupla.Grupo = letra.ToString();
            }

            // Todos contra todos dentro do grupo.
            for (int a = 0; a < duplasDoGrupo.Count; a++)
            {
                for (int b = a + 1; b < duplasDoGrupo.Count; b++)
                {
                    jogosPraAgendar.Add(new Partida
                    {
                        TorneioId = torneio.Id,
                        CategoriaId = categoria.Id,
                        Dupla1Id = duplasDoGrupo[a].Id,
                        Dupla2Id = duplasDoGrupo[b].Id,
                        Fase = $"Grupo {letra}",
                        Status = "Agendada",
                        Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper()
                    });
                }
            }
        }
        return null;
    }

    // ── REFAZER SÓ ESTA CATEGORIA ───────────────────────────────────────────────────────────
    // A regra do Felipe: *"a exclusão de dupla é somente antes de começar os jogos"*. Aqui o
    // limite é a CATEGORIA: com qualquer jogo dela em quadra ou fechado, sortear de novo apagaria
    // placar — daí pra frente quem não puder jogar leva W.O.
    public async Task<string?> PorQueNaoRefazAsync(Categoria categoria)
    {
        if (categoria.PapelDaChave != null || categoria.DuplasNoDtnPorGrupo > 0)
            return "Esta categoria tem DTN — pra mudar as duplas, desfaça o sorteio do torneio.";
        if (await _context.Partidas.AnyAsync(p => p.CategoriaId == categoria.Id && p.Status != "Agendada"))
            return "Já tem jogo desta categoria em andamento ou finalizado — não dá pra refazer a chave. "
                + "Quem não puder jogar leva W.O.";
        return null;
    }

    // Apaga a chave da categoria: jogos, grupos e reservas de horário. As duplas ficam.
    // O chaveamento desenhado à mão (CruzamentoDoMataMata) vai junto: foi desenhado sobre grupos
    // que deixaram de existir. A folga pela campanha não fala de grupo nenhum: é escolha do
    // organizador, e fica.
    //
    // ⚠️ QUEM CHAMA É QUE GRAVA (25/12/2026): a inscrição que sai vai na mesma gravação dos jogos dela —
    // a partida aponta pra dupla, e gravar em duas vezes deixaria a categoria sem chave se a segunda falhasse.
    public async Task LimparAsync(Categoria categoria)
    {
        _context.Partidas.RemoveRange(await _context.Partidas.Where(p => p.CategoriaId == categoria.Id).ToListAsync());
        _context.ReservasDeHorario.RemoveRange(await _context.ReservasDeHorario.Where(r => r.CategoriaId == categoria.Id).ToListAsync());
        foreach (var dupla in await _context.Duplas.Where(d => d.CategoriaId == categoria.Id).ToListAsync())
        {
            dupla.GrupoTorneioId = null;
            dupla.Grupo = null;
        }
        _context.RemoveRange(await _context.Set<GrupoTorneio>().Where(g => g.CategoriaId == categoria.Id).ToListAsync());
        if (!AberturaPelaCampanha.Ligada(categoria)) categoria.CruzamentoDoMataMata = null;
    }

    // Sorteia a categoria de novo e encaixa os jogos dela nas vagas que sobram — os jogos das
    // outras categorias entram como intocados: não mudam de hora nem de quadra.
    //
    // 25/12/2026: "as vagas que sobram" são as do FUTURO (o torneio pode já estar andando) e as que não
    // foram prometidas a uma eliminatória de outra categoria. E, com a chave já pública, o previsto desta
    // categoria congela de novo aqui — é o Aprovar que congela, e ele já passou.
    public async Task<string?> SortearDeNovoAsync(int torneioId, int categoriaId)
    {
        var torneio = await _context.Torneios
            .Include(t => t.Categorias).ThenInclude(c => c.Duplas).ThenInclude(d => d.Jogador1)
            .Include(t => t.Categorias).ThenInclude(c => c.Duplas).ThenInclude(d => d.Jogador2)
            .FirstOrDefaultAsync(t => t.Id == torneioId);
        var categoria = torneio?.Categorias.FirstOrDefault(c => c.Id == categoriaId);
        if (torneio == null || categoria == null) return "Não encontrei essa categoria.";

        var ids = categoria.Duplas
            .SelectMany(d => new[] { (int?)d.Jogador1Id, d.Jogador2Id })
            .OfType<int>().ToList();
        var pontos = await _estatisticas.ObterPontosPorJogadorAsync(ids);

        var novos = new List<Partida>();
        // atalho: o refazer de UMA categoria sorteia só pelo ranking, sem o ajuste de horário
        // (GruposSemConflito) — a janela dos grupos dependeria da grade das outras categorias,
        // que fica intocada. O Conferir grade acusa o que cair no impedimento.
        if (await SortearAsync(torneio, categoria, pontos, novos) is { } erro) return erro;
        if (novos.Count == 0) return null;
        novos = LevasDaGrade.OrdemDaFila(novos, torneio.QuantidadeQuadras);

        var robo = new RoboDoChaveamento(_context, _estatisticas);
        var sedes = await robo.SedesAsync(torneioId);
        var dasOutras = await _context.Partidas
            .Where(p => p.TorneioId == torneioId && p.CategoriaId != categoriaId)
            .ToListAsync();
        var marcados = dasOutras.Where(p => p.HorarioPrevisto != null).ToList();
        var prometidos = ReservasDeHorario.AindaPorNascer(
            await ReservasDeHorario.DoTorneio(_context, torneioId).ToListAsync(),
            ReservasDeHorario.JogosQueExistem(dasOutras),
            (outra, fase) => LevasDaGrade.PisoDaCategoria(torneio, marcados, OrdemDasFases.Posto(fase), outra));

        LevasDaGrade.Encaixar(torneio, novos,
            LevasDaGrade.AberturaDoRecalculo(torneio, dasOutras.Where(p => p.Status != "Agendada").ToList()),
            marcados.Concat(prometidos).ToList(),
            new LevasDaGrade.Restricoes(
                RoboDoChaveamento.OcupantesPorDupla(torneio.Categorias.SelectMany(c => c.Duplas)),
                await robo.QuadrasDoTorneioAsync(torneioId),
                await robo.QuadrasPreferidasAsync(torneioId),
                JanelasDeImpedimento.PorDupla(torneio),
                ConcentracaoDeJogos.De(torneio),
                EliminatoriaNoSabado.PorCategoria(torneio),
                sedes));

        OrdemDeLiberacao.CarimbarOClube(torneio, novos, sedes);
        OrdemDeLiberacao.ApagarAsQuadras(torneio, novos);

        _context.Partidas.AddRange(novos);
        await _context.SaveChangesAsync();

        if (AprovacaoDeChaves.ChavePublicada(torneio))
        {
            CruzamentoDoMataMata.Congelar(categoria);
            await robo.GravarAGradePrevistaAsync(torneioId, categoriaId);
            await _context.SaveChangesAsync();
        }
        return null;
    }
}
