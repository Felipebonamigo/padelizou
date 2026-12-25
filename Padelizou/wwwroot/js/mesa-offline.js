// Mesa de Controle que funciona sem internet.
//
// O ginásio é o pior lugar do mundo pra depender de 3G: parede de concreto, todo mundo no
// mesmo sinal. A regra aqui é uma só: O TOQUE DO ORGANIZADOR NUNCA SE PERDE. Cada toque
// atualiza a tela na hora (o aparelho é o dono do placar durante o jogo), vai pra uma fila
// no localStorage e é entregue quando a rede deixar — segundos depois ou meia hora depois.
//
// A fila guarda o PLACAR INTEIRO por partida, não os toques: de vinte toques presos, só o
// último estado importa, e placar absoluto reenviado duas vezes dá no mesmo lugar (o "+1"
// reentregue dobraria o game). O servidor decide por "marcadoEm" — o relógio DESTE aparelho
// no momento do toque — então placar velho preso na fila nunca atropela um mais novo.
const MesaOffline = (function () {
    let torneioId, limiteGames, contagem, chaveFila, tieNaPenultima = false;
    const limitePorPartida = {};
    const alvoDoTieBreakPorPartida = {};   // partidaId -> pontos do tie-break (0 = desligado)
    // partidaId -> sets de cada lado no empate que vai pro SUPER TIE-BREAK (1 = o 1x1 da final de
    // 2 sets); ausente = o jogo não decide assim. Vem pronto de Services/SetsDoJogo.
    const superTieBreakPorPartida = {};
    const estado = {};          // partidaId -> {games1, games2, sets1, sets2, pontos1, pontos2}
    let fila = {};              // partidaId -> {placar: {...estado, marcadoEm}, finalizar: ms|null}
    let enviando = false;
    let timerDebounce = null;
    // O que o servidor recusou por último, já escrito pra tarja, ou null. É o que impede a tarja
    // verde de aparecer em cima de um toque que não virou placar.
    let recusado = null;

    // ---------- fila persistente ----------

    function carregarFila() {
        try { fila = JSON.parse(localStorage.getItem(chaveFila)) || {}; }
        catch { fila = {}; }
    }

    function salvarFila() {
        const vazia = Object.keys(fila).length === 0;
        if (vazia) localStorage.removeItem(chaveFila);
        else localStorage.setItem(chaveFila, JSON.stringify(fila));
    }

    function pendencias() {
        return Object.values(fila).reduce((n, p) => n + (p.placar ? 1 : 0) + (p.finalizar ? 1 : 0), 0);
    }

    // ---------- tela ----------

    function desenhar(id) {
        const e = estado[id];
        for (const [campo, elemento] of [["games1", "gamesA_"], ["games2", "gamesB_"], ["sets1", "setsA_"], ["sets2", "setsB_"],
                                         ["pontos1", "pontosA_"], ["pontos2", "pontosB_"]]) {
            const span = document.getElementById(elemento + id);
            if (span) span.innerText = e[campo];
        }
        desenharTieBreak(id);
    }

    // O BLOCO DO TIE-BREAK aparece e desaparece com o placar: nasce no 8x8 e sai quando o 9º
    // game é marcado. Aqui, e não no servidor, porque a Mesa é offline-first — ela não pode
    // esperar resposta pra mostrar o que a quadra está jogando agora.
    function desenharTieBreak(id) {
        const bloco = document.getElementById("tieBreak_" + id);
        if (!bloco) return;

        const ligado = emTieBreak(id);
        bloco.hidden = !ligado;

        // O atalho de fechar só aparece quando dá pra fechar (alvo alcançado com 2 de frente).
        const fechar = document.getElementById("tieBreakFechar_" + id);
        if (!fechar) return;

        // No super tie-break o atalho não serve: ele marca o último GAME, e ali quem fecha é o set.
        const lado = emSuperTieBreak(id) ? 0 : ladoQueFechaOTieBreak(id);
        fechar.hidden = !ligado || lado === 0;
        fechar.setAttribute("data-lado", String(lado));
    }

    function badge(texto, classe) {
        const el = document.getElementById("mesaStatus");
        if (!el) return;
        el.textContent = texto;
        el.className = "pdz-mesa-status " + classe;
    }

    function atualizarBadge(erroDeRede) {
        const n = pendencias();
        // Recusa vence o "sincronizado": a fila até esvaziou, mas o toque NÃO virou placar.
        if (n === 0 && recusado) badge(recusado, "pdz-mesa-offline");
        else if (n === 0) badge("Placar sincronizado", "pdz-mesa-ok");
        else if (erroDeRede) badge(`Sem internet — ${n} mudança(s) guardada(s) no aparelho. Pode continuar marcando.`, "pdz-mesa-offline");
        else badge(`Sincronizando ${n} mudança(s)...`, "pdz-mesa-enviando");
    }

    // ---------- toques ----------

    // Cada partida tem o limite da FASE dela: com "grupos até 4, final até 6" a mesma Mesa
    // mostra jogos de limites diferentes lado a lado. Sem partida informada, vale o do torneio.
    function limiteDaPartida(id) {
        return limitePorPartida[id] || limiteGames;
    }

    // Até onde ESTE lado pode ir AGORA. Mesma conta de Services/FormatoDaPartida.TetoDoLado.
    //
    // Na SOMA o bolo é fixo: numa soma de 7 com o adversário em 3, o máximo daqui é 4 — por
    // isso o teto depende de QUAL lado está sendo tocado, e não é mais um número só.
    //
    // No "até" o limite não é teto seco: jogo até 4 que empata em 3x3 vai até 5, até 6 que
    // empata em 5x5 vai até 7 — o "vencer por dois" do padel. Jogo até 9 não estende: 8x8 se
    // resolve no tie-break, e o 9º game é ele. Quem separa os casos é a paridade.
    function tetoDaPartida(id, campo) {
        const limite = limiteDaPartida(id);
        const e = estado[id];

        if (contagem === "Soma") {
            const doOutro = campo === "games2" ? e.games1 : e.games2;
            return Math.max(0, limite - doOutro);
        }

        if (!estende(limite)) return limite;

        const empatouNaPenultima = e.games1 >= limite - 1 && e.games2 >= limite - 1;
        return empatouNaPenultima ? limite + 1 : limite;
    }

    // Até quantos pontos vai o tie-break DESTA partida — 0 = o torneio não usa contagem, ou a
    // fase não tem tie-break (ver Services/TieBreakDoJogo). Vem do servidor por partida, como o
    // limite de games: "grupos com tie-break de 7 e final de 10" é configuração por fase.
    function alvoDoTieBreak(id) {
        return alvoDoTieBreakPorPartida[id] || 0;
    }

    // O jogo está EM tie-break agora? Mesma régua de Services/TieBreakDoJogo.EmAndamento: o
    // empate a um game do fim, e só onde o limite NÃO estende.
    //
    // ⚠️ A paridade não é recalculada aqui: quem responde "este limite estende?" é o
    // `tetoDaPartida` logo acima, que é a cópia local do FormatoDaPartida. Num jogo até 4, o
    // 3x3 estende pra 5 e tie-break nenhum acontece; no até 9, o teto continua 9 e é ali que
    // ele entra. Escrever `% 2` de novo seria a terceira cópia da mesma regra.
    function emTieBreak(id) {
        const limite = limiteDaPartida(id);
        const e = estado[id];

        // O SUPER TIE-BREAK (22/11/2026, Wallau): no empate de sets que decide o jogo os games
        // estão zerados, e a régua do 8x8 abaixo nunca acendia a contagem.
        if (emSuperTieBreak(id)) return true;

        if (alvoDoTieBreak(id) <= 0 || contagem === "Soma" || limite <= 1) return false;

        const empate = empateDoTieBreak(id);
        return e.games1 === empate && e.games2 === empate;
    }

    // Em que empate o tie-break começa — a cópia de Services/TieBreakDoJogo.EmpateDoTieBreak (22/11/2026,
    // Wallau): a um game do fim onde o limite não estende (8x8 no até 9), e no próprio limite onde
    // ele estende (6x6 no até 6, que fecha 7x6). "Estende?" é a mesma paridade do `tetoDaPartida`.
    function empateDoTieBreak(id) {
        const limite = limiteDaPartida(id);
        return estende(limite) ? limite : limite - 1;
    }

    // O limite ESTENDE no empate a um game do fim? (até 4: 3x3 vai pro 5º; até 9: não.) A paridade
    // mora AQUI e só aqui — teto de games e empate do tie-break perguntam pra ela
    // (TieBreakNaTelaTests: uma cópia só, a mesma de FormatoDaPartida.TetoDeGames).
    function estende(limite) {
        return !tieNaPenultima && limite > 1 && limite % 2 === 0;
    }

    // O jogo está no super tie-break? Mesma régua de Services/SetsDoJogo.EmSuperTieBreak: os dois
    // lados com os sets do empate que decide. Quem fecha ali é o set, não um game.
    function emSuperTieBreak(id) {
        const empate = superTieBreakPorPartida[id] || 0;
        const e = estado[id];
        return empate > 0 && e.sets1 === empate && e.sets2 === empate;
    }

    // Que lado pode FECHAR o tie-break agora (1, 2 ou 0 pra ninguém). ⚠️ Alcançar o alvo não
    // basta: precisa de 2 pontos de frente — 7-6 continua, 8-6 fecha. Mesma régua de
    // Services/TieBreakDoJogo.PodeFechar.
    function ladoQueFechaOTieBreak(id) {
        const alvo = alvoDoTieBreak(id);
        const e = estado[id];
        if (alvo <= 0) return 0;

        const alcancou = e.pontos1 >= alvo || e.pontos2 >= alvo;
        if (!alcancou || Math.abs(e.pontos1 - e.pontos2) < 2) return 0;

        return e.pontos1 > e.pontos2 ? 1 : 2;
    }

    // FECHAR O TIE-BREAK: marca o último game pra quem fechou — o mesmo toque que o mesário
    // daria no "+" do game, num botão que diz o que está fazendo. Não finaliza a partida:
    // encerrar continua sendo o Finalizar.
    function fecharTieBreak(id) {
        const lado = ladoQueFechaOTieBreak(id);
        if (lado === 0) return;
        tocar(id, lado === 1 ? "games1" : "games2", 1);
    }

    // O jogo já pode ser encerrado? Na soma fecha quando os games ACABAM (o total foi
    // jogado); no "até" quando alguém alcança o teto. É o que acende o botão de finalizar.
    function fechou(id) {
        const e = estado[id];
        const limite = limiteDaPartida(id);
        if (contagem === "Soma") return e.games1 + e.games2 >= limite;
        return e.games1 >= tetoDaPartida(id, "games1") || e.games2 >= tetoDaPartida(id, "games2");
    }

    function tocar(id, campo, delta) {
        const e = estado[id];
        // ⚠️ Ponto de tie-break NÃO tem teto no alvo: ele se vence por dois, então 8-6 e 9-7
        // são placares legítimos num tie-break de 7. O 99 é só contra dedo preso no "+" — o
        // mesmo teto que o servidor aplica (TieBreakDoJogo.TetoDosPontos).
        const limite = campo.startsWith("games") ? tetoDaPartida(id, campo) : 99;
        const fechouAntes = fechou(id);
        e[campo] = Math.min(limite, Math.max(0, e[campo] + delta));
        desenhar(id);

        // Aviso do limite só ao CRUZAR a linha — repetir a cada toque vira buzina.
        if (campo.startsWith("games") && fechou(id) && !fechouAntes) {
            const btn = document.getElementById("btnFim_" + id);
            if (btn) { btn.classList.replace("btn-dark", "btn-success"); btn.classList.add("shadow-lg"); }
        }

        // ⚠️ A FILA GUARDA QUAIS LADOS FORAM TOCADOS (12/09/2026). 🗣️ Felipe, sobre dois
        // marcadores trabalhando juntos: *"quando um de um lado marcava e o outro junto as
        // vezes, um deles nao pegava"*. O placar inteiro continua na fila — é o que torna a
        // reentrega segura —, mas o POST passa a AFIRMAR só o que esta pessoa marcou: mandar
        // os dois lados fazia o aparelho do vizinho reescrever o lado que ninguém tocou com o
        // número da tela dele, de minutos atrás se ele esteve sem sinal.
        fila[id] = fila[id] || {};
        const guardado = fila[id].placar;
        const campos = guardado && guardado.campos ? guardado.campos.slice() : [];
        if (campos.indexOf(campo) === -1) campos.push(campo);

        fila[id].placar = { ...e, marcadoEm: Date.now(), campos };
        salvarFila();
        atualizarBadge(false);

        // Meio segundo de espera junta a rajada de toques num envio só.
        clearTimeout(timerDebounce);
        timerDebounce = setTimeout(enviarFila, 500);
    }

    function finalizar(evento, id) {
        evento.preventDefault();   // sem JS o form posta normal; com JS a fila assume
        fila[id] = fila[id] || {};
        fila[id].finalizar = Date.now();
        salvarFila();

        const btn = document.getElementById("btnFim_" + id);
        if (btn) { btn.disabled = true; btn.innerText = "Finalizando..."; }

        enviarFila();
        return false;
    }

    // ---------- entrega ----------

    async function enviarFila() {
        if (enviando) return;
        if (pendencias() === 0) { atualizarBadge(false); return; }
        enviando = true;
        recusado = null;
        let caiu = false;
        atualizarBadge(false);

        try {
            for (const id of Object.keys(fila)) {
                const item = fila[id];

                // O placar vai antes do finalizar da MESMA partida, sempre: finalizar grava
                // vencedor a partir do que está no banco.
                if (item.placar) {
                    const p = item.placar;

                    // O lado que esta pessoa NÃO tocou viaja como -1 e o servidor o deixa com o
                    // que está gravado. ⚠️ Item de fila gravado ANTES deste deploy não tem
                    // `campos`: ele afirma tudo, como sempre afirmou.
                    const lado = (nome) =>
                        (!p.campos || p.campos.indexOf(nome) !== -1) ? p[nome] : -1;

                    // ⚠️ A IDADE DO TOQUE, e não o relógio do aparelho — medida AGORA, na hora
                    // de entregar. Diferença entre dois instantes do MESMO aparelho é confiável
                    // mesmo com a hora errada; o epoch absoluto não é, e era ele que ordenava
                    // dois placares: um celular adiantado carimbava a partida no futuro e todo
                    // toque do outro aparelho era recusado a partir dali, calado.
                    //
                    // Medir na entrega é o que faz o toque preso numa fila offline cair, do
                    // lado do servidor, no instante em que ELE ACONTECEU — e não no instante em
                    // que a rede voltou. O `marcadoEm` continua indo pra fila gravada por uma
                    // versão anterior desta tela.
                    const idadeMs = Math.max(0, Date.now() - p.marcadoEm);

                    const corpo = `partidaId=${id}&games1=${lado("games1")}&games2=${lado("games2")}` +
                        `&sets1=${lado("sets1")}&sets2=${lado("sets2")}` +
                        `&marcadoEm=${p.marcadoEm}&idadeMs=${idadeMs}` +
                        // A contagem do tie-break viaja no mesmo corpo. O servidor só a grava
                        // onde a fase permite (Services/TieBreakDoJogo), então mandar sempre é
                        // inofensivo — e mandar SÓ às vezes deixaria um item de fila velho,
                        // reentregue depois, apagando o que já foi contado.
                        `&pontosTieBreak1=${lado("pontos1")}&pontosTieBreak2=${lado("pontos2")}`;
                    const r = await fetch("/Torneios/SincronizarPlacar", {
                        method: "POST",
                        headers: cabecalhoAntifalsificacao({ "Content-Type": "application/x-www-form-urlencoded" }),
                        body: corpo,
                    });
                    if (!r.ok) throw new Error("servidor recusou o placar: " + r.status);

                    // "Já existe placar mais novo" também limpa a fila: pro aparelho, o
                    // servidor estar NA FRENTE é sucesso — e a tela adota o placar dele.
                    //
                    // ⚠️ MAS SÓ O PLACAR QUE FOI (25/12/2026). Um toque dado enquanto este viajava
                    // já pôs outro no lugar dele: apagar a fila aqui jogava fora o mais novo, e o
                    // servidor ficava no 8x8 com 9x8 na tela.
                    const resposta = await r.json();
                    const ehOUltimo = item.placar === p;
                    if (!resposta.aplicado && ehOUltimo) {
                        estado[id] = {
                            games1: resposta.games1, games2: resposta.games2,
                            sets1: resposta.sets1, sets2: resposta.sets2,
                            pontos1: resposta.pontos1 || 0, pontos2: resposta.pontos2 || 0,
                        };
                        desenhar(id);

                        // ⚠️ RECUSA APARECE (12/09/2026). O toque não virou placar — a tela
                        // acabou de voltar pro número do servidor na frente de quem marcou —, e
                        // a fila era esvaziada com a tarja VERDE de "Placar sincronizado". Era
                        // a pior combinação possível: o número sumia e a tela dizia que estava
                        // tudo certo.
                        recusado = "Não valeu: " + (resposta.motivo || "o servidor já tinha um placar mais novo")
                            + ". O placar na tela é o do servidor.";
                    }
                    if (ehOUltimo) delete item.placar;
                    salvarFila();
                }

                // Com placar ainda na fila, o finalizar espera a próxima volta.
                if (item.finalizar && !item.placar) {
                    const r = await fetch("/Torneios/FinalizarPartida", {
                        method: "POST",
                        headers: cabecalhoAntifalsificacao({
                            "Content-Type": "application/x-www-form-urlencoded",
                            "X-Requested-With": "XMLHttpRequest",
                        }),
                        body: `partidaId=${id}`,
                    });
                    if (!r.ok) throw new Error("servidor recusou o finalizar: " + r.status);

                    // ⚠️ SÓ O JSON DIZ QUE ENCERROU (25/12/2026). A recusa (placar empatado, set em
                    // aberto) vinha num redirecionamento, que chega aqui como 200: o jogo saía da tela
                    // com "Placar sincronizado" e continuava ao vivo. Sessão vencida chega igual, com a
                    // página de entrar — aí o `json()` falha e a fila fica como está.
                    const resposta = await r.json();
                    delete item.finalizar;
                    salvarFila();

                    if (resposta.finalizada) {
                        // Cartão sai da tela como sairia no fluxo antigo (a página recarregava).
                        const cartao = document.getElementById("cartao_" + id);
                        if (cartao) cartao.remove();
                    } else {
                        recusado = "Não finalizou: " + (resposta.motivo || "confira o placar.");
                        const btn = document.getElementById("btnFim_" + id);
                        if (btn) { btn.disabled = false; btn.innerText = "Finalizar Partida"; }
                    }
                }

                if (!fila[id].placar && !fila[id].finalizar) { delete fila[id]; salvarFila(); }
            }
            atualizarBadge(false);
        } catch {
            // Sem rede (ou servidor fora): a fila fica como está e a gente tenta de novo.
            // NADA é descartado — perder toque de placar é perder o jogo de alguém.
            caiu = true;
            atualizarBadge(true);
        } finally {
            enviando = false;
        }

        // O que chegou durante o envio vai já, e não no próximo tique.
        if (!caiu && pendencias() > 0) await enviarFila();
    }

    // ---------- partida ----------

    function iniciar(config) {
        torneioId = config.torneioId;
        limiteGames = config.limiteGames || 9;
        // "Soma" = joga-se esse total de games e acabou; qualquer outra coisa (inclusive
        // ausente, que é a Mesa de um torneio antigo) é o "até" de sempre.
        contagem = config.contagem === "Soma" ? "Soma" : "Ate";
        // Torneio.TieBreakNaPenultima (25/11/2026): ligado, nenhum limite estende — o 5x5 do até 6
        // vai pro tie-break e fecha 6x5. Ausente = a regra de sempre.
        tieNaPenultima = config.tieNaPenultima === true;
        chaveFila = "pdz-mesa-fila-v1-" + torneioId;

        // `partidas` aceita o Id solto (forma antiga) ou {id, games} — a Mesa passa o limite
        // da FASE de cada jogo, que é o que muda entre uma partida de grupo e uma final.
        for (const item of config.partidas) {
            const id = (item && typeof item === "object") ? item.id : item;
            if (item && typeof item === "object" && item.games > 0) limitePorPartida[id] = item.games;
            // O alvo do tie-break vem por partida pelo mesmo motivo do limite de games: é
            // configuração por FASE (7 nos grupos, 10 na final). Ausente = desligado.
            if (item && typeof item === "object" && item.tieBreak > 0) alvoDoTieBreakPorPartida[id] = item.tieBreak;
            if (item && typeof item === "object" && item.superTieBreak > 0) superTieBreakPorPartida[id] = item.superTieBreak;

            estado[id] = {
                games1: parseInt(document.getElementById("gamesA_" + id)?.innerText) || 0,
                games2: parseInt(document.getElementById("gamesB_" + id)?.innerText) || 0,
                sets1: parseInt(document.getElementById("setsA_" + id)?.innerText) || 0,
                sets2: parseInt(document.getElementById("setsB_" + id)?.innerText) || 0,
                pontos1: parseInt(document.getElementById("pontosA_" + id)?.innerText) || 0,
                pontos2: parseInt(document.getElementById("pontosB_" + id)?.innerText) || 0,
            };
            desenharTieBreak(id);
        }

        // A fila local é MAIS NOVA que o HTML do servidor: se a página recarregou (inclusive
        // offline, servida pelo service worker), o que vale é o que o organizador marcou.
        carregarFila();
        for (const id of Object.keys(fila)) {
            if (fila[id].placar && estado[id]) {
                const { marcadoEm, campos, ...placar } = fila[id].placar;
                // ⚠️ Item de fila gravado ANTES do tie-break existir não tem `pontos1/pontos2`:
                // sem o padrão, o span mostraria "undefined" e o primeiro toque no "+" faria NaN.
                // O item novo traz as chaves e vence o padrão.
                estado[id] = { pontos1: 0, pontos2: 0, ...placar };
                desenhar(id);
            }
        }

        // Três gatilhos de reenvio: a rede voltou, o relógio (a cada 5s se houver pendência),
        // e a própria carga da página.
        window.addEventListener("online", enviarFila);
        setInterval(() => { if (pendencias() > 0) enviarFila(); }, 5000);
        atualizarBadge(false);
        enviarFila();
    }

    return { iniciar, tocar, finalizar, fecharTieBreak };
})();
