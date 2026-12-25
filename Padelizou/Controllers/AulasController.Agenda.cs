using Padelizou.Filters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using padelizou.Models;
using Padelizou.Models;
using Padelizou.Services;
using Padelizou.ViewModels;
using System.Security.Claims;

namespace padelizou.Controllers
{
    // A agenda do professor: aula lançada à mão (aluno avulso, sem conta), o calendário
    // (dia/semana/mês, ver Services/PeriodoAgenda) e a troca de status.
    // O [Authorize] da classe fica no arquivo principal (AulasController.cs).
    public partial class AulasController
    {
        [HttpGet]
        [AgendaDoProfessor]
        public async Task<IActionResult> AdicionarManual(DateTime? dataHora = null)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            var locais = await _context.LocaisAula
                .Include(l => l.PrecosDeTurma)
                .Where(l => l.ProfessorId == professorId && l.Ativo)
                .ToListAsync();

            // A tela sugere o preço sozinha quando o professor escolhe o local e o tamanho da
            // aula, e desconta na hora se o nome digitado for de um aluno com preço combinado.
            // Tudo de uma vez, porque o JS precisa reagir a cada tecla — buscar no servidor a
            // cada letra do nome seria pior em toda quadra com sinal ruim.
            ViewBag.PrecosCombinados = await PrecosCombinadosDoProfessorAsync(professorId.Value);

            // Os alunos que pagam a quadra direto pro clube (ficha), pela mesma chave dos
            // acordos: a tela pré-marca "O aluno paga a quadra por fora" ao escolher um deles,
            // e o professor ainda pode desmarcar naquela aula.
            ViewBag.QuadraPorFora = (await _context.CadastrosDeAlunos
                    .Where(f => f.ProfessorId == professorId && f.PagaQuadraPorFora)
                    .ToListAsync())
                .Select(f => PrecoDaAula.Chave(f.AlunoId, f.NomeAvulso))
                .ToList();

            // Os alunos que já fizeram aula com ele, pré-carregados pelo mesmo motivo do
            // parágrafo acima: a lista inteira de um professor cabe folgada numa página, e
            // filtrar no navegador funciona com o sinal que a quadra tiver.
            ViewBag.MeusAlunos = await MeusAlunosAsync(professorId.Value);

            // Veio de um clique na grade da Minha Agenda (ver MinhaAgenda.cshtml): o campo já
            // nasce com o horário daquele espaço vazio, no lugar da sugestão genérica de
            // "próxima hora cheia" (js/hora-sugerida.js já cede pro valor vindo do servidor).
            ViewBag.DataHoraSugerida = dataHora;

            ViewBag.Esportes = EsporteDaAula.Todos;

            return View(locais);
        }

        // A LISTA DE ALUNOS, como página.
        //
        // 🗣️ Pedido do Felipe, 02/09/2026: "uma aba de lista de alunos". O agrupamento já
        // existia e já tinha teste (Services/AlunosDoProfessor) — ele só nunca teve tela
        // própria: vivia dentro do autocompletar de "Adicionar aula", onde some assim que o
        // professor escolhe um nome. Aqui não nasce regra nova, nasce lugar pra olhar.
        [HttpGet]
        [AgendaDoProfessor]
        public async Task<IActionResult> MeusAlunos(string? busca)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            var alunos = await MeusAlunosAsync(professorId.Value);

