using Microsoft.EntityFrameworkCore;
using Padelizou.Models;

namespace Padelizou.Services;

// O ROBÔ QUE MONTA A CHAVE — um só, para as duas telas que finalizam partida.
//
// ⚠️ Isto aqui existe por causa do Interno de 05/08/2026. Havia DUAS implementações do mesmo
// robô, uma em cada controller, e QUAL DELAS RODAVA DEPENDIA DA TELA que o organizador usou
// pra encerrar o jogo:
//
//   • encerrou pela Mesa de Controle ou pelo card da lista  → TorneiosController.Placar
//   • encerrou pela tela cheia do Controle de Placar        → PartidasController
//
// As duas montavam o mesmo confronto (o pareamento sempre saiu de ChaveamentoMataMata), mas
// a cópia do PartidasController AGENDAVA NA MÃO: `HorarioPrevisto = DateTime.Now.AddHours(2)`
// pra todos os jogos da rodada, sem quadra e sem conferir se alguém já estava marcado naquele
// horário. Ou seja: a fase seguinte nascia com a rodada inteira no mesmo minuto, "quadra a
// definir", e a mesma pessoa podia ser chamada pra dois jogos — dependendo apenas de por onde
// o placar tinha sido lançado. É o tipo de defeito que nunca aparece testando: as duas telas
// funcionam, só não funcionam igual.
//
// A regra deste arquivo é: quem quiser criar fase de mata-mata passa por aqui. Duas cópias de
// uma regra de chaveamento elegem dois campeões diferentes no primeiro caso que divergir — e
// no Interno divergiram.
public partial class RoboDoChaveamento
{
    private readonly DbPadelContext _context;
    // Os pontos do ranking, pro desempate de grupo (ClassificacaoDeGrupos). Consultados só
    // quando algum grupo empata até eles — ver PontosSePrecisarAsync.
    private readonly IEstatisticasService _estatisticas;

    public RoboDoChaveamento(DbPadelContext context, IEstatisticasService estatisticas)
    {
        _context = context;
        _estatisticas = estatisticas;
    }

    // ===================================================================================
    // ROBÔ 1: FIM DA FASE DE GRUPOS → primeira rodada do mata-mata
    // ===================================================================================
    public async Task MontarMataMataDosGruposAsync(int categoriaId, int? torneioId)
    {
        var categoria = await _context.Categorias
            .Include(c => c.GruposTorneio)
                .ThenInclude(g => g.Duplas)
            .FirstOrDefaultAsync(c => c.Id == categoriaId);

        if (categoria == null) return;

        var partidasDeGrupo = await _context.Partidas
            .Where(p => p.CategoriaId == categoriaId
                     && (p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
            .ToListAsync();

        // Treta: com os grupos fechados, os últimos vão pra chave DTN (RoboDoChaveamento.Dtn).
        // Antes de tudo porque os caminhos do Principal abaixo têm cada um o seu `return`.
        await MontarChaveDtnSeOsGruposFecharamAsync(categoria, torneioId, partidasDeGrupo);

        // TODOS CONTRA TODOS (01/12/2026): não há mata-mata — fechado o ÚLTIMO jogo, o 1º da tabela
        // é o campeão (vitórias → saldo de games → games a favor, a régua de ClassificacaoDeGrupos).
        if (categoria.TodosContraTodos)
        {
            await CoroarTodosContraTodosAsync(categoria, torneioId, partidasDeGrupo);
            return;
        }

        // ── O AVANÇO PARCIAL DOS GRUPOS (11/09/2026) ─────────────────────────────────────
        // 🗣️ Felipe: *"quando um grupo finalizar os 3 jogos, já coloque eles para a próxima fase
        // conforme a classificação, não precisa necessariamente terminar todos os jogos dos
        // outros grupos/chaves"*.
        //
        // ⚠️ SÓ COM O CRUZAMENTO DESENHADO, e por uma razão de régua: sem desenho, quem o 1º do
        // Grupo A enfrenta sai da campanha COMPARADA de todos os grupos (MontarPrimeiraFase
        // semeia o melhor contra o pior) — enquanto o Grupo D joga não dá pra saber se o 1º do A
        // é o melhor ou o pior primeiro colocado, e o jogo criado cedo teria que ser desfeito.
        // Com o desenho (Services/CruzamentoDoMataMata) a vaga é por COLOCAÇÃO, e fica conhecida
        // no instante em que os dois grupos dela fecham. Decisão do Felipe entre as três saídas
        // possíveis: vale só com desenho — sem ele o torneio (o Er) continua letra por letra.
        // ── A CHAVE SEMPRE SAI COMO A PRÉVIA PROMETEU (12/09/2026) ───────────────────────
        //
        // 🗣️ Felipe, com o ER em quadra: *"temos q garantir q congele sempre dps q as chaves
        // forem publicadas, a menos q eu solicite alguma alteração"*.
        //
        // 🕳️ O CONGELAMENTO NA APROVAÇÃO NÃO BASTA, e é por isso que a garantia mora AQUI
        // também. Ele só alcança quem for aprovado daqui pra frente — o ER foi aprovado antes
        // de ele existir, e todo torneio já publicado idem. Sem esta linha, cada categoria
        // dependeria de alguém lembrar de apertar um botão ANTES do último jogo do grupo
        // acabar; quem esquecesse ganhava a chave embaralhada de volta, ao vivo. O `Padrao` é
        // a própria prévia escrita como desenho, então "seguir o previsto" e "seguir o
        // desenho" viraram a mesma coisa — uma régua só.
        //
        // ⚠️ QUEM DESENHOU À MÃO CONTINUA MANDANDO: o gravado vem primeiro e o `Padrao` só entra
        // quando não há desenho, ou quando ele não serve pros grupos de agora (`Previsto`). É o *"a
        // menos que eu solicite alguma alteração"*.
        //
        // ⚠️ E ISSO LIGA O AVANÇO PARCIAL DOS GRUPOS pra toda categoria, não só pras
        // desenhadas — o jogo nasce assim que os DOIS grupos dele fecham, que é o pedido de
        // 11/09/2026. Efeito colateral desejado, mas efeito colateral: está escrito aqui pra
        // ninguém descobrir isso na quadra.
        // Folga pros melhores 1ºs (Services/AberturaPelaCampanha): sem desenho por letra — o
        // motor de campanha, com a fase de grupos inteira fechada.
        if (AberturaPelaCampanha.Ligada(categoria))
        {
            await MontarMataMataDosGruposSemDesenhoAsync(categoria, torneioId, partidasDeGrupo);
            return;
        }

        if (CruzamentoDoMataMata.Previsto(categoria) is { } desenho)
        {
            if (CruzamentoDoMataMata.Gravado(categoria) == null)
            {
                // Com jogo de mata-mata já criado, o cruzamento é o dele: trocar de desenho no meio poria a
                // mesma dupla em dois jogos (25/12/2026).
                if (await _context.Partidas.AnyAsync(p => p.CategoriaId == categoriaId
                        && !(p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))) return;

                // Gravado, e não só usado: é o que a tela mostra ao organizador e o que ele edita
                // se quiser outra coisa. Um cruzamento que existe só dentro desta chamada seria
                // invisível pra quem precisa conferi-lo.
                CruzamentoDoMataMata.Congelar(categoria);
                await _context.SaveChangesAsync();
            }

            await MontarAberturaDesenhadaAsync(categoria, torneioId, desenho, partidasDeGrupo);
            return;
        }

        // Sobra pra quem não tem grupo de onde tirar vaga (categoria sem GruposTorneio): o
        // `Padrao` devolve null e quem decide é o motor de sempre.
        await MontarMataMataDosGruposSemDesenhoAsync(categoria, torneioId, partidasDeGrupo);
    }

    /// <summary>
    /// Um grupo fechou: a abertura do mata-mata recebe quem classificou e, se algum jogo dela já tinha
    /// acabado, a rodada seguinte recebe o vencedor.
    /// </summary>
    /// <remarks>
    /// 25/12/2026: com grupo aberto a quartas que acaba não avança (a folga sai da classificação), e
    /// depois ninguém voltava a perguntar — a semifinal que já tinha as duas duplas esperava a outra quartas.
    /// Fora de <see cref="MontarMataMataDosGruposAsync"/> porque é ela que <see cref="AvancarFaseAsync"/> chama.
    /// </remarks>
    public async Task GrupoFechouAsync(int categoriaId, int? torneioId)
    {
        await MontarMataMataDosGruposAsync(categoriaId, torneioId);

        var acabadas = await _context.Partidas
            .Where(p => p.CategoriaId == categoriaId && p.Status == "Finalizada")
            .Select(p => p.Fase)
            .Distinct()
            .ToListAsync();
        var abertura = acabadas.Where(ChaveamentoMataMata.EhFaseDeMataMata).OrderBy(OrdemDasFases.Posto).FirstOrDefault();
        if (abertura != null) await AvancarFaseAsync(categoriaId, torneioId, abertura);
    }

    // O caminho de SEMPRE: a fase de grupos inteira fecha e o motor semeia a primeira rodada
    // pela campanha comparada dos grupos. É o que vale pra toda categoria sem cruzamento
    // desenhado — o Er inclusive.
    private async Task MontarMataMataDosGruposSemDesenhoAsync(
        Categoria categoria, int? torneioId, List<Partida> partidasDeGrupo)
    {
        int categoriaId = categoria.Id;

        // ⚠️ A FASE DE GRUPOS PRECISA TER ACABADO — e quem confere é o robô, não quem chama.
        //
        // A classificação (ClassificacaoDeGrupos) responde com o que tem: chamada no meio da
        // fase de grupos ela devolve um pódio provisório e o mata-mata nasce dali, montado
        // sobre jogos que ainda nem aconteceram. Enquanto esta guarda ficou no CHAMADOR, uma
        // das duas telas a tinha e a outra podia não ter — que é o mesmo defeito que este
        // arquivo existe pra fechar.
        if (partidasDeGrupo.Any(p => p.Status != "Finalizada")) return;

        var partidasFinalizadas = partidasDeGrupo.Where(p => p.Status == "Finalizada").ToList();

        // Evita gerar a chave duas vezes (ex: dois finalizamentos quase simultâneos).
        bool mataMataJaGerado = await _context.Partidas.AnyAsync(p =>
            p.CategoriaId == categoriaId && !(p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")));
        if (mataMataJaGerado) return;

        var (nomeFase, confrontos) = await PrimeiraFaseAsync(categoria, partidasFinalizadas);
        if (confrontos.Count == 0) return;

        var jogosDoMataMata = confrontos
            .Select(confronto => new Partida
            {
                TorneioId = torneioId,
                CategoriaId = categoriaId,
                Dupla1Id = confronto.Dupla1Id,
                Dupla2Id = confronto.Dupla2Id,
                Status = "Agendada", // Nasce agendada para ir para a Mesa de Controle!
                Fase = nomeFase,
                Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper() // NOT NULL no banco
            })
            .ToList();

        // Nasce agendada E com hora: o mata-mata emenda no fim da fase de grupos.
        await AgendarNaGradeAsync(jogosDoMataMata, torneioId);

        _context.Partidas.AddRange(jogosDoMataMata);
        await _context.SaveChangesAsync();
    }

    // A primeira rodada que a fase de grupos fechada dá: quem cria os jogos e quem os acerta depois de
    // uma correção (RoboDoChaveamento.Correcao) fazem esta mesma conta.
    private async Task<(string Fase, List<ChaveamentoMataMata.Confronto> Confrontos)> PrimeiraFaseAsync(
        Categoria categoria, List<Partida> partidasFinalizadas)
    {
        var grupos = categoria.GruposTorneio.OrderBy(g => g.Nome).ToList();

        // Quantos passam de cada grupo — régua única em ClassificacaoDeGrupos.VagasPorGrupo:
        // 2 é a regra de sempre, e a categoria de TIMES usa o número que o organizador definiu.
        int classificamPorGrupo = ClassificacaoDeGrupos.VagasPorGrupo(categoria);

        // 1. O ranking final de cada grupo, pela régua única (Services/ClassificacaoDeGrupos)
        //    — a mesma que a tela de classificação e a detecção de bye usam.
        var duplasDosGrupos = grupos.SelectMany(g => g.Duplas).ToList();
        var pontos = await ClassificacaoDeGrupos.PontosSePrecisarAsync(
            duplasDosGrupos, partidasFinalizadas, _estatisticas.ObterPontosPorJogadorAsync);
        var classificados = ClassificacaoDeGrupos.Calcular(
            duplasDosGrupos, partidasFinalizadas, pontos, classificamPorGrupo);

        // 2. Motor único de chaveamento: TODO classificado avança; o quadro cresce pra caber
        //    todo mundo e os MELHORES pegam bye (pulam a primeira rodada). Os byes não ganham
        //    partida aqui — é a ausência dela que o robô de avanço lê depois
        //    (Services/AvancoDaChave) pra somá-los aos vencedores.
        //    O cruzamento desenhado à mão, quando existe, manda no lugar da semeadura — a
        //    decisão mora dentro do MontarPrimeiraFase, pra prévia e sorteio não divergirem.
        var (fase, confrontos, _) = ChaveamentoMataMata.MontarPrimeiraFase(
            classificados, classificamPorGrupo, categoria.CruzamentoDoMataMata,
            folgaPelaCampanha: AberturaPelaCampanha.Ligada(categoria));
        return (fase, confrontos);
    }

    // A ABERTURA DO MATA-MATA QUANDO O CRUZAMENTO FOI DESENHADO — grupo a grupo.
    //
    // O desenho diz o quadro inteiro por COLOCAÇÃO ("1A×2C|1B×2D;bye:1E"), então cada jogo
    // depende só dos SEUS dois grupos: fechados os dois, a vaga tem dono e o jogo pode ir pra
    // quadra enquanto o resto da categoria ainda joga.
    //
    // ⚠️ FORA DE ORDEM DESDE 14/11/2026, como o avanço de fase (AvancarFaseAsync). 🗣️ Felipe, com
    // a Quartas 2 da 4ª mostrando as duas duplas e ainda prévia: *"O jogo ja esta os dois
    // classificados, tem q permitir votar, por em jogo"*. O laço PARAVA no primeiro confronto sem
    // dono porque o número na fase era a ordem de criação; hoje o número é GRAVADO
    // (Partida.NumeroNaFase), e é ele que o desenho, a prévia e a reserva leem
    // (AberturaNasceForaDeOrdemTests).
    //
    // ⚠️ E NADA AVANÇA ENQUANTO ESTA FASE ESTIVER PELA METADE — a trava mora em AvancoDaChave
    // (sem a fase de grupos fechada não há bye nem vaga). Sem ela, um jogo de abertura terminado
    // sozinho viraria uma lista de UMA vaga, que o robô de progressão batizaria de "Final".
    private async Task MontarAberturaDesenhadaAsync(
        Categoria categoria, int? torneioId, CruzamentoDoMataMata.Mapa desenho,
        List<Partida> partidasDeGrupo)
    {
        // A régua única de quantas vagas cada grupo dá (ClassificacaoDeGrupos.VagasPorGrupo) —
        // o `?? 2` na mão tem gate mecânico desde 11/09/2026.
        int classificamPorGrupo = ClassificacaoDeGrupos.VagasPorGrupo(categoria);

        var duplasDosGrupos = categoria.GruposTorneio.SelectMany(g => g.Duplas).ToList();

        // Os pontos do desempate de grupo, buscados só se algum grupo empatar até o ranking
        // (ClassificacaoDeGrupos). Aqui a conta PRECISA bater com a do mata-mata definitivo —
        // é este método que cria os jogos da abertura desenhada.
        var pontosDoDesempate = await ClassificacaoDeGrupos.PontosSePrecisarAsync(
            duplasDosGrupos, partidasDeGrupo.Where(p => p.Status == "Finalizada").ToList(),
            _estatisticas.ObterPontosPorJogadorAsync);

        // O desenho serve pra ESTA categoria? A conferência é sobre o conjunto de vagas
        // (colocação × grupo), que não depende de resultado nenhum — então ela pode ser feita
        // com a classificação provisória. Desenho que não serve é descartado e quem decide é o
        // motor, como sempre: a categoria nunca fica sem mata-mata por causa de um texto torto.
        var provisorios = ClassificacaoDeGrupos.Calcular(
            duplasDosGrupos, partidasDeGrupo.Where(p => p.Status == "Finalizada").ToList(),
            pontosDoDesempate, classificamPorGrupo);
        if (CruzamentoDoMataMata.Conferir(desenho, provisorios) != null)
        {
            // Só acontece com grupo menor que o número de classificados: a vaga do desenho não tem
            // quem a ocupe. A categoria espera a fase de grupos inteira e o motor semeia quem
            // existe. (O `MontarPrimeiraFase` lá dentro faz a mesma conferência e cai na mesma
            // decisão: uma régua só.)
            if (partidasDeGrupo.Any(p => p.Status != "Finalizada")) return;

            await MontarMataMataDosGruposSemDesenhoAsync(categoria, torneioId, partidasDeGrupo);
            return;
        }

        string nomeFase = CruzamentoDoMataMata.NomeDaAbertura(desenho);

        // Quadro já passou da abertura: não se mexe mais nela. Não acontece hoje (nada avança
        // com a abertura pela metade), e é barato garantir.
        // ⚠️ AS FASES VÊM PRIMEIRO, E A PERGUNTA É FEITA EM MEMÓRIA (12/09/2026).
        //
        // 💥 ISTO DERRUBOU A MESA NO MEIO DO ER. A pergunta era feita direto no banco, com o
        // método C# dentro do predicado (`ChaveamentoMataMata.EhFaseDeMataMata(p.Fase)`), e o
        // Postgres recusa: *"Translation of method 'ChaveamentoMataMata.EhFaseDeMataMata'
        // failed"*. Finalizar jogo passou a dar erro (`POST /Partidas/ControlePlacar`,
        // `POST /Torneios/FinalizarPartida`) e as categorias ficaram sem mata-mata.
        //
        // 🕳️ E ERA LATENTE: esta linha só era alcançada por categoria com cruzamento DESENHADO
        // à mão, e nenhuma tinha. No instante em que o desenho passou a valer pra todas (o
        // congelamento, horas antes), ela virou o caminho de todo mundo.
        //
        // ⚠️ **O EF InMemory DA SUÍTE EXECUTA O MÉTODO EM MEMÓRIA SEM RECLAMAR** — os ~7.000
        // testes passavam. É a mesma família de 19/08/2026, e o projeto já tinha a lição
        // escrita em Services/ClassificacaoParaCard. Travado agora por
        // `TraducaoDaVarreduraDaChaveTests.O_robo_nao_manda_o_metodo_de_fase_pro_banco`.
        //
        // A consulta leva só o que o SQL entende (igualdade e `StartsWith`); o resto do
        // raciocínio acontece com a lista na mão.
        var fasesDaCategoria = await _context.Partidas
            .Where(p => p.CategoriaId == categoria.Id)
            .Select(p => p.Fase)
            .Distinct()
            .ToListAsync();

        if (fasesDaCategoria.Any(f => f != nomeFase && ChaveamentoMataMata.EhFaseDeMataMata(f))) return;

        var jaNaFase = await _context.Partidas
            .Where(p => p.CategoriaId == categoria.Id && p.Fase == nomeFase)
            .ToListAsync();
        var ocupados = ReservasDeHorario.NumeroNaFase(jaNaFase).Values.ToHashSet();
        if (ocupados.Count >= desenho.Confrontos.Count) return;

        // A classificação SÓ DOS GRUPOS QUE FECHARAM. Um grupo em andamento devolve pódio
        // provisório (ClassificacaoDeGrupos responde com o que tem), e um jogo criado a partir
        // dele seria desfeito no próximo placar — por isso ele fica de fora da conta, e a vaga
        // dele volta nula.
        var idsDeGrupoFechado = categoria.GruposTorneio
            .Where(g => GrupoFechado(g, partidasDeGrupo))
            .SelectMany(g => g.Duplas)
            .Select(d => d.Id)
            .ToHashSet();

        var prontos = ClassificacaoDeGrupos.Calcular(
            duplasDosGrupos.Where(d => idsDeGrupoFechado.Contains(d.Id)).ToList(),
            partidasDeGrupo.Where(p => p.Status == "Finalizada").ToList(),
            pontosDoDesempate, classificamPorGrupo);

        var novos = new List<Partida>();
        for (int i = 0; i < desenho.Confrontos.Count; i++)
        {
            if (ocupados.Contains(i + 1)) continue;
            var confronto = desenho.Confrontos[i];
            if (CruzamentoDoMataMata.IdDaVaga(confronto.Lado1, prontos) is not int lado1
                || CruzamentoDoMataMata.IdDaVaga(confronto.Lado2, prontos) is not int lado2) continue;

            novos.Add(new Partida
            {
                TorneioId = torneioId,
                CategoriaId = categoria.Id,
                Dupla1Id = lado1,
                Dupla2Id = lado2,
                Status = "Agendada",   // Nasce agendada para ir para a Mesa de Controle!
                // ⚠️ O NÚMERO DO JOGO NA FASE VAI GRAVADO (11/11/2026). As quartas daqui nascem aos
                // poucos — cada uma quando os dois grupos dela fecham — e, sem o número, o robô
                // numerava pela posição NO LOTE: a "Quartas 3" nascida sozinha virava "1" e pegava o
                // horário prometido da Quartas 1. 🗣️ Felipe: *"quando foi passando de fase, ele foi
                // mudando os horários do mata-mata"*. É a mesma régua do AvancarFaseAsync.
                // (HorarioDoChaveamentoNaoMudaAteOFimTests)
                NumeroNaFase = i + 1,
                Fase = nomeFase,
                Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper()   // NOT NULL no banco
            });
        }

        if (novos.Count == 0) return;

        await AgendarNaGradeAsync(novos, torneioId);

        _context.Partidas.AddRange(novos);
        await _context.SaveChangesAsync();
    }

    // O grupo acabou? Grupo SEM jogo nenhum (uma dupla só) conta como fechado — senão a vaga
    // dele nunca resolveria e o mata-mata da categoria não sairia jamais.
    private static bool GrupoFechado(padelizou.Models.GrupoTorneio grupo, IReadOnlyList<Partida> partidasDeGrupo)
    {
        var doGrupo = grupo.Duplas.Select(d => d.Id).ToHashSet();

        return partidasDeGrupo
            .Where(p => doGrupo.Contains(p.Dupla1Id) || doGrupo.Contains(p.Dupla2Id))
            .All(p => p.Status == "Finalizada");
    }

    // ===================================================================================
    // ROBÔ 2: PROGRESSÃO — Primeira Rodada → Oitavas → Quartas → Semifinal → Final
    // ===================================================================================
    public async Task AvancarFaseAsync(int categoriaId, int? torneioId, string faseConcluida)
    {
        // Fase que não encadeia (grupos, Americano, Final) para aqui.
        if (ChaveamentoMataMata.ProximaFase(faseConcluida) == null) return;

        // A abertura pode estar pela metade: se a chamada do último grupo se perdeu (o processo caiu entre
        // o placar e o robô), quem ficou sem jogo contaria como folga na conta logo abaixo, e a rodada
        // seguinte nasceria com gente demais (25/12/2026). Com ela inteira, a chamada não faz nada.
        await MontarMataMataDosGruposAsync(categoriaId, torneioId);

        // As vagas da rodada seguinte, na ordem do quadro: vencedores desta fase (null onde o
        // jogo ainda não acabou) e, na primeira rodada, quem passou direto. Ver
        // Services/AvancoDaChave. Vazio = não há o que avançar.
        var vagas = await AvancoDaChave.VagasDaProximaFaseAsync(_context, categoriaId, faseConcluida,
            _estatisticas.ObterPontosPorJogadorAsync);
        if (vagas.Count < 2) return;

        // Com bye o quadro encolhe mais devagar: a primeira rodada de uma chave de 24 entrega
        // 16 (8 vencedores + 8 byes), que são Oitavas — e não as Quartas que o encadeamento
        // por NOME sugeriria. Quem manda é quanta gente sobrou.
        var proximaFase = ChaveamentoMataMata.NomeFase(vagas.Count);

        // ── O AVANÇO PARCIAL (11/09/2026) ────────────────────────────────────────────────
        // 🗣️ Felipe: *"terminou a primeira quarta de final, esse que já classificou, já vai a
        // dupla para a semi, mesmo que as outras quartas não tenham finalizado"*.
        //
        // A rodada não nasce mais inteira: nasce jogo a jogo, à medida que as DUAS vagas de
        // cada confronto ganham dono (`ParearVencedores` cruza a vaga i com a n-1-i, então a
        // Semifinal 1 é "vencedor da Quartas 1 × última vaga" — e a última vaga costuma ser um
        // bye, que já tem dono desde o sorteio).
        //
        // ⚠️ O LAÇO PULA O QUE AINDA NÃO DÁ PRA MONTAR, EM VEZ DE PARAR (13/09/2026).
        //
        // 🗣️ Felipe, com o print da Semifinal 2 da 4ª Masculina definida e sem palpite: *"O jogo
        // ja está definido e nao esta aparecendo de novo"*. No ER, as Quartas 2 e 3 tinham
        // acabado — o que define a Semifinal 2 inteira —, mas a Semifinal 1 esperava o jogo 8,
        // que estava AO VIVO em 0 x 0. O `break` no i=0 impedia a 2 de nascer, e sem Partida
        // não há palpite, não há iniciar, não há nada.
        //
        // O `break` não era descuido: enquanto o NÚMERO do jogo na fase fosse deduzido da ordem
        // de criação, a Semifinal 2 nascida primeiro VIRARIA "Semifinal 1", e os sete pontos que
        // leem esse número passariam a apontar pro jogo errado. Agora o número é GRAVADO
        // (`Partida.NumeroNaFase`), então a ordem de criação deixou de significar alguma coisa.
        //
        // ⚠️ QUEM IMPEDE A FASE DE NASCER DUAS VEZES É O ÍNDICE ÚNICO
        // (CategoriaId, Fase, NumeroNaFase) — ver DbPadelContext. O contador de antes era lido
        // ANTES do INSERT, que é justamente a forma que dois encerramentos simultâneos
        // atravessam. Este `ocupados` evita o trabalho no caso comum; o banco é quem garante.
        var jaNaFase = await _context.Partidas
            .Where(p => p.CategoriaId == categoriaId && p.Fase == proximaFase)
            .ToListAsync();
        var ocupados = ReservasDeHorario.NumeroNaFase(jaNaFase).Values.ToHashSet();

        var novos = new List<Partida>();
        for (int i = 0; i < vagas.Count / 2; i++)
        {
            int numeroNaFase = i + 1;
            if (ocupados.Contains(numeroNaFase)) continue;
            if (vagas[i] is not int lado1 || vagas[vagas.Count - 1 - i] is not int lado2) continue;

            novos.Add(new Partida
            {
                TorneioId = torneioId,
                CategoriaId = categoriaId,
                Fase = proximaFase,
                Status = "Agendada",
                Dupla1Id = lado1,
                Dupla2Id = lado2,
                NumeroNaFase = numeroNaFase,
                // Codigo é obrigatório no banco (NOT NULL) — sem ele o INSERT do robô falha.
                Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper()
            });
        }

        if (novos.Count == 0) return;

        await AgendarNaGradeAsync(novos, torneioId);

        _context.Partidas.AddRange(novos);
        await _context.SaveChangesAsync();
    }

    // ===================================================================================
    // ROBÔ 3: TORNEIO AMERICANO → o desfecho, quando todas as rodadas acabam
    // ===================================================================================
    //
    // ⚠️ Este robô morava SÓ no PartidasController, o que quer dizer que um Americano
    // encerrado pela Mesa de Controle — a tela do dia de torneio — terminava as rodadas e
    // ficava parado, esperando uma final que ninguém ia criar.
    //
    // ⚠️ ATÉ 06/08/2026 ELE MONTAVA UMA FINAL SEMPRE, cruzando os 4 primeiros (1º+4º × 2º+3º),
    // mesmo sem empate nenhum e mesmo com a opção de desempate desligada. Isso dava ao torneio
    // DOIS campeões diferentes: a tela de Classificação (que soma só as rodadas) coroava o
    // líder em games, e a conquista do perfil coroava quem vencesse a tal Final. No ensaio de
    // 8 jogadores, a líder com 56 games ficou sem título e o 2º colocado levou.
    //
    // A regra agora é a do formato: vence quem fez mais games, e só há partida extra se DOIS
    // OU MAIS empatarem na liderança (ver Services/FimDoAmericano).
    private async Task CoroarTodosContraTodosAsync(Categoria categoria, int? torneioId, List<Partida> partidasDeGrupo)
    {
        if (partidasDeGrupo.Count == 0 || partidasDeGrupo.Any(p => p.Status != "Finalizada")) return;

        var duplas = categoria.GruposTorneio.SelectMany(g => g.Duplas).DistinctBy(d => d.Id).ToList();
        if (duplas.Count == 0) return;

        var pontos = await ClassificacaoDeGrupos.PontosSePrecisarAsync(
            new List<IReadOnlyList<Dupla>> { duplas }, partidasDeGrupo, _estatisticas.ObterPontosPorJogadorAsync);
        var campeao = ClassificacaoDeGrupos.Ordenar(duplas, partidasDeGrupo, pontos).First().Dupla;

        // Uma vez só: reprocessar a categoria (jogo reaberto e fechado de novo) troca o carimbo.
        foreach (var d in duplas.Where(d => d.UltimaFase == CampeoesDoTorneio.FaseDeCampeao && d.Id != campeao.Id))
            d.UltimaFase = "Grupos";   // não nulo: a coluna não aceita (ver PartidasController.DesfazerOResultadoAsync)
        campeao.UltimaFase = CampeoesDoTorneio.FaseDeCampeao;
        await _context.SaveChangesAsync();

        // atalho: sem a campanha do Padelímetro (bônus de campeão) que a final do mata-mata aplica
        // em EncerramentoDaPartida — a categoria de regra própria nasce fora do ranking (decisão do
        // Felipe, 01/12/2026). Saída se um dia contar: chamar AplicarCampanhaAsync dali, depois deste.
        // A mesma régua da final do mata-mata: o torneio só fecha quando não sobra jogo em nenhuma.
        if (torneioId is int id
            && !await _context.Partidas.AnyAsync(p => p.TorneioId == id && p.Status != "Finalizada")
            && await _context.Torneios.FindAsync(id) is { } torneio)
        {
            torneio.Status = "Finalizado";
            await _context.SaveChangesAsync();
        }
    }

    public async Task MontarFinalDoAmericanoAsync(int categoriaId, int? torneioId)
    {
        if (torneioId == null) return;

        bool temRodadaPendente = await _context.Partidas.AnyAsync(p =>
            p.CategoriaId == categoriaId && p.Fase.StartsWith("Americano") && p.Status != "Finalizada");
        if (temRodadaPendente) return;

        // Desfecho já resolvido? Vale tanto a Final antiga (torneios criados antes desta
        // correção, que podem tê-la agendada) quanto o desempate novo.
        bool jaTemDesfecho = await _context.Partidas.AnyAsync(p =>
            p.CategoriaId == categoriaId
            && (p.Fase == "Final" || p.Fase == TabelaDoAmericano.FaseDesempate));
        if (jaTemDesfecho) return;

        // Campeão já carimbado: salvar de novo um jogo encerrado não carimba outro. Quando a soma muda,
        // quem tira o carimbo antes de chegar aqui é TirarOTituloDaTabelaAsync (correção e reabrir).
        bool jaTemCampeao = await _context.Duplas.AnyAsync(d =>
            d.CategoriaId == categoriaId && d.UltimaFase == "Campeao");
        if (jaTemCampeao) return;

        var partidas = await JogosDoAmericanoAsync(categoriaId);

        if (partidas.Count == 0) return;

        var torneio = await _context.Torneios.FindAsync(torneioId.Value);
        var categoria = await _context.Categorias.FindAsync(categoriaId);

        // AMERICANO DE DUPLAS: a dupla é fixa, então quem se coroa (ou desempata) é a DUPLA.
        // O caminho individual abaixo não serve — a classificação dele é por pessoa, e o
        // carimbo dele é numa linha solo.
        if (torneio?.Formato == "AmericanoDuplas")
        {
            await FecharAmericanoDeDuplasAsync(categoriaId, torneio, partidas);
            return;
        }

        // Torneio dividido em grupos e o GRUPO FINAL ainda não existe? Então acabou foi a fase
        // de grupos: monta o grupo final com os primeiros de cada, e o título se decide lá.
        //
        // A ordem importa: enquanto o grupo final não terminar, ninguém é coroado.
        bool dividido = (categoria?.GruposAmericano ?? 1) > 1;
        bool grupoFinalExiste = partidas.Any(p => FaseDoAmericano.EhDoGrupoFinal(p.Fase));

        if (dividido && !grupoFinalExiste)
        {
            await MontarGrupoFinalDoAmericanoAsync(categoria!, torneioId.Value, partidas);
            return;
        }

        // Quem decide o título: o grupo final quando existe, senão as rodadas do grupo único.
        var queDecidem = grupoFinalExiste
            ? partidas.Where(p => FaseDoAmericano.EhDoGrupoFinal(p.Fase))
            : partidas.Where(p => FaseDoAmericano.EhDaFaseDeGrupos(p.Fase));

        var classificacao = TabelaDoAmericano.Montar(queDecidem.Where(p => p.Status == "Finalizada"));
        var decisao = FimDoAmericano.Decidir(classificacao, torneio?.DesempateAmericano ?? false);

        if (decisao.Tipo == FimDoAmericano.Desfecho.CampeaoDireto && decisao.Campeao != null)
        {
            await CoroarNoAmericanoAsync(categoriaId, decisao.Campeao.Id, torneio);
            return;
        }

        // Empate que uma partida não resolve (3+), ou torneio que não previu desempate: o
        // sistema NÃO inventa critério nem inventa campeão. As rodadas acabaram, então o
        // torneio encerra — o título fica com o organizador.
        if (decisao.Tipo == FimDoAmericano.Desfecho.OrganizadorDecide)
        {
            if (torneio != null) torneio.Status = "Finalizado";
            await _context.SaveChangesAsync();
            return;
        }

        // Sobrou o empate de DOIS num torneio que previu desempate. Quem monta a partida é o
        // organizador, na tela dele (TorneiosController.DesempateAmericano): ele precisa
        // escolher o parceiro de cada empatado, e isso o robô não tem como adivinhar.
        return;
    }

    // Fase de grupos encerrada num Americano dividido: os primeiros de CADA grupo formam o
    // grupo final, que é outro Americano — e é lá que o título se decide.
    //
    // ⚠️ Quantos passam saiu de `Categoria.PassamPorGrupo`, gravado no sorteio, e NÃO é
    // recalculado aqui. Recalcular abriria a porta pro número mudar entre o que foi anunciado
    // ao organizador e o que acontece — e ele já contou pros jogadores quantos passam.
    //
    // ⚠️ A classificação de cada grupo é montada com as partidas DAQUELE grupo. Somar o
    // torneio inteiro misturaria gente que nunca se enfrentou.
    private async Task MontarGrupoFinalDoAmericanoAsync(
        Categoria categoria, int torneioId, List<Partida> partidas)
    {
        int passam = categoria.PassamPorGrupo;
        if (passam < 1) return;   // divisão sem classificação não monta grupo final

        var grupos = partidas
            .Where(p => FaseDoAmericano.EhDaFaseDeGrupos(p.Fase))
            .Select(p => FaseDoAmericano.GrupoDe(p.Fase))
            .Where(g => g != null)
            .Distinct()
            .OrderBy(g => g, StringComparer.Ordinal)
            .ToList();

        var classificados = new List<int>();
        foreach (var grupo in grupos)
        {
            var doGrupo = partidas.Where(p => FaseDoAmericano.EhDoGrupo(p.Fase, grupo)
                                              && p.Status == "Finalizada");
            var tabela = TabelaDoAmericano.Montar(doGrupo);

            // Empate na fronteira do corte fica com o critério estável da tabela (games e,
            // em seguida, o Id). Um sorteio ESTÁVEL vale mais que um que muda entre duas telas
            // — é a mesma lição do chaveamento por grupos.
            classificados.AddRange(tabela.Take(passam).Select(l => l.Jogador.Id));
        }

        // Sem gente suficiente (grupo que não terminou, dado torto), não se monta meia final.
        if (classificados.Count < 4) return;

        var rodadas = RodadasAmericano.Montar(classificados);
        if (rodadas.Count == 0) return;

        var novas = new List<Partida>();
        for (int rodada = 1; rodada <= rodadas.Count; rodada++)
        {
            foreach (var confronto in rodadas[rodada - 1])
            {
                var d1 = new Dupla { CategoriaId = categoria.Id, Jogador1Id = confronto.A1, Jogador2Id = confronto.A2 };
                var d2 = new Dupla { CategoriaId = categoria.Id, Jogador1Id = confronto.B1, Jogador2Id = confronto.B2 };
                _context.Duplas.AddRange(d1, d2);
                await _context.SaveChangesAsync();   // precisa dos Ids antes da Partida

                novas.Add(new Partida
                {
                    TorneioId = torneioId,
                    CategoriaId = categoria.Id,
                    Dupla1Id = d1.Id,
                    Dupla2Id = d2.Id,
                    Fase = FaseDoAmericano.RodadaDoGrupoFinal(rodada),
                    Status = "Agendada",
                    Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper(),
                });
            }
        }

        // Entra na GRADE como qualquer outra fase: horário e quadra saem das mesmas regras do
        // resto do torneio, em vez de um horário inventado.
        await AgendarNaGradeAsync(novas, torneioId);

        _context.Partidas.AddRange(novas);
        await _context.SaveChangesAsync();
    }

    // Fim do AMERICANO DE DUPLAS: vence a dupla que somou mais games. Só há partida extra se
    // DUAS empatarem na liderança num torneio que previu desempate — e aqui o robô cria essa
    // partida sozinho, porque as duas duplas já existem (no individual quem monta é o
    // organizador: cada empatado ainda precisa escolher um parceiro).
    private async Task FecharAmericanoDeDuplasAsync(int categoriaId, Torneio torneio, List<Partida> partidas)
    {
        var classificacao = TabelaDoAmericanoDeDuplas.Montar(partidas.Where(p => p.Status == "Finalizada"));
        if (classificacao.Count == 0) return;

        var empatadas = TabelaDoAmericanoDeDuplas.EmpatadasNaLideranca(classificacao);

        // Líder isolada é o caso normal. O carimbo vai na dupla DE VERDADE — o título é dos
        // dois, igual ao campeão do mata-mata (e diferente do individual, que coroa uma linha
        // sem parceiro).
        if (empatadas.Count < 2)
        {
            classificacao[0].Dupla.UltimaFase = "Campeao";
            torneio.Status = "Finalizado";
            await _context.SaveChangesAsync();
            return;
        }

        // Se o empate PODE virar partida quem diz é a régua que já existia
        // (TabelaDoAmericano.ProblemaParaDesempatar) — `rodadasPendentes: 0` porque este
        // ponto só é alcançado com tudo jogado.
        var problema = TabelaDoAmericano.ProblemaParaDesempatar(
            torneio.DesempateAmericano, rodadasPendentes: 0, quantosEmpatados: empatadas.Count);

        // Empate de 3+ ou desempate não previsto: o sistema não inventa critério nem campeão.
        // As rodadas acabaram, então o torneio encerra — o título fica com o organizador.
        if (problema != null)
        {
            torneio.Status = "Finalizado";
            await _context.SaveChangesAsync();
            return;
        }

        var desempate = new Partida
        {
            TorneioId = torneio.Id,
            CategoriaId = categoriaId,
            Dupla1Id = empatadas[0].Id,
            Dupla2Id = empatadas[1].Id,
            Fase = TabelaDoAmericano.FaseDesempate,
            Status = "Agendada",
            Codigo = Guid.NewGuid().ToString().Substring(0, 6).ToUpper(),
        };

        await AgendarNaGradeAsync(new List<Partida> { desempate }, torneio.Id);
        _context.Partidas.Add(desempate);
        await _context.SaveChangesAsync();
    }

    // No Americano o campeão é UMA PESSOA, não uma dupla — o parceiro muda a cada rodada.
    //
    // O carimbo continua sendo `Dupla.UltimaFase = "Campeao"`, que é o que o perfil e as
    // estatísticas já leem, mas numa linha SEM parceiro: carimbar uma das duplas de rodada
    // daria o título também a quem calhou de jogar junto naquele jogo. `EstatisticasService`
    // percorre `{ Jogador1, Jogador2 }` pulando nulo, então uma linha solo coroa exatamente
    // uma pessoa. A tela de Inscritos do Americano lê `InscricaoAmericana` e não Duplas, então
    // esta linha não aparece como inscrição fantasma.
    // Público porque o ORGANIZADOR também coroa: quando o empate no título é de 3 ou mais,
    // uma partida não resolve e ele decide na tela (TorneiosController.CoroarCampeaoAmericano).
    // Duplicar o carimbo lá seria a segunda cópia da regra que decide campeão — e este projeto
    // já tem a cicatriz de ter feito isso com "quem venceu".
    public async Task CoroarNoAmericanoAsync(int categoriaId, int jogadorId, Torneio? torneio)
    {
        _context.Duplas.Add(new Dupla
        {
            CategoriaId = categoriaId,
            Jogador1Id = jogadorId,
            Jogador2Id = null,
            UltimaFase = "Campeao",
        });

        if (torneio != null) torneio.Status = "Finalizado";
        await _context.SaveChangesAsync();
    }

    // ===================================================================================
    // A GRADE
    // ===================================================================================

    // TODO jogo do torneio nasce com horário previsto — inclusive os do mata-mata, que só
    // existem depois que a fase de grupos acaba. Sem isso o jogador via "a definir" na fase
    // que mais importa, e a Mesa de Controle não tinha ordem nenhuma pra seguir.
    //
    // A rodada nova abre uma rodada depois do fim da fase que a alimenta — a da PRÓPRIA
    // categoria — e ocupa as quadras que estiverem livres dali em diante.
    //
    // ⚠️ Antes o âncora era o último jogo marcado do TORNEIO INTEIRO, e isso enfileirava as
    // categorias uma atrás da outra: com 5 quadras e 5 categorias, cada semifinal esperava a
    // semifinal alheia acabar e quatro quadras ficavam paradas. Era o preço de o encaixe não
    // saber o que já estava marcado — agora ele sabe (`jaMarcados`), então dá pra emendar em
    // paralelo sem chamar ninguém pra duas quadras ao mesmo tempo.
    public async Task AgendarNaGradeAsync(List<Partida> jogos, int? torneioId)
    {
        if (jogos.Count == 0 || torneioId == null) return;

        var torneio = await _context.Torneios.FindAsync(torneioId.Value);

        // Torneio apagado enquanto os jogos rodavam: sem ele não há expediente nem tempo de
        // partida pra montar horário, e insistir estoura DENTRO do salvamento do placar — a
        // Mesa de Controle daria erro no meio do torneio por causa de outro torneio.
        if (torneio == null) return;

        // ⚠️ O "POR ORDEM DE LIBERAÇÃO" PASSA POR AQUI TAMBÉM (10/09/2026). Até hoje o robô saía
        // antes, e a rodada nova nascia SEM hora — enquanto o sorteio e o Refazer grade, desde
        // 09/09 (Services/OrdemDeLiberacao), dão hora a todo jogo e apagam só a QUADRA. Ficava a
        // fase de grupos com hora e a semifinal "por ordem" na mesma lista, e a prévia prometendo
        // uma hora que o jogo real nunca ganhava — foi no torneio do Er, que é por ordem, que a
        // troca de horário da eliminatória prevista não tinha como funcionar. Agora ele faz o
        // mesmo que os outros dois: calcula, carimba o clube e apaga a quadra no fim.

        var jaMarcados = await _context.Partidas
            .Where(p => p.TorneioId == torneioId && p.HorarioPrevisto != null)
            .ToListAsync();

        // ⚠️ O ROBÔ NÃO ENXERGA FASE QUE AINDA NÃO NASCEU — e é daí que vinha o defeito que o
        // Felipe reportou em 09/09/2026 (*"como que aqui tem jogo de chave e nas outras categorias
        // tem final?"*).
        //
        // 🕳️ MEDIDO num torneio de 16/8/4 duplas, 3 quadras: a categoria de 4 fecha os grupos às
        // 11h e a Semifinal dela nasce na hora, marcada pras 12h30. As Quartas da categoria de 8
        // só nascem às 11h30, quando os grupos DELA fecham — e caem em cima, às 12h30/13h. Nenhuma
        // barreira calculada sobre "o que já está marcado" resolve isso: no instante em que a
        // semifinal foi marcada, as quartas não existiam pra serem consultadas.
        //
        // ✅ Por isso a rodada nova NÃO é encaixada sozinha: ela entra junto com tudo que ainda
        // está "Agendada" e ficou FORA DE ORDEM por causa dela (Services/LevasDaGrade.ForaDeOrdem),
        // e o conjunto todo passa pela mesma régua de postos do sorteio. Nada de estimar quanto
        // tempo a outra categoria vai levar, e nada de travar o torneio esperando uma categoria que
        // desistiu: quem chega depois reordena o que está por vir.
        //
        // ⚠️ SÓ MEXE EM "Agendada", E SÓ EM POSTO MAIOR. Jogo FINALIZADO ou EM QUADRA não se
        // remarca — é a mesma linha que o "Refazer grade" não cruza —, e um jogo de posto menor ou
        // igual nunca está fora de ordem por causa de uma rodada que acabou de entrar.
        // ⚠️ POR ID: é a ordem da fila em que o sorteio gravou (ver RecalcularAGradeAsync, 10/09/2026).
        var todos = await _context.Partidas.Where(p => p.TorneioId == torneioId).OrderBy(p => p.Id).ToListAsync();
        // ⚠️ NA ORDEM EM QUE JÁ ESTAVAM NA GRADE, e não por Id (14/11/2026). 🗣️ Felipe, no THE LAST
        // DANCE: *"Voltou para 10:40 do igor ao terminar um jogo"* — ele tinha posto a Semifinal 2
        // da 5ª antes da 1, e o reencaixe (que segue esta ordem dentro de cada fase e categoria)
        // desfazia a troca toda vez que outra categoria avançava. O fora de ordem só anda pra
        // frente; a ordem entre eles é a que o organizador deixou (ReencaixeMantemAOrdemDaTrocaTests).
        var forasDeOrdem = LevasDaGrade.ForaDeOrdem(todos, OrdemDasFases.Posto(jogos[0].Fase))
            .OrderBy(p => p.HorarioPrevisto)
            .ThenBy(p => p.Id)
            .ToList();

        // ⚠️ NO "POR ORDEM", QUADRA ESCRITA É O BALCÃO CHAMANDO (10/09/2026, revisão adversarial do
        // ensaio do Er): nesse modo o jogo nasce sem quadra, e o "Agendada" que JÁ TEM quadra foi
        // chamado pelo balcão — as duplas estão caminhando pra ela. Reencaixá-lo zerava hora e
        // quadra e o empurrava pra depois, no minuto em que outra categoria fechava uma fase (a
        // Final chamada pra Arena 3 sumia da quadra quando a Semifinal da 3ª nascia). Fica onde
        // está, como o jogo em quadra: quem manda a partir da chamada é o balcão.
        if (torneio != null && OrdemDeLiberacao.Vale(torneio))
            forasDeOrdem = forasDeOrdem.Where(p => string.IsNullOrWhiteSpace(p.NomeQuadra)).ToList();

        // ── A RESERVA DO ORGANIZADOR (10/09/2026, Models/ReservaDeHorario) ─────────────────
        // 🗣️ *"permita também trocar de horário as eliminatórias, não apenas as de chave"*. A troca
        // feita numa eliminatória que ainda não existia mora numa reserva, e é AQUI que ela vira
        // jogo de verdade: a rodada nasce no horário e na quadra reservados, e não onde o encaixe a
        // poria. Vale também pro fora de ordem que está sendo reencaixado — sem isso a Final
        // reservada da A perdia a reserva no minuto em que a Semifinal da B nascesse, calada.
        //
        // ⚠️ A régua de validade é a MESMA da prévia (ReservasDeHorario.Vale): reserva que caiu
        // antes de a fase anterior desta categoria acabar não vale, e o jogo volta pra grade. Lida
        // ANTES de zerar os fora de ordem: é a hora que eles TÊM que diz quando a fase anterior
        // acabou.
        var reservas = await ReservasDeHorario.DoTorneio(_context, torneioId.Value).ToListAsync();
        var candidatos = jogos.Concat(forasDeOrdem).ToList();

        // O número do jogo dentro da fase: por Id nos que já existem, e o GRAVADO na rodada que
        // está nascendo.
        //
        // ⚠️ ERA `jogos.IndexOf(p) + 1` ATÉ 13/09/2026, e isso virou defeito no dia em que o jogo
        // passou a poder nascer fora de ordem (Partida.NumeroNaFase). A Semifinal 2 nascendo
        // sozinha é o ÚNICO item da lista, então a posição diria "1" — e ela pegaria a reserva e a
        // promessa da Semifinal 1, que ainda nem existe. O número gravado é a verdade; a posição
        // na lista só serve de saída pra quem não tem (o jogo criado por caminho antigo).
        var numeroPorId = ReservasDeHorario.NumeroNaFase(todos);
        int NumeroDe(Partida p) =>
            p.NumeroNaFase ?? (p.Id == 0 ? jogos.IndexOf(p) + 1 : numeroPorId.GetValueOrDefault(p.Id));
        DateTime? AbreARodadaDe(int posto, int categoriaId) =>
            LevasDaGrade.PisoDaCategoria(torneio, jaMarcados, posto, categoriaId);

        // A agenda das pessoas vai pro encaixe (abaixo), pros jogos SEM reserva.
        //
        // ⚠️ A RESERVA NÃO OLHA MAIS A AGENDA DAS PESSOAS (22/11/2026, Wallau). Olhava desde 10/09: com
        // alguém em outro jogo no horário reservado, a reserva morria e o jogo ia pra primeira quadra
        // livre do torneio. 🗣️ Rafael: *"do nada, um jogo que era às 22:20 mudou pra amanhã 13h"* —
        // a Quartas 3 da 4ª (com o Matheus Gerlach, que também estava na Quartas 1 da 3ª às 22:20)
        // caiu DEPOIS da própria semifinal. Decisão do Felipe: **manter o horário prometido e
        // avisar o organizador** — o aviso é a lista de "mesma pessoa em dois jogos" da aba Jogos
        // (TorneiosController.CarregarViewBagJogosAsync). Ver ReservaDeHorarioTests.
        var ocupantesPorDupla = await OcupantesPorDuplaAsync(torneioId.Value);

        // ⚠️ O RELÓGIO DO TORNEIO ENTRA AQUI, e é o que faltava (13/09/2026): este é o ponto em
        // que a reserva vira HORÁRIO DE JOGO DE VERDADE, e uma reserva de um horário que o
        // torneio já deixou pra trás não pode ressuscitar. A prévia continua sem relógio — ela
        // projeta um torneio que ainda vai acontecer inteiro.
        var (reservados, mortas) = ReservasDeHorario.Aplicar(candidatos, NumeroDe, reservas,
            p => AbreARodadaDe(OrdemDasFases.Posto(p.Fase), p.CategoriaId),
            relogioDoTorneio: ReservasDeHorario.RelogioDoTorneio(todos));

        // A reserva de um jogo que já saiu dela (trocado depois de nascer) morre aqui — quem chama
        // grava junto com a rodada nova. Ver ReservasDeHorario.Aplicar.
        _context.ReservasDeHorario.RemoveRange(mortas);
        reservas = reservas.Except(mortas).ToList();

        // A rodada nova ainda não tem horário; os fora de ordem perdem o que tinham pra disputar as
        // vagas de novo, na ordem certa. Os reservados ficam com a hora da reserva.
        foreach (var jogo in forasDeOrdem.Except(reservados))
        {
            jogo.HorarioPrevisto = null;
            jogo.NomeQuadra = null;
        }

        var paraEncaixar = candidatos.Except(reservados).ToList();

        // Os que ficam de fora da conta e não podem ser atropelados: tudo que CONTINUA com hora.
        // Lido DEPOIS de zerar os fora de ordem de propósito — o EF devolve as mesmas instâncias
        // nas duas consultas, então um jogo recém-zerado já sai daqui sozinho. Fosse lido antes,
        // ele entraria como intocado E como candidato, e o encaixe reservaria a vaga dele contra
        // ele mesmo.
        //
        // Entram também os reservados da rodada nova (ainda não estão no banco) e os slots das
        // reservas de jogos que AINDA VÃO NASCER — senão o encaixe de hoje ocuparia a quadra que
        // a reserva de amanhã prometeu (ver ReservasDeHorario.AindaPorNascer).
        var jogosQueExistem = todos.Concat(jogos)
            .Where(p => ChaveamentoMataMata.EhFaseDeMataMata(p.Fase))
            .Select(p => (p.CategoriaId, p.Fase, NumeroDe(p))).ToHashSet();
        var intocados = jaMarcados.Where(p => p.HorarioPrevisto != null)
            .Union(reservados)
            .Concat(ReservasDeHorario.AindaPorNascer(reservas, jogosQueExistem,
                (categoriaId, fase) => AbreARodadaDe(OrdemDasFases.Posto(fase), categoriaId)))
            .ToList();

        // As restrições de horário do torneio. Mesmo motivo de buscar direto no banco em cada uma:
        // `torneio` aqui vem de um FindAsync, sem Categorias/Duplas incluídas.
        var concentracao = await ConcentracaoAsync(torneio);
        var sedes = await SedesAsync(torneioId.Value);
        var janelasProibidas = await JanelasProibidasPorDuplaAsync(torneio);
        var noiteDeSabado = await NoiteDeSabadoPorCategoriaAsync(torneio);

        // ⚠️ A ABERTURA É A DA GRADE, e não o fim da fase anterior: quem decide a hora de cada
        // posto agora é a régua, e dar a ela um piso adiantado esconderia a barreira que ela
        // acabou de calcular. O piso contra "marcar no passado" continua dentro dela.
        LevasDaGrade.Encaixar(torneio, paraEncaixar, torneio.AberturaDaGrade, intocados,
            new LevasDaGrade.Restricoes(
                ocupantesPorDupla,
                await QuadrasEmUsoAsync(torneioId.Value),
                await QuadrasPreferidasAsync(torneioId.Value),
                janelasProibidas,
                concentracao,
                noiteDeSabado,
                sedes));

        // A rodada nova também sai com o clube gravado (Partida.ClubeId) — ver OrdemDeLiberacao.
        // `candidatos`, e não `paraEncaixar`: o jogo reservado também precisa de clube. E no "por
        // ordem" a quadra vai embora DEPOIS do carimbo — quem decide onde é a Mesa, conforme vaga.
        OrdemDeLiberacao.CarimbarOClube(torneio, candidatos, sedes);
        OrdemDeLiberacao.ApagarAsQuadras(torneio, candidatos);
    }


    // ── A PROJEÇÃO DAS PRÓXIMAS FASES ────────────────────────────────────────────────────────
    //
    // ⚠️ MORA AQUI, E NÃO NO CONTROLLER, DESDE 13/09/2026 — e a mudança é o que torna a promessa
    // possível. Enquanto ela era privada da tela, o ROBÔ não tinha como saber onde a prévia tinha
    // prometido cada jogo: ele reencaixava por conta própria ao criar a rodada, e o horário que o
    // jogador leu na página virava outro no instante em que o jogo passava a existir.
    //
    // 🗣️ Felipe, 13/09: *"o chaveamento fixo, os horarios fixos"* · *"o pessoal se programa para
    // jogar por esses horarios"*.
    //
    // O controller continua chamando por delegação, do mesmo jeito que já faz com
    // `QuadrasEmUsoAsync` e `SedesAsync` — o robô é quem tem contexto, estatísticas e os dois.

        // O que a projeção devolve: os jogos previstos e os pontos do desempate por categoria.
        // Os pontos existem porque a prévia da chave é desenhada no Razor e o
        // `ClassificadosJaConhecidos.De` de lá precisa dos MESMOS que o robô usou.
        public sealed record Projecao(
            List<ProximasFasesDaChave.JogoQueVem> Jogos,
            Dictionary<int, IReadOnlyDictionary<int, int>> PontosDoDesempate)
        {
            public static Projecao Vazia => new(new(), new());
        }

        // O NOME DE QUEM VENCEU um jogo já encerrado, pela mesma régua do avanço (`VencedorId`, nunca
        // pelo placar). Nulo enquanto o jogo não acabou — a vaga segue "Vencedor <fase> <n>".
        private static string? NomeDoVencedor(Partida p) =>
            p.Status == "Finalizada" && p.VencedorId is int vencedor
                ? (vencedor == p.Dupla1Id ? p.Dupla1?.NomeDeExibicao : p.Dupla2?.NomeDeExibicao)
                : null;

        // Os vencedores dos jogos de mata-mata JÁ CRIADOS de uma categoria, por (fase, número).
        private static Dictionary<(string Fase, int Numero), string> VencedoresDaCategoria(
            IReadOnlyList<Partida> partidas, int categoriaId)
        {
            var doMataMata = partidas
                .Where(p => p.CategoriaId == categoriaId && !FasesTorneio.EhFaseDeGrupos(p.Fase))
                .ToList();
            var numero = ReservasDeHorario.NumeroNaFase(doMataMata);
            var vencedores = new Dictionary<(string, int), string>();
            foreach (var p in doMataMata)
                if (NomeDoVencedor(p) is string nome && numero.TryGetValue(p.Id, out var n))
                    vencedores[(p.Fase, n)] = nome;
            return vencedores;
        }

        /// <summary>
        /// Grava a hora (e a quadra) de cada eliminatória que a PRÉVIA está prometendo, pra que o
        /// jogo nasça no horário que o jogador leu — e não no que o encaixe daquele momento achar.
        /// Quem chama grava no banco.
        /// </summary>
        /// <remarks>
        /// ⚠️ REUSA O `ReservaDeHorario`, e isso é o degrau 2 da escada do CLAUDE.md: a tabela já
        /// existe, é chaveada por `(categoria, fase, número)` — a MESMA numeração com que a prévia
        /// cita o jogo — e já tem TRÊS consumidores obedecendo a ela: a prévia, o robô ao criar a
        /// rodada, e o reencaixe quando outra categoria avança. Nada disso precisa de código novo.
        ///
        /// ⚠️ E O 3-EM-2 MORRE DE BRINDE: `ReservasDeHorario.AindaPorNascer` já injeta os slots
        /// reservados no `intocados` do encaixe. Hoje ela não protege quase nada porque quase não
        /// existem reservas; com o sorteio gravado, o robô passa a enxergar o que foi prometido às
        /// OUTRAS categorias e para de marcar em cima — que é exatamente o que pôs três jogos num
        /// horário de duas quadras no ER.
        ///
        /// ⚠️ NÃO SOBRESCREVE O QUE JÁ EXISTE: a PK composta faz re-gravar ser UPDATE, mas uma
        /// reserva já gravada é escolha de alguém (o organizador mexeu na mão, ou uma aprovação
        /// anterior já prometeu). A mão sempre ganha da promessa automática.
        ///
        /// `soDaCategoria`: refazer a chave de UMA categoria só promete os jogos dela
        /// (Services/ChaveDaCategoria).
        /// </remarks>
        public async Task GravarAGradePrevistaAsync(int torneioId, int? soDaCategoria = null)
        {
            var jogos = await _context.Partidas.Where(p => p.TorneioId == torneioId).ToListAsync();
            var projecao = await ProjetarProximasFasesAsync(torneioId, jogos);

            // ⚠️ O BANCO **E** O QUE JÁ ESTÁ NO TRACKER. Só o banco deixa passar a reserva que
            // foi `Add`-ada e ainda não salva nesta mesma unidade de trabalho — e aí o segundo
            // `Add` estoura com "another instance with the same key value is already being
            // tracked", que é exceção na cara de quem clicou em "aprovar".
            var doBanco = await _context.ReservasDeHorario
                .Where(r => r.Categoria.TorneioId == torneioId)
                .Select(r => new { r.CategoriaId, r.Fase, r.Numero })
                .ToListAsync();

            var gravadas = doBanco.Select(r => (r.CategoriaId, r.Fase, r.Numero))
                .Concat(_context.ReservasDeHorario.Local.Select(r => (r.CategoriaId, r.Fase, r.Numero)))
                .ToHashSet();

            foreach (var jogo in projecao.Jogos)
            {
                if (jogo.CategoriaId is not int categoriaId) continue;
                if (soDaCategoria is int uma && categoriaId != uma) continue;
                if (jogo.Horario is not DateTime quando) continue;
                if (!gravadas.Add((categoriaId, jogo.Fase, jogo.Numero))) continue;

                _context.ReservasDeHorario.Add(new ReservaDeHorario
                {
                    CategoriaId = categoriaId,
                    Fase = jogo.Fase,
                    Numero = jogo.Numero,
                    Horario = quando,
                    NomeQuadra = jogo.Quadra,
                });
            }
        }

        public async Task<Projecao> ProjetarProximasFasesAsync(
            int torneioId, List<Partida> partidas, IReadOnlyList<ReservaDeHorario>? reservas = null)
        {
            var torneio = await _context.Torneios.FindAsync(torneioId);
            if (torneio == null) return Projecao.Vazia;

            // ⚠️ CATEGORIA COM A FASE DE GRUPOS ABERTA CONTINUA SENDO PROJETADA POR COLOCAÇÃO,
            // mesmo já tendo jogo de mata-mata. Desde o avanço parcial dos grupos (11/09/2026,
            // RoboDoChaveamento.MontarAberturaDesenhadaAsync) a abertura nasce jogo a jogo: lida
            // pela outra entrada (`Montar`, que parte dos jogos que existem), meia abertura viraria
            // um quadro de dois — e a tela prometeria uma Final entre os dois primeiros a
            // classificar. Do BANCO, e não da lista recebida: ela pode vir filtrada por time ou
            // categoria, e um jogo de grupo pendente que o filtro tirou faria a categoria parecer
            // fechada.
            var gruposEmAberto = await _context.Partidas
                .Where(p => p.TorneioId == torneioId && p.Status != "Finalizada"
                         && (p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
                .Select(p => p.CategoriaId)
                .Distinct()
                .ToListAsync();

            var deMataMata = partidas
                .Where(p => ChaveamentoMataMata.EhFaseDeMataMata(p.Fase)
                         && !gruposEmAberto.Contains(p.CategoriaId))
                .ToList();
            var cadeias = new List<ProximasFasesDaChave.CadeiaDeFases>();

            // Os jogos de grupo COM as duplas carregadas: é deles que sai o nome de quem já
            // classificou (Services/ClassificadosJaConhecidos). A lista recebida pode vir
            // filtrada por time ou categoria, e meia fase de grupos daria meia classificação.
            var pontosDoDesempatePorCategoria = new Dictionary<int, IReadOnlyDictionary<int, int>>();
            var jogosDeGrupoPorCategoria = (await _context.Partidas
                    .Include(p => p.Dupla1).ThenInclude(d => d.Jogador1)
                    .Include(p => p.Dupla1).ThenInclude(d => d.Jogador2)
                    .Include(p => p.Dupla2).ThenInclude(d => d.Jogador1)
                    .Include(p => p.Dupla2).ThenInclude(d => d.Jogador2)
                    .Where(p => p.TorneioId == torneioId
                             && (p.Fase == "Fase de Grupos" || p.Fase.StartsWith("Grupo ")))
                    .ToListAsync())
                .GroupBy(p => p.CategoriaId)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Quantos jogos da abertura já nasceram em cada categoria que ainda está em grupos:
            // a prévia promete só o que FALTA, sem repetir o que já está na lista de jogos.
            var numeroDaAbertura = ReservasDeHorario.NumeroNaFase(partidas);
            var aberturaJaCriada = partidas
                .Where(p => ChaveamentoMataMata.EhFaseDeMataMata(p.Fase)
                         && gruposEmAberto.Contains(p.CategoriaId))
                .GroupBy(p => p.CategoriaId)
                .ToDictionary(g => g.Key,
                    g => (IReadOnlyCollection<int>)g.Select(p => numeroDaAbertura[p.Id]).ToHashSet());

            // Categoria AINDA NA FASE DE GRUPOS: não há jogo de mata-mata nenhum de onde
            // partir, então a projeção começa nas COLOCAÇÕES ("1º do Grupo A × 2º do Grupo
            // C"). Sem isto, só a chave direta mostrava o caminho até a final — ela já nasce
            // com a primeira rodada criada, e as categorias de grupo apareciam sem mata-mata.
            var comMataMata = deMataMata.Select(p => p.CategoriaId).ToHashSet();
            var aindaEmGrupos = await _context.Categorias
                // Com as duplas de cada grupo: o TAMANHO do grupo é o que diz quem descansa
                // na prévia (ChaveProjetada), como no robô.
                .Include(c => c.GruposTorneio).ThenInclude(g => g.Duplas)
                .Where(c => c.TorneioId == torneioId && !c.ChaveDireta && !comMataMata.Contains(c.Id))
                .ToListAsync();

            // O mata-mata de uma categoria emenda no fim dos grupos DELA, não no fim dos
            // grupos do torneio — é o mesmo lugar de onde o robô o agenda (ver
            // AgendarNaGradeAsync). A categoria que fecha os grupos às 20h55 não tem por que
            // esperar a que só fecha às 21h39: são pessoas diferentes e as quadras estão
            // livres. Enquanto a conta era do torneio inteiro, a previsão empurrava TODAS as
            // chaves pro fim e fazia o torneio parecer uma hora mais longo do que é.
            var fimDosGruposPorCategoria = partidas
                .Where(p => FasesTorneio.EhFaseDeGrupos(p.Fase) && p.HorarioPrevisto != null)
                .GroupBy(p => p.CategoriaId)
                .ToDictionary(g => g.Key, g => g.Max(p => p.HorarioPrevisto!.Value));

            // As categorias DTN que já existem (vazias), por módulo de origem.
            var dtnPorModulo = await _context.Categorias
                .Where(c => c.TorneioId == torneioId && c.PapelDaChave == ChaveDtn.Dtn && c.CategoriaDeOrigemId != null)
                .Select(c => new { Origem = c.CategoriaDeOrigemId!.Value, c.Id })
                .ToDictionaryAsync(x => x.Origem, x => (int?)x.Id);

            // Todos contra todos não tem fase nenhuma depois dos grupos pra projetar.
            foreach (var categoria in aindaEmGrupos.Where(c => c.GruposTorneio.Count > 0 && !c.TodosContraTodos))
            {
                // ⚠️ O ranking do desempate de grupo, e ele vai TAMBÉM pra view: o
                // `ClassificadosJaConhecidos.De` é síncrono e a prévia da chave o chama de
                // dentro do Razor, que não tem como buscar. Ordenar lá sem os pontos poria na
                // vaga um nome diferente do que o robô vai pôr — a tela prometendo um confronto
                // que o sábado não faz. Buscado só se algum grupo empatar até o ranking.
                var pontosParaODesempate = await ClassificacaoDeGrupos.PontosSePrecisarAsync(
                    categoria.GruposTorneio.Select(g => (IReadOnlyList<Dupla>)g.Duplas.ToList()).ToList(),
                    jogosDeGrupoPorCategoria.GetValueOrDefault(categoria.Id) ?? new List<Partida>(),
                    _estatisticas.ObterPontosPorJogadorAsync);
                pontosDoDesempatePorCategoria[categoria.Id] = pontosParaODesempate;

                DateTime? fimDosGrupos =
                    fimDosGruposPorCategoria.TryGetValue(categoria.Id, out var fim)
                        ? fim : null;

                var gruposEmOrdem = categoria.GruposTorneio.OrderBy(g => g.Nome).ToList();
                cadeias.Add(ProximasFasesDaChave.MontarDosGrupos(
                    gruposEmOrdem.Select(g => g.Nome).ToList(),
                    ClassificacaoDeGrupos.VagasPorGrupo(categoria),
                    fimDosGrupos,
                    categoria.Nome,
                    categoria.Id,
                    gruposEmOrdem.Select(g => g.Duplas.Count).ToList(),
                    categoria.CruzamentoDoMataMata,
                    aberturaJaCriada.GetValueOrDefault(categoria.Id),
                    // 🗣️ *"o Grupo B já está definido, então já pode mudar, na semifinal o 1º do
                    // B e o 2º do B"*: fechado o grupo, a colocação vira nome na prévia.
                    ClassificadosJaConhecidos.De(
                        gruposEmOrdem,
                        jogosDeGrupoPorCategoria.GetValueOrDefault(categoria.Id) ?? new List<Partida>(),
                        ClassificacaoDeGrupos.VagasPorGrupo(categoria),
                        pontosParaODesempate),
                    // E quem já venceu um jogo de mata-mata que já existe (11/11/2026): a vaga
                    // "Vencedor Quartas de Final 1" vira o nome dele (VencedorJaApareceNaPreviaTests).
                    VencedoresDaCategoria(partidas, categoria.Id)));

                // Treta: a DTN que esta categoria vai gerar quando os grupos fecharem (TRETA.md).
                // Com o Id da categoria DTN vazia, quando ela já existe: é ele que deixa trocar
                // horário/quadra na prévia (ChaveDtn.GarantirCategoriaAsync).
                if (categoria.DuplasNoDtnPorGrupo > 0 && categoria.PapelDaChave == null)
                    cadeias.Add(ProximasFasesDaChave.DaDtn(
                        gruposEmOrdem.Select(g => g.Nome).ToList(),
                        gruposEmOrdem.Select(g => g.Duplas.Count).ToList(),
                        ClassificacaoDeGrupos.VagasPorGrupo(categoria),
                        categoria.DuplasNoDtnPorGrupo,
                        fimDosGrupos,
                        ChaveDtn.NomeDaDtn(categoria.Nome),
                        dtnPorModulo.GetValueOrDefault(categoria.Id)));
            }

            // Categoria por categoria: cada uma tem a própria chave, e misturá-las cruzaria
            // duplas que nunca vão se enfrentar.
            foreach (var porCategoria in deMataMata.GroupBy(p => p.CategoriaId))
            {
                var byeIds = await AvancoDaChave.ByesDaCategoriaAsync(_context, porCategoria.Key,
                    _estatisticas.ObterPontosPorJogadorAsync);
                var nomePorDupla = porCategoria
                    .SelectMany(p => new[] { p.Dupla1, p.Dupla2 })
                    .DistinctBy(d => d.Id)
                    .ToDictionary(d => d.Id, d => d.NomeDeExibicao);

                // ⚠️ O NOME DO BYE NÃO ESTÁ NAS PARTIDAS — É ISSO QUE O TORNA BYE (12/09/2026).
                //
                // 🗣️ Felipe, com o print de "Meus jogos" no meio do ER: *"aqui tambem nao esta
                // aparecendo"* — a lista mandava o vencedor das Oitavas 2 direto pra uma
                // "Semifinal" contra o vencedor das Oitavas 3. As QUARTAS tinham sumido.
                //
                // 🕳️ O dicionário acima é montado só com quem aparece em partida de mata-mata JÁ
                // EXISTENTE, e quem folgou a primeira rodada não aparece em nenhuma. O
                // `.Where(n => n != null)` que ficava aqui descartava os quatro byes **em
                // silêncio**, e a projeção rodava com metade dos lados. O estrago não é "uma fase
                // a menos no fim": o nome de cada fase sai de QUANTA GENTE SOBROU
                // (ChaveamentoMataMata.NomeFase), então a fase seguinte inteira era rebatizada —
                // a Quartas virava "Semifinal" e levava junto a hora reservada da Quartas.
                //
                // O robô nunca passou por aqui (ele vai por `ByesDaCategoriaAsync` com IDs), por
                // isso a chave de verdade saía certa e só a PREVISÃO mentia — que é justamente o
                // que o jogador lê pra saber a que horas voltar.
                var semNome = byeIds.Where(id => !nomePorDupla.ContainsKey(id)).ToList();
                if (semNome.Count > 0)
                {
                    var duplasDeFora = await _context.Duplas
                        .Include(d => d.Jogador1)
                        .Include(d => d.Jogador2)
                        .Where(d => semNome.Contains(d.Id))
                        .ToListAsync();

                    foreach (var dupla in duplasDeFora)
                        nomePorDupla[dupla.Id] = dupla.NomeDeExibicao;
                }

                // Sem `Where` silencioso: um bye que ainda assim não tenha nome vira um rótulo
                // que DÁ NA VISTA, em vez de sumir e reescrever o quadro inteiro.
                var byes = byeIds
                    .Select(id => nomePorDupla.TryGetValue(id, out var nome) ? nome : $"Dupla {id}")
                    .ToList();

                cadeias.Add(ProximasFasesDaChave.Montar(
                    porCategoria.Select(p => new ProximasFasesDaChave.PartidaDaChave(
                        p.Id, p.Fase, p.Dupla1.NomeDeExibicao, p.Dupla2.NomeDeExibicao,
                        // ⚠️ O "por ordem" TAMBÉM tem hora desde 09/09/2026 (ver
                        // Services/OrdemDeLiberacao) — escondê-la aqui deixaria a projeção das
                        // próximas fases muda justamente pro torneio que mais precisa dela.
                        p.HorarioPrevisto, p.NumeroNaFase, NomeDoVencedor(p))).ToList(),
                    byes!,
                    porCategoria.First().Categoria.Nome,
                    porCategoria.Key,
                    // Na DTN quem segue é o PERDEDOR (Services/ChaveDtn).
                    invertida: porCategoria.First().Categoria.PapelDaChave == ChaveDtn.Dtn));
            }

            // A prévia da chave é desenhada no Razor, e o `ClassificadosJaConhecidos.De` de lá
            // precisa dos MESMOS pontos que o robô usa — ver o comentário no laço acima.
            //
            // ⚠️ DEVOLVIDO, e não escrito num ViewBag: quando esta conta morava no controller ela
            // podia falar com a tela direto. Aqui dentro isso seria o motor da grade conhecendo o
            // Razor — e o robô chama este método sem tela nenhuma no caminho.
            if (cadeias.Count == 0) return Projecao.Vazia;

            // As quadras são do TORNEIO, não da categoria: só dá pra dizer em qual quadra um
            // jogo projetado cai depois de pôr todas as categorias na mesma grade, junto com
            // o que já está marcado de verdade. Sem isso a tela prometia oito jogos no mesmo
            // minuto num torneio de cinco quadras — e nenhum deles com quadra, porque não
            // havia como saber qual.
            var ocupadas = partidas
                .Where(p => p.HorarioPrevisto != null)
                // A FASE vai junto: é ela que diz o posto do jogo real, e é o que faz a prévia
                // esperar a fase de grupos das OUTRAS categorias. Ver ProximasFasesDaChave.Agendar.
                .Select(p => new ProximasFasesDaChave.VagaOcupada(p.HorarioPrevisto!.Value, p.NomeQuadra, p.Fase))
                .ToList();

            // As reservas do organizador — só as de fases que AINDA NÃO NASCERAM: a fase que já
            // virou jogo real entra por `ocupadas`, e a reserva dela já foi consumida pelo robô.
            reservas ??= await ReservasDeHorario.DoTorneio(_context, torneioId).ToListAsync();
            var jogosReais = ReservasDeHorario.JogosQueExistem(partidas);
            var reservadas = reservas
                .Where(r => !ReservasDeHorario.JaNasceu(jogosReais, r))
                .Select(r => new ProximasFasesDaChave.HorarioReservado(r.CategoriaId, r.Fase, r.Numero, r.Horario, r.NomeQuadra))
                .ToList();

            // As SEDES vão junto: janela do local alugado e trava de clube da categoria são as
            // mesmas da grade de verdade — sem elas a prévia prometia o Radar no domingo.
            var projetados = ProximasFasesDaChave.Agendar(
                cadeias,
                new ProximasFasesDaChave.ConfiguracaoDaGrade(
                    torneio.TempoPrevistoPartidaMinutos,
                    torneio.QuantidadeQuadras,
                    await QuadrasEmUsoAsync(torneioId),
                    torneio.HoraFimDoDia,
                    torneio.HoraInicioDiasSeguintes,
                    await SedesAsync(torneioId),
                    HorarioDoDia.Do(torneio),
                    MinutosDaFase: fase => DuracaoDaPartida.Minutos(torneio, fase)),
                ocupadas,
                reservadas);

            // A POSIÇÃO DENTRO DO HORÁRIO QUE O ORGANIZADOR GRAVOU PRA CADA PRÉVIA (10/09/2026).
            // Ela mora na reserva, junto com a hora e a quadra dela — e é lida AQUI, e não dentro
            // do motor da projeção: aquele decide QUANDO o jogo cai; em que posição da linha o
            // organizador quer vê-lo é assunto da tela (Services/OrdemNoHorario).
            var ordemReservada = reservas
                .Where(r => r.OrdemNoHorario != null)
                .ToDictionary(r => (r.CategoriaId, r.Fase, r.Numero), r => r.OrdemNoHorario);

            return new Projecao(
                projetados
                    .Select(j => j.CategoriaId is int categoria
                                 && ordemReservada.TryGetValue((categoria, j.Fase, j.Numero), out var ordem)
                        ? j with { OrdemNoHorario = ordem }
                        : j)
                    .OrderBy(j => j.Horario ?? DateTime.MaxValue)
                    .ToList(),
                pontosDoDesempatePorCategoria);
        }

    // O impedimento de horário pago na inscrição, pronto pra passar pro Encaixar. Ver
    // Services/JanelasDeImpedimento — `torneio` não vem com Categorias/Duplas incluído aqui
    // (só FindAsync), então busca direto em Duplas, mesmo padrão de OcupantesPorDuplaAsync.
    private async Task<Dictionary<int, (DateTime, DateTime)[]>> JanelasProibidasPorDuplaAsync(Torneio torneio) =>
        JanelasDeImpedimento.PorDupla(torneio, await _context.Duplas
            .Where(d => d.Categoria.TorneioId == torneio.Id)
            .ToListAsync());

    // A concentração ("os 2 jogos na sexta") e o "sem eliminatória no sábado à noite", 08/09/2026.
    // Mesmo motivo de buscar direto no banco: `torneio` aqui vem de um FindAsync, sem
    // Categorias/Duplas incluídas — usar as coleções vazias dele devolveria mapa vazio e a
    // restrição sumiria em silêncio justamente no caminho que agenda as fases seguintes.
    private async Task<ConcentracaoDeJogos.Concentracoes> ConcentracaoAsync(Torneio torneio) =>
        ConcentracaoDeJogos.De(torneio, await _context.Duplas
            // A CATEGORIA junto: as faixas preferidas dela (Categoria.HorariosPreferidos) moram lá.
            .Include(d => d.Categoria)
            .Where(d => d.Categoria.TorneioId == torneio.Id)
            .ToListAsync());

    private async Task<Dictionary<int, (DateTime Inicio, DateTime Fim)[]>> NoiteDeSabadoPorCategoriaAsync(Torneio torneio) =>
        EliminatoriaNoSabado.PorCategoria(torneio, await _context.Categorias
            .Where(c => c.TorneioId == torneio.Id)
            .ToListAsync());

    // O torneio em MAIS DE UM CLUBE. A régua e a consulta moram em Services/SedesDoTorneio —
    // aqui é só o atalho pra quem já tem o robô na mão. Quase todo torneio tem uma sede só, e
    // aí o mapa volta vazio e a grade se comporta exatamente como antes desta opção existir.
    public Task<SedesDoTorneio> SedesAsync(int torneioId) =>
        SedesDoTorneio.CarregarAsync(_context, torneioId);

    // Os nomes das quadras do torneio, na ordem — é o que transforma "a definir" em "Quadra C"
    // na tela do jogador. Torneio que não cadastrou quadra devolve lista vazia, e a grade segue
    // sem nomear (ver GradeDeJogos.Encaixar).
    public async Task<List<string>> QuadrasDoTorneioAsync(int torneioId) =>
        await _context.Quadras
            .Where(q => q.TorneioId == torneioId)
            .OrderBy(q => q.Nome)
            .Select(q => q.Nome)
            .ToListAsync();

    // A quadra que cada categoria PREFERE, por nome — CategoriaId → nomes das quadras.
    // Escolha do organizador (Models/QuadraDaCategoria); quem decide o que fazer com ela é
    // Services/PreferenciaDeQuadra. Torneio sem escolha nenhuma devolve mapa vazio, e aí a
    // grade se comporta exatamente como antes desta opção existir.
    //
    // ⚠️ Nome, e não Id, porque é assim que a grade fala (Partida.NomeQuadra é texto). A
    // consequência: quadra RENOMEADA depois do sorteio deixa de casar com o nome que os jogos
    // guardaram, e a preferência dela simplesmente não se aplica àquele horário — o mesmo
    // desencontro que NomesDeQuadra descreve, e pelo mesmo motivo.
    public async Task<Dictionary<int, string[]>> QuadrasPreferidasAsync(int torneioId) =>
        (await _context.QuadrasDaCategoria
            .Where(q => q.Quadra.TorneioId == torneioId)
            .Select(q => new { q.CategoriaId, q.Quadra.Nome })
            .ToListAsync())
        .GroupBy(q => q.CategoriaId)
        .ToDictionary(g => g.Key, g => g.Select(q => q.Nome).ToArray());

    // As quadras que o torneio está DE FATO usando: as que já estão escritas nos jogos
    // marcados, completadas pelo cadastro quando faltam nomes pra encher a grade.
    // A regra e o porquê estão em Services/NomesDeQuadra.
    public async Task<List<string>> QuadrasEmUsoAsync(int torneioId)
    {
        var nosJogos = await _context.Partidas
            .Where(p => p.TorneioId == torneioId && p.NomeQuadra != null && p.NomeQuadra != "")
            .Select(p => p.NomeQuadra!)
            .Distinct()
            .OrderBy(n => n)
            .ToListAsync();

        var quantidade = await _context.Torneios
            .Where(t => t.Id == torneioId)
            .Select(t => t.QuantidadeQuadras)
            .FirstOrDefaultAsync();

        return NomesDeQuadra.Disponiveis(nosJogos, await QuadrasDoTorneioAsync(torneioId), quantidade);
    }

    public async Task<Dictionary<int, int[]>> OcupantesPorDuplaAsync(int torneioId) =>
        OcupantesPorDupla(await _context.Duplas
            .Where(d => d.Categoria.TorneioId == torneioId)
            .ToListAsync());

    // Quem de fato ocupa a quadra quando cada dupla joga: as DUAS pessoas dela.
    //
    // Sem isto a grade compara duplas, e a mesma pessoa inscrita na categoria dela E numa
    // chave direta paralela seria marcada em duas quadras no mesmo horário — duas duplas de
    // Ids diferentes, o mesmo sujeito.
    //
    // Time fica FORA do mapa de propósito (cai no Id da dupla, como sempre foi): lá o
    // Jogador1Id é o organizador em todos os times, e comparar por pessoa faria todo time
    // conflitar com todo time, empurrando a grade inteira pra frente.
    //
    // ⚠️ MEIA DUPLA TAMBÉM OCUPA QUADRA (09/09/2026). Aqui havia `d.Jogador2Id != null`, que
    // não era regra — era só o jeito de poder escrever `Jogador2Id!.Value` embaixo. Quando a
    // inscrição sozinha passou a entrar na chave, esse filtro a apagava do mapa de PESSOAS: o
    // jogador inscrito sozinho numa categoria e com parceiro noutra podia ser marcado em duas
    // quadras no mesmo horário, sem ninguém ver — a tela "Conferir grade" lê este mesmo mapa.
    public static Dictionary<int, int[]> OcupantesPorDupla(IEnumerable<Dupla> duplas) =>
        duplas
            .Where(d => !d.EhTime)
            .ToDictionary(
                d => d.Id,
                d => d.Jogador2Id is int parceiro
                    ? new[] { d.Jogador1Id, parceiro }
                    : new[] { d.Jogador1Id });

    public static Dictionary<int, int[]> OcupantesPorDupla(Torneio torneio) =>
        OcupantesPorDupla(torneio.Categorias.SelectMany(c => c.Duplas));
}