            // A busca é a mesma do autocompletar — sem acento e sem caixa, porque o professor
            // digita "jonatas" e precisa achar "Jônatas".
            ViewBag.Busca = busca;
            return View(alunos.Where(a => AlunosDoProfessor.Casa(a.Nome, busca)).ToList());
        }

        private async Task<List<AlunoDoProfessor>> MeusAlunosAsync(int professorId)
        {
            var aulas = await _context.Aulas
                .Include(a => a.Aluno)
                .Where(a => a.ProfessorId == professorId)
                .ToListAsync();

            return AlunosDoProfessor.Montar(aulas);
        }

        // Procura no cadastro do Padelizou quem o professor ainda NÃO deu aula.
        //
        // Só roda quando ele pede — a lista dos alunos dele já vem pronta na página, e sair
        // pra rede a cada tecla é justamente o que não funciona na beira da quadra. Devolve
        // também quem já é aluno dele, marcado, pra ele não cadastrar a mesma pessoa duas
        // vezes por não ter reconhecido o nome completo.
        //
        // O TELEFONE segue a régua de Services/ContatoDoJogador (25/12/2026): vem pra quem já é aluno
        // dele ou deixa o contato à vista. Sem número, o professor digita o que o aluno passou.
        [HttpGet]
        [AgendaDoProfessor]
        [EnableRateLimiting(TravaDeEntrada.PoliticaConsultaLogada)]
        public async Task<IActionResult> BuscarAlunoNoSistema(string? termo)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return Forbid();

            var procurado = (termo ?? "").Trim();
            if (procurado.Length < 3)
            {
                return Json(new { erro = "Digite pelo menos 3 letras do nome." });
            }

            // A mesma busca do resto do site (nome ou apelido, sem conta excluída).
            var candidatos = await BuscaJogador.Filtrar(_context.Jogadores.AsNoTracking(), procurado)
                .Where(j => j.Id != professorId)
                .OrderBy(j => j.Nome)
                .Take(30)
                .ToListAsync();

            var jaSaoMeus = (await MeusAlunosAsync(professorId.Value))
                .Where(a => a.AlunoId.HasValue)
                .ToDictionary(a => a.AlunoId!.Value, a => a.TotalDeAulas);

            return Json(new
            {
                encontrados = candidatos.Select(j => new
                {
                    alunoId = j.Id,
                    nome = j.Nome,
                    apelido = j.Apelido,
                    celular = jaSaoMeus.ContainsKey(j.Id) || ContatoDoJogador.PodeVerContato(j, professorId)
                        ? j.Celular
                        : null,
                    jaFezAulaComigo = jaSaoMeus.ContainsKey(j.Id),
                    recorrente = jaSaoMeus.TryGetValue(j.Id, out var total) && total > 1,
                }),
            });
        }

        // Cria (ou completa) a ficha do aluno a partir do que o professor digitou pra marcar a
        // aula. Ver Models/CadastroDoAluno.
        //
        // ⚠️ NUNCA APAGA o que já está lá: campo em branco no formulário significa "não digitei
        // agora", não "apague o telefone que você já tinha". O professor marca aula sem
        // telefone o tempo todo — é opcional desde 04/08 — e cada uma dessas apagaria o número
        // que ele cadastrou na primeira.
        private async Task GravarFichaRapidaAsync(int professorId, int? alunoId, string nome, string? celular)
        {
            var nomeLimpo = nome.Trim();

            var fichas = await _context.CadastrosDeAlunos
                .Where(f => f.ProfessorId == professorId)
                .ToListAsync();

            var ficha = CadastrosDeAlunos.Achar(fichas, alunoId, nomeLimpo);
            var numero = CadastrosDeAlunos.CelularServeParaAchar(celular)
                ? CadastrosDeAlunos.CelularNormalizado(celular)
                : null;

            if (ficha == null)
            {
                _context.CadastrosDeAlunos.Add(new CadastroDoAluno
                {
                    ProfessorId = professorId,
                    // Aluno com conta entra pela conta; sem conta, pelo nome — a mesma divisão
                    // que a agenda e o acordo de preço já fazem (ver PrecoDaAula.Chave).
                    AlunoId = alunoId,
                    NomeAvulso = alunoId == null ? nomeLimpo : null,
                    Celular = numero,
                });
            }
            else if (numero != null)
            {
                ficha.Celular = numero;
            }

            await _context.SaveChangesAsync();
        }

        // O mapa de "quem paga quanto" deste professor, pronto pra consulta por chave
        // (ver Services/PrecoDaAula.Chave). Usado pela tela de marcar aula e pelo cálculo
        // do preço na hora de gravar.
        private async Task<Dictionary<string, decimal>> PrecosCombinadosDoProfessorAsync(int professorId)
        {
            var precos = await _context.PrecosDeAluno
                .Where(p => p.ProfessorId == professorId)
                .ToListAsync();

            return PrecoDaAula.PorAluno(precos);
        }

        [HttpPost]
        public async Task<IActionResult> AdicionarManual(int localId, string nomeAluno, string? telefoneAluno,
            string? data, string? hora, decimal? preco, bool recorrente, int semanasRecorrencia, int quantidadeAlunos = 1,
            int? alunoId = null, bool alunoPagaQuadra = false, List<string>? datas = null,
            int? duracaoMinutos = null, bool semPrazo = false,
            List<string>? nomesAlunos = null, List<int?>? alunoIds = null, List<string?>? telefonesAlunos = null,
            string? esporte = null)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            // ⚠️ DOIS CAMPOS EM VEZ DE UM `DateTime dataHora` NA ASSINATURA, e o motivo é a
            // CULTURA: a tela manda "2026-08-18" e "14:00" (o que `<input type="date">` e
            // `<input type="time">` mandam), o app roda em pt-BR, e o binder leria a data ao
            // contrário — ou recusaria calado, deixando `dataHora` em 01/01/0001. O parsing é
            // invariante e mora em Services/DataEHoraDoFormulario, com teste.
            var quando = DataEHoraDoFormulario.Juntar(data, hora);
            if (quando == null)
            {
                TempData["Erro"] = "Escolha a data e a hora da aula.";
                return RedirectToAction("AdicionarManual");
            }

            // Sai anulável da guarda pra não-anulável aqui, e o resto do método continua
            // exatamente como era. `.Value` depois de um `return` no nulo é provado, não é o
            // `!` que cala o compilador sem mudar o risco.
            var dataHora = quando.Value;

            // Esporte fora da lista (ou não escolhido) cai no padrão — o professor que só dá
            // padel nem vê esse campo na tela, e mandar lixo aqui não pode quebrar a aula.
            var esporteValido = EsporteDaAula.Todos.Contains(esporte) ? esporte! : EsporteDaAula.Padrao;

            var quantidadeAlunosValida = PrecoDaAula.Tamanho(quantidadeAlunos);

            // `nomesAlunos` só chega preenchido quando o professor usa a tela nova de "cada um
            // sua cobrança" (ver AdicionarManual.cshtml). Sem ele, é a aula de sempre: um nome
            // só, mesmo numa turma de 3 — os outros dois, se existirem, são "Acompanhantes",
            // que esta ação nem vê (campo de outra tela).
            var multiplo = quantidadeAlunosValida > 1 && nomesAlunos != null && nomesAlunos.Count > 0;

            var entradas = new List<(string Nome, int? AlunoId, string? Telefone)>();
            if (multiplo)
            {
                for (var i = 0; i < quantidadeAlunosValida; i++)
                {
                    var nome = (i < nomesAlunos!.Count ? nomesAlunos[i] : null)?.Trim();
                    if (string.IsNullOrWhiteSpace(nome))
                    {
                        TempData["Erro"] = $"Informe o nome dos {quantidadeAlunosValida} alunos dessa aula.";
                        return RedirectToAction("AdicionarManual");
                    }

                    entradas.Add((
                        nome!,
                        alunoIds != null && i < alunoIds.Count ? alunoIds[i] : null,
                        telefonesAlunos != null && i < telefonesAlunos.Count ? telefonesAlunos[i] : null));
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(nomeAluno))
                {
                    TempData["Erro"] = "Informe o nome do aluno.";
                    return RedirectToAction("AdicionarManual");
                }

                entradas.Add((nomeAluno.Trim(), alunoId, telefoneAluno));
            }

            // O telefone deixou de ser obrigatório em 04/08/2026. Quem marca a aula é o
            // PROFESSOR, pelo aluno, e ele quase nunca tem o número na mão na beira da
            // quadra — exigir isso fazia ele parar a marcação pra ir atrás do contato de
            // alguém que ele já conhece. O campo continua, opcional.

            // As duas colunas são varchar e o Postgres recusa o que passa do tamanho — o
            // professor perderia a aula inteira num erro 500 por colar um nome comprido.
            foreach (var entrada in entradas)
            {
                var textoLongo = LimitesDeTexto.Problema(entrada.Nome, LimitesDeTexto.NomeDeAlunoAvulso, "O nome do aluno")
                                 ?? LimitesDeTexto.Problema(entrada.Telefone, LimitesDeTexto.TelefoneDeAlunoAvulso, "O telefone");
                if (textoLongo != null)
                {
                    TempData["Erro"] = textoLongo;
                    return RedirectToAction("AdicionarManual");
                }
            }

            // Include obrigatório: o preço da turma sai de local.PrecosDeTurma, e sem ele
            // toda aula em grupo nasceria pelo valor da individual (ver PrecoDaAula.DoLocal).
            var local = await _context.LocaisAula
                .Include(l => l.PrecosDeTurma)
                .FirstOrDefaultAsync(l => l.Id == localId && l.ProfessorId == professorId);
            if (local == null)
            {
                TempData["Erro"] = "Local inválido.";
                return RedirectToAction("AdicionarManual");
            }

            // As datas da aula fixa. A tela manda a lista que o professor marcou (mês com 5
            // sextas, feriado no meio, a semana em que ele viaja — nada disso cabe num "repetir
            // por N semanas"); a contagem cega continua valendo como plano B, pro navegador
            // sem JS e pra quem mandou o formulário direto.
            //
            // ⚠️ "Sem prazo definido" ignora a lista de datas: a série não tem fim pra caber
            // numa lista. Cria o horizonte de uma vez e o renovador repõe daí pra frente
            // (ver Services/RenovacaoDaAulaFixa) — o professor não precisa voltar aqui.
            var semPrazoDeVerdade = recorrente && semPrazo;

            var escolhidas = recorrente && !semPrazoDeVerdade
                ? DatasDaAulaFixa.Ler(datas, DateTime.Now)
                : new List<DateTime>();

            if (recorrente && !semPrazoDeVerdade && datas != null && datas.Count > 0 && escolhidas.Count == 0)
            {
                TempData["Erro"] = "Escolha pelo menos uma data para a aula fixa.";
                return RedirectToAction("AdicionarManual");
            }

            var horarios = escolhidas.Count > 0
                ? escolhidas
                : DatasDaAulaFixa.Semanais(dataHora,
                    semPrazoDeVerdade ? RenovacaoDaAulaFixa.HorizonteSemanas
                    : recorrente ? Math.Clamp(semanasRecorrencia, MinSemanasRecorrencia, MaxSemanasRecorrencia)
                    : 1);

            var duracao = DuracaoDaAula.Valida(duracaoMinutos);

            // Aluno escolhido da lista TEM conta: a aula passa a apontar pra ela, e não pra um
            // nome solto. É o que faz o aluno enxergar a aula no próprio app, receber o aviso
            // e ver o histórico — coisa que a marcação por nome nunca deu, mesmo quando a
            // pessoa estava cadastrada o tempo todo.
            //
            // O id vem do formulário, então é conferido: sem isto daria pra pendurar aula na
            // conta de qualquer pessoa mandando outro número. Feito pra todos de uma vez —
            // um só round trip mesmo com N alunos na turma.
            var idsInformados = entradas.Where(e => e.AlunoId.HasValue).Select(e => e.AlunoId!.Value).Distinct().ToList();
            var jogadoresValidos = idsInformados.Count > 0
                ? (await _context.Jogadores.Where(j => idsInformados.Contains(j.Id)).ToListAsync())
                    .ToDictionary(j => j.Id)
                : new Dictionary<int, Jogador>();

            // Quantos alunos e, com isso, quanto custa. O campo `preco` continua mandando
            // quando vem preenchido — a tela sugere, o professor decide. Sem ele, a conta é a
            // de Services/PrecoDaAula: tamanho da aula, e o acordo com aquele aluno na
            // individual (só existe quando a aula tem UM aluno — Sugerido já faz essa conta).
            // Refeita aqui no servidor porque o valor que chega do formulário é o que o
            // navegador quis mandar.
            //
            // Com N alunos cobrados à parte, o total da turma é rachado em N fatias que somam
            // exatas (ver PrecoDaAula.DivididoIgualmente) — cada linha de Aula leva a sua.
            decimal? combinadoUnico = null;
            if (!multiplo)
            {
                var idUnico = entradas[0].AlunoId is int aid && jogadoresValidos.ContainsKey(aid) ? aid : (int?)null;
                var combinados = await PrecosCombinadosDoProfessorAsync(professorId.Value);
                combinados.TryGetValue(PrecoDaAula.Chave(idUnico, entradas[0].Nome), out var combinado);
                combinadoUnico = combinado > 0 ? combinado : null;
            }
            var precoTotal = preco ?? PrecoDaAula.Sugerido(local, quantidadeAlunosValida, combinadoUnico);
            var fatias = PrecoDaAula.DivididoIgualmente(precoTotal, entradas.Count);

            // Série sem prazo é série mesmo com uma aula só marcada até agora: sem o id, o
            // renovador não teria como achar a repetição pra continuar. Cada aluno tem a
            // PRÓPRIA série — um sai da turma, os outros continuam sem quebrar nada (ver
            // Models/Aula.TurmaId).
            var recorrenciaIdsPorAluno = entradas
                .Select(_ => horarios.Count > 1 || semPrazoDeVerdade ? Guid.NewGuid() : (Guid?)null)
                .ToList();

            // Uma turma inteira, uma identidade só — ESTÁVEL pra sempre (não por sessão): é o
            // que deixa a renovação semanal (Services/RenovacaoDaAulaFixa) reconhecer "estas
            // aulas são a mesma turma" mesmo com cada aluno tendo a própria RecorrenciaId, e
            // por isso mesmo poder DISTINGUIR os colegas de turma (mesmo horário de propósito)
            // de um conflito de verdade (outra coisa marcada na mesma quadra).
            var turmaId = entradas.Count > 1 ? Guid.NewGuid() : (Guid?)null;

            var novasAulas = new List<Aula>();
            var grupos = new List<List<Aula>>();
            var puladas = 0;

            foreach (var horario in horarios)
            {
                // Conflito é SOBREPOSIÇÃO, não igualdade de horário: com aula de 1h30 e 2h,
                // comparar só o início deixava 17:00–19:00 conviver com 18:00–19:00. Um
                // conflito bloqueia a SESSÃO inteira — não dá pra criar 2 dos 3 alunos e pular
                // o terceiro, os três jogam junto na mesma quadra.
                if (await HorarioOcupadoAsync(professorId.Value, horario, duracao))
                {
                    puladas++;
                    continue;
                }

                var grupo = new List<Aula>();

                for (var i = 0; i < entradas.Count; i++)
                {
                    var (nome, aid, tel) = entradas[i];
                    var idResolvido = aid is int candidato && jogadoresValidos.ContainsKey(candidato) ? aid : (int?)null;

                    grupo.Add(new Aula
                    {
                        DuracaoMinutos = duracao,
                        RecorrenciaSemFim = semPrazoDeVerdade,
                        ProfessorId = professorId.Value,
                        AlunoId = idResolvido,
                        // O nome escrito fica MESMO com conta vinculada: é como o professor chama
                        // a pessoa, e é o que ele procura depois na agenda.
                        NomeAlunoAvulso = nome,
                        TelefoneAlunoAvulso = string.IsNullOrWhiteSpace(tel) ? null : tel!.Trim(),
                        LocalAulaId = localId,
                        LocalAula = local,
                        DataHora = horario,
                        Preco = fatias[i],
                        QuantidadeAlunos = quantidadeAlunosValida,
                        TurmaId = turmaId,
                        AlunoPagaQuadra = alunoPagaQuadra,
                        Status = "Confirmada",
                        Esporte = esporteValido,
                        RecorrenciaId = recorrenciaIdsPorAluno[i]
                    });
                }

                novasAulas.AddRange(grupo);
                grupos.Add(grupo);
            }

            if (novasAulas.Count > 0)
            {
                _context.Aulas.AddRange(novasAulas);
                await _context.SaveChangesAsync();

                // Um evento só por SESSÃO, não por aluno: os N alunos de uma turma jogam junto
                // na mesma quadra, e a Google Agenda do professor não precisa de 3 avisos
                // idênticos com hora e local repetidos. Título leva todos os nomes.
                foreach (var grupo in grupos)
                {
                    try
                    {
                        var representante = grupo[0];
                        var aulaParaOEvento = grupo.Count > 1
                            ? new Aula
                            {
                                ProfessorId = representante.ProfessorId,
                                LocalAula = representante.LocalAula,
                                DataHora = representante.DataHora,
                                DuracaoMinutos = representante.DuracaoMinutos,
                                NomeAlunoAvulso = NomesJuntos(grupo.Select(a => a.NomeAlunoAvulso)),
                            }
                            : representante;

                        var eventId = await _googleCalendarService.CriarEventoAsync(aulaParaOEvento);
                        if (eventId != null)
                        {
                            foreach (var aula in grupo) aula.GoogleEventId = eventId;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Falha ao criar evento na Google Agenda para a aula manual {AulaId}", grupo[0].Id);
                    }
                }
                await _context.SaveChangesAsync();
            }

            // O CADASTRO RÁPIDO acontece aqui, e não numa tela à parte: o professor já digitou
            // nome e telefone pra marcar a aula, e pedir os mesmos dados de novo noutro lugar é
            // o atrito que faz ele não cadastrar ninguém (o pedido do Rafael era literalmente
            // "coloca ali e deu"). A ficha nasce de graça, no fluxo que ele já faz — uma por
            // aluno, mesmo numa turma com N.
            foreach (var (nome, aid, tel) in entradas)
            {
                var idResolvido = aid is int candidato && jogadoresValidos.ContainsKey(candidato) ? aid : (int?)null;
                await GravarFichaRapidaAsync(professorId.Value, idResolvido, nome, tel);
            }

            // O contador conta SESSÕES (o que o professor pensa como "uma aula"), não linhas
            // no banco — uma turma de 3 que virou 3 linhas ainda é "1 aula criada" pra ele.
            var sessoesCriadas = grupos.Count;

            TempData["Sucesso"] = puladas > 0
                ? $"{sessoesCriadas} aula(s) criada(s). {puladas} horário(s) pulado(s) por já estarem ocupados."
                : $"{sessoesCriadas} aula(s) criada(s) com sucesso.";

            // ── "Avisar aluno": o recado de aula marcada, pro professor mandar ────────────
            // Pedido de um professor (28/08/2026). O botão verde que a tela já desenha pra
            // EDIÇÃO passa a aparecer também na CRIAÇÃO — que é onde ele faz falta: aluno sem
            // conta não recebe aviso nenhum ao ser marcado, e o professor combinava por fora
            // sem nada pronto na mão.
            //
            // ⚠️ Só quem NÃO tem conta (ver ConviteDaAulaMarcada.CabeConvite): quem tem já
            // recebeu push/e-mail/WhatsApp automático, e o botão faria a mesma mensagem chegar
            // duas vezes.
            //
            // ⚠️ Uma sessão só, a PRIMEIRA: o `wa.me` abre UMA conversa. Numa recorrência de 12
            // semanas o recado é da primeira aula, e é isso que o professor combina com o aluno
            // ("toda quinta às 14h" se resolve na conversa, não em 12 mensagens).
            var primeira = novasAulas
                .OrderBy(a => a.DataHora)
                .FirstOrDefault(a => ConviteDaAulaMarcada.CabeConvite(a.AlunoId, a.TelefoneAlunoAvulso));

            // O local vem por consulta: a aula acabou de nascer com `LocalAulaId` e a navegação
            // pode estar vazia. Sem ele o recado não diz ONDE, que é metade do que o aluno
            // precisa — então some o botão em vez de mandar meia mensagem.
            var localDoConvite = primeira == null
                ? null
                : primeira.LocalAula ?? await _context.LocaisAula.FindAsync(primeira.LocalAulaId);

            if (primeira != null && localDoConvite != null)
            {
                var professor = await _context.Jogadores.FindAsync(professorId.Value);
                primeira.LocalAula = localDoConvite;

                TempData["WhatsAppLink"] = WhatsAppLinkHelper.GerarLink(
                    primeira.TelefoneAlunoAvulso,
                    ConviteDaAulaMarcada.Texto(
                        primeira,
                        professor?.ComoChamar ?? "seu professor",
                        Url.Action("Cadastro", "Auth", null, Request.Scheme) ?? "https://padelizou.com.br"));
            }

            return RedirectToAction("MinhaAgenda");
        }

        // "Fulano, Beltrano e Cicrano" — o título do evento único que a turma toda compartilha
        // na Google Agenda. Mesma junção que a agenda usa pro nome no card (ver
        // Services/AgendaDeTurma), que é onde a implementação mora.
        private static string NomesJuntos(IEnumerable<string?> nomes) => AgendaDeTurma.NomesJuntos(nomes);

        // 3. TELA DE GERENCIAMENTO DO PROFESSOR (Minha Agenda)
        [HttpGet]
        [AgendaDoProfessor]
        public async Task<IActionResult> MinhaAgenda(string? vista, string? periodo, DateTime? data, string? esporte = null)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            var referencia = (data ?? DateTime.Today).Date;
            var (inicio, fim) = PeriodoAgenda.Janela(periodo, referencia);

            // De QUALQUER data — é o que decide se o filtro aparece na tela, e precisa saber
            // de TODA aula do professor, não só da janela aberta agora.
            var esportesDoProfessor = await _context.Aulas
                .Where(a => a.ProfessorId == professorId)
                .Select(a => a.Esporte)
                .Distinct()
                .ToListAsync();

            var esporteFiltro = esporte != null && esportesDoProfessor.Contains(esporte) ? esporte : null;

            var noPeriodo = await _context.Aulas
                .Include(a => a.Aluno)
                .Include(a => a.LocalAula)
                // A aula que esta repõe: é o que explica, na agenda, uma aula de R$ 0,00.
                .Include(a => a.RecuperaAula)
                .Where(a => a.ProfessorId == professorId
                         && a.DataHora >= inicio && a.DataHora < fim
                         && (esporteFiltro == null || a.Esporte == esporteFiltro))
                .OrderBy(a => a.DataHora)
                .ToListAsync();

            // Pendentes de QUALQUER data: uma solicitação pro mês que vem sumiria da tela de
            // quem está olhando esta semana, e o professor perderia o prazo sem nunca ver.
            var pendentes = await _context.Aulas
                .Include(a => a.Aluno)
                .Include(a => a.LocalAula)
                .Where(a => a.ProfessorId == professorId && a.Status == "Pendente")
                .OrderBy(a => a.DataHora)
                .ToListAsync();

            // A fila de reposição, de QUALQUER data — pelo mesmo motivo das pendentes: a aula
            // que ficou devendo é de semana passada, e some da tela de quem olha esta semana.
            var aRecuperar = await _context.Aulas
                .Include(a => a.Aluno)
                .Include(a => a.LocalAula)
                .Where(a => a.ProfessorId == professorId && a.Status == PoliticaAula.ARecuperar)
                .ToListAsync();

            // Quem já foi encaixado sai da fila. Uma consulta só, e não uma por aula da fila.
            var jaEncaixadas = await _context.Aulas
                .Where(a => a.ProfessorId == professorId && a.RecuperaAulaId != null)
                .Select(a => a.RecuperaAulaId!.Value)
                .ToListAsync();

            var conectado = await _googleCalendarService.EstaConectadoAsync(professorId.Value);

            var vm = new AgendaProfessorVM
            {
                Vista = PeriodoAgenda.NormalizarVista(vista),
                Periodo = PeriodoAgenda.Normalizar(periodo),
                Referencia = referencia,
                Inicio = inicio,
                Fim = fim,
                Titulo = PeriodoAgenda.Titulo(periodo, referencia),
                // "Um card só, com os N nomes" — as linhas de uma mesma turma (TurmaId) viram
                // uma representante na tela; Pendentes e ARecuperar ficam de fora de propósito,
                // são filas por AÇÃO individual, não cards de sessão (ver Services/AgendaDeTurma).
                NoPeriodo = AgendaDeTurma.Colapsar(noPeriodo),
                Pendentes = pendentes,
                ARecuperar = Reposicao.AindaSemEncaixe(aRecuperar, jaEncaixadas.ToHashSet()),
                GoogleConectado = conectado,
                // De QUALQUER data futura, não só da janela na tela: a aula que ficou fora do
                // Google costuma ser justamente a que ele não está olhando agora, e era esse
                // silêncio que fazia "algumas vão, outras não" parecer sorte.
                AulasForaDoGoogle = conectado
                    ? await _context.Aulas.CountAsync(a => a.ProfessorId == professorId
                                                        && a.Status == PoliticaAula.Confirmada
                                                        && a.DataHora >= DateTime.Now
                                                        && a.GoogleEventId == null)
                    : 0,
                EsportesDoProfessor = esportesDoProfessor,
                EsporteFiltro = esporteFiltro,
            };

            // Os locais só são carregados quando há fila: o formulário de encaixe é o único
            // que precisa deles, e a agenda é a tela que o professor mais abre no dia.
            vm.Locais = vm.ARecuperar.Count > 0
                ? await _context.LocaisAula
                    .Where(l => l.ProfessorId == professorId && l.Ativo)
                    .OrderBy(l => l.Nome)
                    .ToListAsync()
                : new List<LocalAula>();

            return View(vm);
        }

        // ENCAIXAR A REPOSIÇÃO: a aula nova que quita a que ficou como "A recuperar".
        // A regra de como ela nasce (o que herda, e por que sem preço) mora em
        // Services/Reposicao, que é onde dá pra testá-la sem banco.
        [HttpPost]
        public async Task<IActionResult> Encaixar(int aulaId, int localId, string? data, string? hora,
            int? duracaoMinutos = null)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            // ⚠️ DOIS CAMPOS, e não um `DateTime dataHora` — mesma razão da tela de Adicionar
            // (ver AdicionarManual e Services/DataEHoraDoFormulario): o formulário manda
            // "2026-09-15" e "07:00", o app roda em pt-BR, e o binder leria a data ao contrário
            // ou cairia em 01/01/0001 CALADO. A reposição iria pro ano 1 sem ninguém ver.
            var quando = DataEHoraDoFormulario.Juntar(data, hora);
            if (quando == null)
            {
                // ⚠️ Sai ANTES de tocar na aula original: ela precisa continuar na fila de
                // reposição, que é o único lugar que lembra o professor de que deve essa aula.
                TempData["Erro"] = "Escolha a data e a hora da reposição.";
                return RedirectToAction("MinhaAgenda");
            }
            var dataHora = quando.Value;

            var original = await _context.Aulas
                .Include(a => a.Aluno)
                .FirstOrDefaultAsync(a => a.Id == aulaId && a.ProfessorId == professorId);

            if (original == null) return NotFound();

            if (original.Status != PoliticaAula.ARecuperar)
            {
                TempData["Erro"] = "Essa aula não está na fila de reposição.";
                return RedirectToAction("MinhaAgenda");
            }

            // Dois cliques no mesmo botão (ou dois celulares abertos na mesma tela) criariam
            // duas reposições pra uma aula só — e o professor daria duas aulas de graça.
            if (await _context.Aulas.AnyAsync(a => a.RecuperaAulaId == original.Id))
            {
                TempData["Erro"] = "Essa aula já tem uma reposição marcada.";
                return RedirectToAction("MinhaAgenda");
            }

            var local = await _context.LocaisAula
                .FirstOrDefaultAsync(l => l.Id == localId && l.ProfessorId == professorId);

            if (local == null)
            {
                TempData["Erro"] = "Local inválido.";
                return RedirectToAction("MinhaAgenda");
            }

            var duracao = DuracaoDaAula.Valida(duracaoMinutos ?? original.DuracaoMinutos);

            if (await HorarioOcupadoAsync(professorId.Value, dataHora, duracao))
            {
                TempData["Erro"] = $"Você já tem outra aula em {dataHora:dd/MM 'às' HH:mm}.";
                return RedirectToAction("MinhaAgenda");
            }

            var reposicao = Reposicao.Encaixar(original, localId, dataHora, duracao);
            _context.Aulas.Add(reposicao);
            await _context.SaveChangesAsync();

            try
            {
                // O evento lê o LOCAL da aula (nome + endereço) e ele não vem carregado numa
                // aula recém-criada — sem esta linha o Google levaria uma referência nula.
                reposicao.LocalAula = local;
                var eventId = await _googleCalendarService.CriarEventoAsync(reposicao);
                if (eventId != null)
                {
                    reposicao.GoogleEventId = eventId;
                    await _context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Falha ao criar evento na Google Agenda para a reposição {AulaId}", reposicao.Id);
            }

            // O aluno PRECISA saber: ele combinou repor e agora tem dia e hora. É pessoal,
            // urgente e acionável — os três critérios do WhatsApp (ver Services/AlcanceDoAviso).
            if (original.AlunoId is int destinatario)
            {
                try
                {
                    await _pushService.EnviarParaJogadorAsync(destinatario,
                        "Sua reposição está marcada",
                        $"A aula de {original.DataHora:dd/MM} que você ia repor ficou para "
                        + $"{dataHora:dd/MM 'às' HH:mm} em {local.Nome}.",
                        Url.Action("MinhasAulas", "Aulas"), AlcanceDoAviso.AppEWhatsApp);
                }
                catch (Exception ex)
                {
                    // A reposição já está marcada; falhar o aviso não desfaz nem vira erro na tela.
                    _logger.LogWarning(ex, "Falha ao avisar o aluno {AlunoId} da reposição da aula {AulaId}", destinatario, aulaId);
                }
            }

            TempData["Sucesso"] = $"Reposição marcada para {dataHora:dd/MM 'às' HH:mm}, sem cobrar de novo.";
            return RedirectToAction("MinhaAgenda", new { data = dataHora.ToString("yyyy-MM-dd") });
        }

        // 4. ATUALIZAR STATUS DA AULA (Finalizar ou Cancelar) — só a partir de uma aula já Confirmada
        //
        // `recebido` é a diferença entre os dois botões de concluir na folha da agenda: "Concluir
        // e recebi" e "Concluir, receber depois". Nasce FALSO porque quem chama sem dizer nada
        // está cancelando, ou é código antigo — e inventar recebimento é inventar dinheiro.
        [HttpPost]
        public async Task<IActionResult> AtualizarStatus(int aulaId, string novoStatus, bool recebido = false)
        {
            var userIdValue = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(userIdValue, out var userId))
            {
                return RedirectToAction("Perfil", "Auth");
            }

            var aula = await _context.Aulas.FindAsync(aulaId);

            var transicaoValida = novoStatus == PoliticaAula.Realizada || novoStatus == PoliticaAula.Cancelada;
            if (aula != null && aula.ProfessorId == userId && aula.Status == PoliticaAula.Confirmada && transicaoValida)
            {
                // A tela mostra UM card pra turma inteira (ver Models/Aula.TurmaId) — "Concluir"
                // ou "Cancelar" nesse card precisa valer pros N alunos, senão o professor marca
                // a turma como dada e 2 dos 3 alunos ficam "Confirmada" pra sempre, quietos.
                var linhas = aula.TurmaId != null
                    ? await _context.Aulas
                        .Where(a => a.TurmaId == aula.TurmaId && a.ProfessorId == userId && a.Status == PoliticaAula.Confirmada)
                        .ToListAsync()
                    : new List<Aula> { aula };

                // Uma marca de tempo só pras N linhas: elas foram pagas no MESMO instante, que
                // é o que a folha da turma afirma ao dizer que a sessão está paga.
                var agora = DateTime.Now;

                foreach (var linha in linhas)
                {
                    linha.Status = novoStatus;
                    if (novoStatus == PoliticaAula.Realizada)
                    {
                        linha.Compareceu = true;
                        // ⚠️ Só em Realizada. Cancelar com `recebido=true` (formulário adulterado,
                        // ou o parâmetro sobrando numa chamada futura) não pode carimbar dinheiro
                        // numa aula que não aconteceu.
                        if (recebido && RecebimentoDaAula.PodeMarcar(linha)) linha.PagaEm = agora;
                    }
                    if (novoStatus == PoliticaAula.Cancelada)
                    {
                        linha.CanceladaEm = DateTime.Now;
                        linha.CanceladaPor = "Professor";
                    }
                }
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("MinhaAgenda");
        }

        // 5. EDITAR A AULA — mudar horário, local e valor de uma aula que já está marcada.
        //
        // Até aqui o único conserto era APAGAR e lançar de novo, e isso cobrava caro: as
        // anotações da aula iam junto (cascade), o id mudava — matando o link do caderno que o
        // aluno já tinha — e ele recebia um "aula apagada" seguido de nada. Ver
        // Services/EdicaoDeAula pra regra de quem pode editar e de quem precisa ser avisado.
        [HttpGet]
        [AgendaDoProfessor]
        public async Task<IActionResult> Editar(int id)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            var aula = await _context.Aulas
                .Include(a => a.Aluno)
                .Include(a => a.LocalAula)
                .FirstOrDefaultAsync(a => a.Id == id && a.ProfessorId == professorId);

            if (aula == null)
            {
                TempData["Erro"] = "Aula não encontrada.";
                return RedirectToAction("MinhaAgenda");
            }

            if (!EdicaoDeAula.PodeEditar(aula))
            {
                TempData["Erro"] = EdicaoDeAula.MotivoDeNaoPoderEditar(aula);
                return RedirectToAction("MinhaAgenda");
            }

            // ⚠️ O CAMPO MOSTRA O TOTAL DA TURMA, não a fatia desta linha — pedido do Felipe
            // (08/09/2026): "quando marco 4 atletas as vezes ele buga e da uns valores
            // doidos". O card da agenda (Services/AgendaDeTurma.Colapsar) já soma as fatias
            // pra mostrar o total da sessão; esta tela mostrava e editava só a fatia da linha
            // clicada — o professor via um número bem menor do que o do card, "corrigia" pro
            // total que tinha visto, e só aquela linha mudava. A soma seguinte inflava a cada
            // edição. O POST espera o mesmo total de volta (ver lá).
            if (aula.TurmaId != null)
            {
                aula.Preco = await _context.Aulas
                    .Where(a => a.TurmaId == aula.TurmaId && a.ProfessorId == professorId)
                    .SumAsync(a => a.Preco);
            }

            ViewBag.Locais = await LocaisParaEscolherAsync(professorId.Value, aula.LocalAulaId);
            ViewBag.Esportes = EsporteDaAula.Todos;
            return View(aula);
        }

        [HttpPost]
        public async Task<IActionResult> Editar(int aulaId, int localId, string? data, string? hora, decimal preco,
            int? duracaoMinutos = null, string? esporte = null, bool? alunoPagaQuadra = null)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            // ⚠️ DOIS CAMPOS, e não um `DateTime dataHora` — ver o comentário do Encaixar logo
            // acima e Services/DataEHoraDoFormulario. Aqui o estrago seria pior: a aula JÁ
            // EXISTE e está marcada com o aluno, então uma data lida errado não cria lixo novo,
            // move a aula de alguém pra um dia que ninguém combinou.
            var quando = DataEHoraDoFormulario.Juntar(data, hora);
            if (quando == null)
            {
                TempData["Erro"] = "Escolha a data e a hora da aula.";
                return RedirectToAction("Editar", new { id = aulaId });
            }
            var dataHora = quando.Value;

            // O ProfessorId no filtro é a autorização: sem ele, qualquer professor logado
            // remarcaria a aula de qualquer outro só mandando o id.
            var aula = await _context.Aulas
                .Include(a => a.Aluno)
                .Include(a => a.Professor)
                .Include(a => a.LocalAula)
                .FirstOrDefaultAsync(a => a.Id == aulaId && a.ProfessorId == professorId);

            if (aula == null)
            {
                TempData["Erro"] = "Aula não encontrada.";
                return RedirectToAction("MinhaAgenda");
            }

            if (!EdicaoDeAula.PodeEditar(aula))
            {
                TempData["Erro"] = EdicaoDeAula.MotivoDeNaoPoderEditar(aula);
                return RedirectToAction("MinhaAgenda");
            }

            var local = await _context.LocaisAula
                .Include(l => l.PrecosDeTurma)
                .FirstOrDefaultAsync(l => l.Id == localId && l.ProfessorId == professorId);

            if (local == null)
            {
                TempData["Erro"] = "Local inválido.";
                return RedirectToAction(nameof(Editar), new { id = aulaId });
            }

            if (preco < 0)
            {
                TempData["Erro"] = "O valor não pode ser negativo.";
                return RedirectToAction(nameof(Editar), new { id = aulaId });
            }

            // Duração ausente no formulário = a que a aula já tinha. Editar o preço numa aba
            // antiga não pode encolher a aula de 2h pra 1h em silêncio.
            var duracao = duracaoMinutos == null ? aula.DuracaoMinutos : DuracaoDaAula.Valida(duracaoMinutos);

            // Mesma trava da marcação: dois alunos no mesmo horário é o erro que a agenda
            // existe pra evitar — e desde que a aula tem duração, a conta é de SOBREPOSIÇÃO.
            // A própria aula sai da conta: senão ela bloquearia a si mesma quando o professor
            // mudasse só o preço. Os colegas de turma (mesmo TurmaId) também saem: são a MESMA
            // sessão no mesmo horário de propósito, não uma aula concorrente.
            if (await HorarioOcupadoAsync(professorId.Value, dataHora, duracao, aula.Id, aula.TurmaId))
            {
                TempData["Erro"] = $"Você já tem outra aula em {dataHora:dd/MM 'às' HH:mm}.";
                return RedirectToAction(nameof(Editar), new { id = aulaId });
            }

            var ehTurma = aula.TurmaId != null;

            // Precisa dos colegas ANTES de decidir o que mudou: o campo "Valor da aula" agora
            // fala do TOTAL da turma (ver Editar GET), não da fatia desta linha — pra saber se
            // o total mudou, é preciso somar todo mundo primeiro.
            var colegasDeTurma = ehTurma
                ? await _context.Aulas
                    .Where(a => a.TurmaId == aula.TurmaId && a.ProfessorId == professorId && a.Id != aula.Id)
                    .ToListAsync()
                : new List<Aula>();

            var precoTotalAntes = aula.Preco + colegasDeTurma.Sum(c => c.Preco);
            var fatiaAntesDoEditado = aula.Preco;

            // Do lado do PROFESSOR a conta é sempre em cima do TOTAL — é o que a tela mostra e
            // o que decide "mudou algo". Do lado do ALUNO (mais abaixo, mudancaAluno) a conta é
            // a FATIA dele: contar "o valor passou de R$332,50 pra R$400" quando a fatia dele
            // foi de R$83 pra R$100 seria mentira sobre o que ele deve.
            var mudanca = new MudancaDaAula(
                aula.DataHora, dataHora,
                aula.LocalAula.Nome, local.Nome,
                precoTotalAntes, preco,
                aula.DuracaoMinutos, duracao);

            var esporteValido = EsporteDaAula.Todos.Contains(esporte) ? esporte! : aula.Esporte;
            var esporteMudou = esporteValido != aula.Esporte;

            // Quem paga a quadra é desta AULA só (Models/Aula.AlunoPagaQuadra) — nem a série
            // nem a turma vão junto; o padrão do aluno mora na ficha. Nulo = campo ausente.
            var quadraMudou = alunoPagaQuadra is bool pagaQuadraNova && pagaQuadraNova != aula.AlunoPagaQuadra;
            if (quadraMudou) aula.AlunoPagaQuadra = alunoPagaQuadra!.Value;

            if (!mudanca.MudouAlgo && !esporteMudou && !quadraMudou)
            {
                TempData["Sucesso"] = "Nada mudou nessa aula.";
                return RedirectToAction("MinhaAgenda", new { data = aula.DataHora.ToString("yyyy-MM-dd") });
            }

            aula.DataHora = dataHora;
            aula.DuracaoMinutos = duracao;
            aula.LocalAulaId = local.Id;
            aula.LocalAula = local;
            aula.Esporte = esporteValido;

            // ⚠️ HORÁRIO NOVO ZERA O LEMBRETE JÁ ENVIADO (ver Models/Aula.UltimoLembreteEnviado).
            // A aula que já levou o "é amanhã" e foi remarcada pra semana que vem precisa do
            // aviso de novo; sem zerar, ela ficaria marcada como avisada pra sempre — e ninguém
            // reclama de um aviso que NÃO chegou. Os colegas de turma vão junto: o horário é da
            // sessão inteira.
            if (mudanca.MudouHorario)
            {
                aula.UltimoLembreteEnviado = null;
                foreach (var colega in colegasDeTurma) colega.UltimoLembreteEnviado = null;
            }

            // Horário/local/duração/esporte são da SESSÃO — valem pra turma inteira (ver
            // Models/Aula.TurmaId): os N alunos jogam junto, na mesma quadra, o mesmo esporte.
            if (mudanca.MudouOQueVaiProGoogle || esporteMudou)
            {
                foreach (var colega in colegasDeTurma)
                {
                    colega.Esporte = esporteValido;
                    colega.DataHora = dataHora;
                    colega.DuracaoMinutos = duracao;
                    colega.LocalAulaId = local.Id;
                    colega.LocalAula = local;
                }
            }

            // ⚠️ REVISTO 08/09/2026 — pedido do Felipe: "quando marco 4 atletas as vezes ele
            // buga e da uns valores doidos". Até aqui o POST gravava o total inteiro só na
            // linha editada e deixava os colegas com a fatia antiga — a soma seguinte
            // (Services/AgendaDeTurma.Colapsar, o que o card da agenda mostra) inflava a cada
            // edição. Agora o valor submetido é sempre o TOTAL, rachado de novo em fatias
            // iguais — mesma conta da criação (ver Services/PrecoDaAula.DivididoIgualmente).
            decimal fatiaDepoisDoEditado;
            if (ehTurma)
            {
                var todasAsLinhas = new List<Aula> { aula };
                todasAsLinhas.AddRange(colegasDeTurma);
                var fatias = PrecoDaAula.DivididoIgualmente(preco, todasAsLinhas.Count);
                for (var i = 0; i < todasAsLinhas.Count; i++) todasAsLinhas[i].Preco = fatias[i];
                fatiaDepoisDoEditado = aula.Preco;
            }
            else
            {
                aula.Preco = preco;
                fatiaDepoisDoEditado = preco;
            }

            // O recado do ALUNO fala da fatia dele — ver o comentário lá em cima sobre
            // `mudanca` ser em cima do total.
            var mudancaAluno = new MudancaDaAula(
                mudanca.QuandoAntes, mudanca.QuandoDepois,
                mudanca.LocalAntes, mudanca.LocalDepois,
                fatiaAntesDoEditado, fatiaDepoisDoEditado,
                mudanca.DuracaoAntes, mudanca.DuracaoDepois);

            await _context.SaveChangesAsync();

            // O Google só sabe de horário e local — preço não vai pro evento, e disparar um
            // "atualizado" na agenda do aluno por causa de R$ 10 seria barulho à toa. Os
            // colegas de turma compartilham o MESMO evento (GoogleEventId igual em todas as
            // linhas) — atualizar aqui já atualiza pra turma inteira, sem chamada por aluno.
            if (mudanca.MudouOQueVaiProGoogle)
            {
                try
                {
                    var eventoId = await _googleCalendarService.AtualizarEventoAsync(aula);
                    if (eventoId != aula.GoogleEventId)
                    {
                        aula.GoogleEventId = eventoId;
                        foreach (var colega in colegasDeTurma) colega.GoogleEventId = eventoId;
                        await _context.SaveChangesAsync();
                    }
                }
                catch (Exception ex)
                {
                    // A aula já foi corrigida aqui; falhar no Google não desfaz nem justifica
                    // erro na tela. O aviso de "fora do Google" na agenda mostra o estrago.
                    _logger.LogWarning(ex, "Falha ao atualizar a aula {AulaId} na Google Agenda", aula.Id);
                }
            }

            if (EdicaoDeAula.PrecisaAvisarAluno(aula, mudancaAluno, DateTime.Now))
            {
                try
                {
                    await _pushService.EnviarParaJogadorAsync(aula.AlunoId!.Value,
                        "Sua aula mudou",
                        $"A aula com {aula.Professor?.ComoChamar ?? "seu professor"}: {EdicaoDeAula.Recado(mudancaAluno)}.",
                        Url.Action("MinhasAulas", "Aulas"),
                        EdicaoDeAula.CanalDoAviso(mudancaAluno));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Falha ao avisar o aluno da mudança na aula {AulaId}", aula.Id);
                }
            }

            TempData["Sucesso"] = !mudanca.MudouAlgo && !esporteMudou && quadraMudou
                ? (aula.AlunoPagaQuadra ? "Pronto: nesta aula o aluno paga a quadra por fora." : "Pronto: nesta aula a quadra é por sua conta.")
                : EdicaoDeAula.ResumoParaOProfessor(mudanca);

            // Aluno sem conta não recebe aviso nenhum — não há pra onde mandar. O professor
            // combina por fora, e a tela já entrega a mensagem pronta pra ele mandar.
            var celular = aula.Aluno?.Celular ?? aula.TelefoneAlunoAvulso;
            if (!aula.AlunoId.HasValue && !string.IsNullOrWhiteSpace(celular) && mudanca.MudouOQueVaiProGoogle)
            {
                TempData["WhatsAppLink"] = WhatsAppLinkHelper.GerarLink(celular,
                    $"Olá, {aula.NomeAlunoAvulso}! Mudança na nossa aula: {EdicaoDeAula.Recado(mudancaAluno)}.");
            }

            // Volta na semana da aula NOVA: remarcar pro mês que vem e cair na semana de onde
            // ela saiu deixa o professor achando que a mudança não pegou.
            return RedirectToAction("MinhaAgenda", new { data = dataHora.ToString("yyyy-MM-dd") });
        }

        // ENCERRA A REPETIÇÃO de uma aula fixa sem prazo.
        //
        // Não apaga nada: as aulas que já estão na agenda seguem valendo (o aluno já contou com
        // elas, e algumas podem estar pagas). O que para é a REPOSIÇÃO — daqui pra frente o
        // renovador não cria mais nenhuma. Apagar as futuras continua sendo aula por aula, que
        // é o certo pra uma decisão dessas.
        [HttpPost]
        public async Task<IActionResult> EncerrarRepeticao(int aulaId)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            var aula = await _context.Aulas
                .FirstOrDefaultAsync(a => a.Id == aulaId && a.ProfessorId == professorId);

            if (aula?.RecorrenciaId == null)
            {
                TempData["Erro"] = "Essa aula não faz parte de uma série sem prazo.";
                return RedirectToAction("MinhaAgenda");
            }

            var daSerie = await _context.Aulas
                .Where(a => a.RecorrenciaId == aula.RecorrenciaId && a.ProfessorId == professorId && a.RecorrenciaSemFim)
                .ToListAsync();

            foreach (var irma in daSerie) irma.RecorrenciaSemFim = false;
            await _context.SaveChangesAsync();

            TempData["Sucesso"] = "A aula fixa não vai mais se repetir sozinha. As aulas já marcadas continuam na agenda.";
            return RedirectToAction("MinhaAgenda", new { data = aula.DataHora.ToString("yyyy-MM-dd") });
        }

        // MANDA PRO GOOGLE AS AULAS QUE FICARAM PRA TRÁS.
        //
        // POR QUE ISTO EXISTE: o evento só nascia no instante em que a aula era criada
        // (AdicionarManual) ou aceita (ProcessarDecisaoAsync). Se naquele instante o professor
        // ainda não tinha conectado a conta, ou se a chamada falhou, `CriarEventoAsync` devolvia
        // null, o log levava um aviso que ninguém lê e a aula ficava fora da agenda PRA SEMPRE —
        // nada nunca tentava de novo. Da tela, isso aparecia como "algumas aulas vão pro Google,
        // outras não", sem jeito de saber quais nem por quê.
        //
        // Só aula futura: encher a agenda do professor de eventos de três meses atrás não
        // ajuda ninguém, e cada um deles mandaria convite pro aluno.
        [HttpPost]
        public async Task<IActionResult> SincronizarGoogle()
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            if (!await _googleCalendarService.EstaConectadoAsync(professorId.Value))
            {
                TempData["Erro"] = "Conecte sua Google Agenda antes de sincronizar.";
                return RedirectToAction("MinhaAgenda");
            }

            var pendentesDeEnvio = await _context.Aulas
                .Include(a => a.Aluno)
                .Include(a => a.LocalAula)
                .Where(a => a.ProfessorId == professorId
                         && a.Status == PoliticaAula.Confirmada
                         && a.DataHora >= DateTime.Now
                         && a.GoogleEventId == null)
                .OrderBy(a => a.DataHora)
                .ToListAsync();

            var enviadas = 0;
            var falharam = 0;

            foreach (var aula in pendentesDeEnvio)
            {
                try
                {
                    var eventoId = await _googleCalendarService.CriarEventoAsync(aula);
                    if (eventoId != null)
                    {
                        aula.GoogleEventId = eventoId;
                        enviadas++;
                    }
                    else
                    {
                        falharam++;
                    }
                }
                catch (Exception ex)
                {
                    falharam++;
                    _logger.LogWarning(ex, "Falha ao sincronizar a aula {AulaId} com a Google Agenda", aula.Id);
                }
            }

            if (enviadas > 0) await _context.SaveChangesAsync();

            TempData["Sucesso"] = (enviadas, falharam) switch
            {
                (0, 0) => "Sua agenda já estava toda no Google.",
                (_, 0) => $"{enviadas} aula(s) enviada(s) pra sua Google Agenda.",
                (0, _) => $"Nenhuma aula foi enviada — o Google recusou {falharam}. Tente reconectar sua conta.",
                _ => $"{enviadas} aula(s) enviada(s); {falharam} o Google recusou. Tente reconectar sua conta.",
            };

            return RedirectToAction("MinhaAgenda");
        }

        // Os locais que o professor pode escolher. O local ATUAL da aula entra mesmo estando
        // desativado: ele desativou o clube depois de marcar a aula, e a lista sem ele faria
        // o <select> abrir em outro local — trocando por acidente o que ninguém pediu.
        private async Task<List<LocalAula>> LocaisParaEscolherAsync(int professorId, int localAtualId)
        {
            return await _context.LocaisAula
                .Include(l => l.PrecosDeTurma)
                .Where(l => l.ProfessorId == professorId && (l.Ativo || l.Id == localAtualId))
                .OrderByDescending(l => l.Ativo)
                .ThenBy(l => l.Nome)
                .ToListAsync();
        }

        // 6. APAGAR A AULA — o desfazer de quem lançou errado. Diferente de Cancelar, que é
        // um fato registrado (ver Services/ExclusaoDeAula).
        [HttpPost]
        public async Task<IActionResult> ExcluirAula(int aulaId)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            // O ProfessorId no filtro é a autorização: sem ele, qualquer professor logado
            // apagaria a aula de qualquer outro só mandando o id.
            var aula = await _context.Aulas
                .Include(a => a.LocalAula)
                .FirstOrDefaultAsync(a => a.Id == aulaId && a.ProfessorId == professorId);

            if (aula == null)
            {
                TempData["Erro"] = "Aula não encontrada.";
                return RedirectToAction("MinhaAgenda");
            }

            // A tela mostra UM card pra turma inteira (ver Models/Aula.TurmaId) — "Apagar"
            // dali precisa apagar a turma inteira. Os colegas compartilham o MESMO evento na
            // Google Agenda (GoogleEventId igual nas N linhas): apagar só esta linha removeria
            // o evento pra quem ficasse, e "apagado" na tela mas ainda marcado no Google pra
            // dois terços da turma é pior que os dois problemas separados.
            var linhas = aula.TurmaId != null
                ? await _context.Aulas
                    .Include(a => a.LocalAula)
                    .Where(a => a.TurmaId == aula.TurmaId && a.ProfessorId == professorId)
                    .ToListAsync()
                : new List<Aula> { aula };

            var avisos = linhas
                .Where(a => ExclusaoDeAula.PrecisaAvisarAluno(a, DateTime.Now) && a.AlunoId.HasValue)
                .Select(a => (AlunoId: a.AlunoId!.Value, a.DataHora, Onde: a.LocalAula.Nome))
                .ToList();

            var quando = aula.DataHora;
            var eventoGoogle = aula.GoogleEventId;   // o mesmo em todas as linhas do grupo

            // As anotações caem por cascade (ver DbPadelContext) — são sobre cada aula.
            _context.Aulas.RemoveRange(linhas);
            await _context.SaveChangesAsync();

            if (eventoGoogle != null)
            {
                await _googleCalendarService.RemoverEventoAsync(professorId.Value, eventoGoogle);
            }

            foreach (var (destinatario, quandoDele, ondeDele) in avisos)
            {
                try
                {
                    await _pushService.EnviarParaJogadorAsync(destinatario,
                        "Aula apagada pelo professor",
                        $"A aula de {quandoDele:dd/MM 'às' HH:mm} em {ondeDele} foi apagada da agenda. "
                        + "Fale com seu professor se não era pra ser.",
                        // Mesmo motivo do lado do professor: o aluno iria à quadra à toa.
                        Url.Action("MinhasAulas", "Aulas"), AlcanceDoAviso.AppEWhatsApp);
                }
                catch (Exception ex)
                {
                    // A aula já foi apagada; falhar o aviso não desfaz nem justifica erro na tela.
                    _logger.LogWarning(ex, "Falha ao avisar o aluno {AlunoId} da exclusão da aula {AulaId}", destinatario, aulaId);
                }
            }

            TempData["Sucesso"] = linhas.Count > 1
                ? $"Turma de {quando:dd/MM 'às' HH:mm} apagada ({linhas.Count} alunos)."
                : avisos.Count > 0
                    ? $"Aula de {quando:dd/MM 'às' HH:mm} apagada. O aluno foi avisado."
                    : $"Aula de {quando:dd/MM 'às' HH:mm} apagada.";

            return RedirectToAction("MinhaAgenda");
        }

        // 7. APAGAR ESTA E AS PRÓXIMAS — tira uma aula fixa da agenda numa ação só.
        //
        // Antes eram dois botões em duas telas: "Encerrar a repetição" (no Editar, só em série
        // sem prazo) e "Apagar" aula por aula. O professor não achava o primeiro (14/10/2026).
        //
        // O que sai: as aulas DE PÉ (Pendente/Confirmada), desta data pra frente, da mesma série
        // — e, se for turma, dos colegas também (o card é um só e cada um tem a própria série).
        // O que fica: as anteriores (ninguém pediu), Realizada e Cancelada (fato registrado) e
        // a futura já PAGA (apagar não devolve o dinheiro). A repetição para em todas as séries
        // tocadas, inclusive nas linhas que ficaram: sem isso o renovador repovoaria a partir
        // da paga que sobrou.
        [HttpPost]
        public async Task<IActionResult> ExcluirAulaEProximas(int aulaId)
        {
            var professorId = await ObterProfessorLogadoAsync();
            if (professorId == null) return RedirectToAction("Perfil", "Auth");

            // O ProfessorId no filtro é a autorização (mesma razão do ExcluirAula).
            var aula = await _context.Aulas
                .FirstOrDefaultAsync(a => a.Id == aulaId && a.ProfessorId == professorId);

            if (aula == null)
            {
                TempData["Erro"] = "Aula não encontrada.";
                return RedirectToAction("MinhaAgenda");
            }

            if (aula.RecorrenciaId == null)
            {
                TempData["Erro"] = "Essa aula não faz parte de uma série. Use Apagar.";
                return RedirectToAction("MinhaAgenda");
            }

            var serieId = aula.RecorrenciaId;
            var turmaId = aula.TurmaId;

            var daquiPraFrente = await _context.Aulas
                .Include(a => a.LocalAula)
                .Where(a => a.ProfessorId == professorId
                         && a.DataHora >= aula.DataHora
                         && (a.RecorrenciaId == serieId || (turmaId != null && a.TurmaId == turmaId)))
                .ToListAsync();

            var deDePe = daquiPraFrente.Where(a => PoliticaAula.ContaComoAtiva(a.Status)).ToList();
            var apagar = deDePe.Where(a => a.PagaEm == null).ToList();
            var puladasPorPagas = deDePe.Count - apagar.Count;

            // Todas as séries tocadas param de repor — as linhas que sobram incluídas.
            var series = daquiPraFrente
                .Where(a => a.RecorrenciaId != null)
                .Select(a => a.RecorrenciaId!.Value)
                .Distinct()
                .ToList();
            var apagarIds = apagar.Select(a => a.Id).ToHashSet();
            var seguemRepondo = await _context.Aulas
                .Where(a => a.ProfessorId == professorId && a.RecorrenciaSemFim
                         && a.RecorrenciaId != null && series.Contains(a.RecorrenciaId.Value))
                .ToListAsync();
            foreach (var viva in seguemRepondo.Where(a => !apagarIds.Contains(a.Id)))
                viva.RecorrenciaSemFim = false;

            var agora = DateTime.Now;
            var avisos = apagar
                .Where(a => ExclusaoDeAula.PrecisaAvisarAluno(a, agora) && a.AlunoId.HasValue)
                .GroupBy(a => a.AlunoId!.Value)
                .Select(g => (AlunoId: g.Key, Quantas: g.Count(), Primeira: g.Min(a => a.DataHora),
                    Onde: g.First().LocalAula.Nome))
                .ToList();
            // Turma/série compartilham o evento (GoogleEventId igual em várias linhas): remove uma vez.
            var eventosGoogle = apagar
                .Where(a => a.GoogleEventId != null)
                .Select(a => a.GoogleEventId!)
                .Distinct()
                .ToList();

            // As anotações caem por cascade (ver DbPadelContext).
            _context.Aulas.RemoveRange(apagar);
            await _context.SaveChangesAsync();

            foreach (var evento in eventosGoogle)
                await _googleCalendarService.RemoverEventoAsync(professorId.Value, evento);

            foreach (var (destinatario, quantas, primeira, onde) in avisos)
            {
                try
                {
                    await _pushService.EnviarParaJogadorAsync(destinatario,
                        "Aulas apagadas pelo professor",
                        (quantas == 1
                            ? $"A aula de {primeira:dd/MM 'às' HH:mm} em {onde} foi apagada da agenda. "
                            : $"{quantas} aulas a partir de {primeira:dd/MM 'às' HH:mm} em {onde} foram apagadas da agenda. ")
                        + "Fale com seu professor se não era pra ser.",
                        Url.Action("MinhasAulas", "Aulas"), AlcanceDoAviso.AppEWhatsApp);
                }
                catch (Exception ex)
                {
                    // As aulas já foram apagadas; falhar o aviso não justifica erro na tela.
                    _logger.LogWarning(ex, "Falha ao avisar o aluno {AlunoId} da exclusão da série da aula {AulaId}", destinatario, aulaId);
                }
            }

            // Sem isto o professor acharia que apagou tudo e a paga continuaria lá.
            var texto = $"{apagar.Count} aula(s) apagada(s) e a repetição foi encerrada.";
            if (puladasPorPagas > 0)
                texto += $" {puladasPorPagas} aula(s) futura(s) já paga(s) ficou(aram) na agenda — apague à mão se for o caso.";
            TempData["Sucesso"] = texto;

            return RedirectToAction("MinhaAgenda");
        }

    }
}
