// A MESA DE CONTROLE OFFLINE, conferida contra um DOM falso no Node.
//
//     node Padelizou.Tests/js/conferir-mesa-offline.js
//
// ⚠️ O `dotnet test` NÃO enxerga este arquivo — quem roda é o CI, no passo que varre
// `Padelizou.Tests/js/conferir-*.js`, e ele reprova o build. Rode à mão antes de commitar.
//
// Sem dependência nenhuma, mesmo motivo do conferir-palpitometro.js: este repositório não tem
// npm (ver SUPPLY-CHAIN.md) e não vai ganhar uma árvore de terceiros por 100 linhas.
//
// O QUE ELE GUARDA (Felipe, 12/09/2026, sobre dois marcadores trabalhando juntos):
//
//   · A FILA MANDA SÓ O LADO TOCADO. Ela guarda o placar INTEIRO por partida — é o que torna a
//     reentrega segura, porque placar absoluto reenviado dá sempre no mesmo lugar —, mas
//     mandar os dois lados a cada toque faz o aparelho do vizinho reescrever o lado que
//     ninguém tocou com o número da tela DELE, de minutos atrás se ele esteve sem sinal.
//
//   · A IDADE DO TOQUE VIAJA, e não o relógio do aparelho. Diferença entre dois instantes do
//     MESMO aparelho é confiável mesmo com a hora errada; o epoch absoluto não é. Era o epoch
//     que ordenava dois placares, e um celular adiantado travava o outro por completo.
//
//   · RECUSA APARECE. "O servidor já tem placar mais novo" esvaziava a fila com a tarja VERDE
//     de "Placar sincronizado" — o toque sumia sem nada na tela dizer por quê.
const fs = require('fs');

const fonte = fs.readFileSync(process.argv[2] || 'Padelizou/wwwroot/js/mesa-offline.js', 'utf8');

// ── O DOM FALSO ───────────────────────────────────────────────────────────────────────────
function mesa(opcoes) {
    opcoes = opcoes || {};
    const elementos = {};
    const daTela = (id) => (elementos[id] = elementos[id] || { innerText: '0', hidden: false, className: '', textContent: '', setAttribute() { }, classList: { replace() { }, add() { } }, remove() { } });

    // Os spans do placar de uma partida, como a view os desenha.
    for (const chave of ['gamesA_1', 'gamesB_1', 'setsA_1', 'setsB_1', 'pontosA_1', 'pontosB_1']) {
        daTela(chave).innerText = String((opcoes.tela || {})[chave] || 0);
    }
    daTela('mesaStatus');
    // O cartão do jogo e o botão de finalizar.
    daTela('cartao_1').remove = () => { elementos.cartao_1.saiu = true; };
    daTela('btnFim_1');
    // O bloco da contagem do tie-break e o atalho de fechar, que a view desenha escondidos.
    daTela('tieBreak_1').hidden = true;
    daTela('tieBreakFechar_1').hidden = true;

    const guardado = {};
    const armazem = {
        getItem: (k) => (k in guardado ? guardado[k] : null),
        setItem: (k, v) => { guardado[k] = String(v); },
        removeItem: (k) => { delete guardado[k]; },
    };

    const chamadas = [];
    let resposta = () => ({ aplicado: true, games1: 0, games2: 0, sets1: 0, sets2: 0, pontos1: 0, pontos2: 0 });

    // Os dois gatilhos de reenvio da Mesa ficam guardados: é por eles que se exercita a
    // entrega ATRASADA, que é o caso inteiro da idade do toque.
    const ouvintes = {};
    const janela = { addEventListener: (nome, fn) => { ouvintes[nome] = fn; } };
    const doc = { getElementById: (id) => elementos[id] || null };

    // Temporizador controlável: sem ele o debounce de meio segundo não junta a rajada de
    // toques, e cada toque viraria um POST — que não é como o arquivo se comporta no navegador.
    let relogioDeTimers = [];
    let seq = 0;
    const marcar = (fn) => { relogioDeTimers.push({ id: ++seq, fn }); return seq; };
    const desmarcar = (id) => { relogioDeTimers = relogioDeTimers.filter((t) => t.id !== id); };
    const correrTimers = () => {
        const pendentes = relogioDeTimers;
        relogioDeTimers = [];
        for (const t of pendentes) t.fn();
    };

    // O relógio do aparelho, controlável: é dele que sai a IDADE do toque.
    let agora = 1_000_000;
    const relogioFalso = { now: () => agora };

    let semRede = false;
    const fetchFalso = (url, req) => {
        chamadas.push({ url, corpo: req.body });
        if (semRede) return Promise.reject(new Error('sem rede'));
        return Promise.resolve({ ok: true, json: () => Promise.resolve(resposta(url)) });
    };

    const MesaOffline = new Function(
        'window', 'document', 'localStorage', 'fetch', 'setInterval', 'setTimeout', 'clearTimeout',
        'Date', 'cabecalhoAntifalsificacao',
        fonte + '\nreturn MesaOffline;'
    )(janela, doc, armazem, fetchFalso, (fn) => { ouvintes.tique = fn; return 0; },
        marcar, desmarcar, relogioFalso, (o) => o);

    return {
        MesaOffline,
        chamadas,
        elementos,
        tarja: () => (elementos.mesaStatus.textContent || ''),
        responder(fn) { resposta = fn; },
        avancarRelogio(ms) { agora += ms; },
        correrTimers,
        derrubarARede(v) { semRede = v; },
        aRedeVoltou() { return ouvintes.online(); },
    };
}

const assentar = () => new Promise((r) => setImmediate(r));

// ── AS CONFERÊNCIAS ───────────────────────────────────────────────────────────────────────
let falhas = 0;
function conferir(nome, condicao) {
    if (condicao) { console.log('  ok   · ' + nome); return; }
    falhas++;
    console.log(' FALHA · ' + nome);
}

function campoDoCorpo(corpo, nome) {
    const achado = String(corpo).split('&').find((p) => p.split('=')[0] === nome);
    return achado === undefined ? null : achado.split('=')[1];
}

(async function () {
    // 1. UM TOQUE DE CADA LADO: o POST afirma só o lado tocado.
    {
        const t = mesa({ tela: { gamesA_1: 2, gamesB_1: 1 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.chamadas.length = 0;

        t.MesaOffline.tocar(1, 'games1', 1);
        t.correrTimers();
        await assentar();

        const corpo = t.chamadas[0] ? t.chamadas[0].corpo : '';
        conferir('o toque vira POST', t.chamadas.length === 1);
        conferir('o lado tocado vai com o número', campoDoCorpo(corpo, 'games1') === '3');
        conferir('o lado NÃO tocado vai como -1', campoDoCorpo(corpo, 'games2') === '-1');
        conferir('os sets, que ninguém tocou, também', campoDoCorpo(corpo, 'sets1') === '-1'
            && campoDoCorpo(corpo, 'sets2') === '-1');
        conferir('e os pontos do tie-break também', campoDoCorpo(corpo, 'pontosTieBreak1') === '-1');
    }

    // 2. DOIS LADOS TOCADOS antes da entrega: os dois viajam com número.
    {
        const t = mesa({ tela: { gamesA_1: 2, gamesB_1: 1 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.chamadas.length = 0;

        t.MesaOffline.tocar(1, 'games1', 1);
        t.MesaOffline.tocar(1, 'games2', 1);
        t.correrTimers();
        await assentar();

        const corpo = t.chamadas[t.chamadas.length - 1].corpo;
        conferir('tocou nos dois, os dois vão',
            campoDoCorpo(corpo, 'games1') === '3' && campoDoCorpo(corpo, 'games2') === '2');
    }

    // 3. A IDADE DO TOQUE, e não o relógio do aparelho.
    //
    //    ⚠️ Ela é medida NA HORA DE ENTREGAR, e por isso cresce com a espera: é isso que faz o
    //    toque preso numa fila offline cair, do lado do servidor, no instante em que ELE
    //    ACONTECEU — e não no instante em que a rede voltou. Mandar o epoch do aparelho fazia a
    //    mesma conta com um relógio que erra: um celular adiantado carimbava a partida no
    //    futuro e travava o aparelho do vizinho por completo.
    {
        const t = mesa({});
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.chamadas.length = 0;

        // O toque acontece com a rede caída: ele fica na fila.
        t.derrubarARede(true);
        t.MesaOffline.tocar(1, 'games1', 1);
        t.correrTimers();
        await assentar();
        conferir('a idade do toque viaja', campoDoCorpo(t.chamadas[0].corpo, 'idadeMs') === '0');

        // Oito segundos depois a rede volta e a fila é entregue.
        t.avancarRelogio(8000);
        t.derrubarARede(false);
        t.aRedeVoltou();
        await assentar();

        const corpo = t.chamadas[t.chamadas.length - 1].corpo;
        conferir('e ela cresce com a espera', campoDoCorpo(corpo, 'idadeMs') === '8000');
        conferir('o lado tocado continua sendo só um', campoDoCorpo(corpo, 'games2') === '-1');
    }

    // 4. RECUSA NÃO É "SINCRONIZADO". O servidor responde 200 dizendo que já tem placar mais
    //    novo — a Mesa adota o dele, mas quem marcou precisa SABER que o toque não virou placar.
    {
        const t = mesa({});
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.responder(() => ({ aplicado: false, motivo: 'já existe um placar mais novo',
                             games1: 7, games2: 2, sets1: 0, sets2: 0, pontos1: 0, pontos2: 0 }));

        t.MesaOffline.tocar(1, 'games1', 1);
        t.correrTimers();
        await assentar();

        conferir('a tela adota o placar do servidor', t.elementos.gamesA_1.innerText === 7);
        conferir('e a tarja NÃO diz sincronizado', t.tarja().indexOf('Placar sincronizado') === -1);
        conferir('ela diz que o toque não valeu', t.tarja().length > 0);
    }

    // 5. O SUPER TIE-BREAK DA FINAL DE 2 SETS (22/11/2026, Wallau). 🗣️ "o mini tie-break da final
    //    de dois sets não tá aparecendo a contagem de um por um". No 1x1 em sets os games estão
    //    zerados, e a régua do 8x8 nunca acendia o bloco. O servidor diz por partida em que empate
    //    de sets ele acontece (`superTieBreak`, 0 = não decide assim — Services/SetsDoJogo).
    {
        const t = mesa({ tela: { setsA_1: 1, setsB_1: 1 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 6, partidas: [{ id: 1, games: 6, tieBreak: 0, superTieBreak: 1 }] });
        conferir('super tie-break: a contagem aparece no 1x1 em sets', t.elementos.tieBreak_1.hidden === false);
        conferir('e o atalho que marca o último GAME fica escondido (ali fecha o set)', t.elementos.tieBreakFechar_1.hidden === true);

        t.MesaOffline.tocar(1, 'pontos1', 1);
        conferir('o +1 conta o ponto', t.elementos.pontosA_1.innerText === 1);
    }
    {
        const t = mesa({ tela: { setsA_1: 1, setsB_1: 0 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 6, partidas: [{ id: 1, games: 6, tieBreak: 0, superTieBreak: 1 }] });
        conferir('fora do 1x1 a contagem não aparece', t.elementos.tieBreak_1.hidden === true);
    }

    // 6. O TIE-BREAK DO SET DE 6 (22/11/2026, Wallau): no até 6 com tie-break, o 6x6 abre a contagem
    //    (o 5x5 continua indo pro 7º game), e fechar marca o 7º game de quem venceu: 7x6.
    {
        const t = mesa({ tela: { gamesA_1: 6, gamesB_1: 6, pontosA_1: 7, pontosB_1: 5 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 6, partidas: [{ id: 1, games: 6, tieBreak: 7 }] });
        conferir('até 6: o 6x6 abre a contagem do tie-break', t.elementos.tieBreak_1.hidden === false);
        conferir('e o atalho de fechar aparece (7-5)', t.elementos.tieBreakFechar_1.hidden === false);
        t.MesaOffline.fecharTieBreak(1);
        conferir('fechar escreve 7x6', t.elementos.gamesA_1.innerText === 7 && t.elementos.gamesB_1.innerText === 6);
    }
    {
        const t = mesa({ tela: { gamesA_1: 5, gamesB_1: 5 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 6, partidas: [{ id: 1, games: 6, tieBreak: 7 }] });
        conferir('até 6: o 5x5 NÃO abre (vai pro 7º game)', t.elementos.tieBreak_1.hidden === true);
    }
    {
        const t = mesa({ tela: { gamesA_1: 8, gamesB_1: 8 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [{ id: 1, games: 9, tieBreak: 7 }] });
        conferir('até 9: o 8x8 continua abrindo', t.elementos.tieBreak_1.hidden === false);
    }

    // 7. TIE-BREAK NO 5x5 (25/11/2026, Treta: "um set até 6. Tie em 5:5"). Com `tieNaPenultima`, o
    //    até 6 para de estender: o 5x5 abre a contagem e fechar escreve 6x5.
    {
        const t = mesa({ tela: { gamesA_1: 5, gamesB_1: 5, pontosA_1: 7, pontosB_1: 5 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 6, tieNaPenultima: true, partidas: [{ id: 1, games: 6, tieBreak: 7 }] });
        conferir('tie no 5x5: o 5x5 abre a contagem', t.elementos.tieBreak_1.hidden === false);
        t.MesaOffline.fecharTieBreak(1);
        conferir('tie no 5x5: fechar escreve 6x5', t.elementos.gamesA_1.innerText === 6 && t.elementos.gamesB_1.innerText === 5);
    }

    // 8. TOQUE DADO ENQUANTO O ANTERIOR AINDA VIAJA (25/12/2026). A resposta do primeiro apagava da fila
    //    o placar que estava lá — que já era o do segundo. O 9x8 ficava na tela, o servidor com 8x8.
    {
        const t = mesa({ tela: { gamesA_1: 7, gamesB_1: 8 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.chamadas.length = 0;
        let responderOPrimeiro;
        t.responder(() => t.chamadas.length > 1 ? { aplicado: true }
            : new Promise((r) => { responderOPrimeiro = () => r({ aplicado: true }); }));

        t.MesaOffline.tocar(1, 'games1', 1);   // 8x8
        t.correrTimers();
        await assentar();
        t.MesaOffline.tocar(1, 'games1', 1);   // 9x8, com o 8x8 no ar
        t.correrTimers();
        responderOPrimeiro();
        await assentar(); await assentar();

        const ultimo = t.chamadas[t.chamadas.length - 1].corpo;
        conferir('o toque dado durante o envio também vai', t.chamadas.length === 2 && campoDoCorpo(ultimo, 'games1') === '9');
        conferir('e aí a fila está mesmo vazia', t.tarja() === 'Placar sincronizado');
    }

    // 9. E SE O PRIMEIRO FOR RECUSADO, a tela não volta pro número do servidor por cima do segundo.
    {
        const t = mesa({ tela: { gamesA_1: 3 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.chamadas.length = 0;
        let recusarOPrimeiro;
        t.responder(() => t.chamadas.length > 1 ? { aplicado: true }
            : new Promise((r) => { recusarOPrimeiro = () => r({ aplicado: false, motivo: 'já existe um placar mais novo', games1: 1, games2: 0, sets1: 0, sets2: 0 }); }));
        t.MesaOffline.tocar(1, 'games1', 1);
        t.correrTimers();
        await assentar();
        t.MesaOffline.tocar(1, 'games1', 1);
        recusarOPrimeiro();
        await assentar(); await assentar();
        conferir('a recusa do anterior não apaga o toque novo da tela', t.elementos.gamesA_1.innerText === 5);
    }

    // 10. FINALIZAR RECUSADO APARECE (25/12/2026). A recusa chegava como 200, o cartão saía da tela com
    //     "Placar sincronizado" e o jogo seguia ao vivo.
    {
        const evento = { preventDefault() { } };
        const t = mesa({ tela: { gamesA_1: 6, gamesB_1: 6 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.responder(() => ({ finalizada: false, motivo: 'o placar está empatado (6 x 6)' }));
        t.MesaOffline.finalizar(evento, 1);
        await assentar(); await assentar();
        conferir('recusado: o cartão fica na tela', !t.elementos.cartao_1.saiu);
        conferir('o botão volta a valer', t.elementos.btnFim_1.disabled === false);
        conferir('e a tarja diz o motivo', t.tarja().indexOf('empatado') !== -1);

        t.responder(() => ({ finalizada: true }));
        t.MesaOffline.finalizar(evento, 1);
        await assentar(); await assentar();
        conferir('aceito: o cartão sai', t.elementos.cartao_1.saiu === true);
        conferir('e a tarja fica verde', t.tarja() === 'Placar sincronizado');
    }

    // 11. RESPOSTA QUE NÃO É DO SERVIDOR DE PLACAR (a sessão venceu e veio a tela de entrar): nada foi
    //     finalizado, então nada sai da tela nem da fila.
    {
        const t = mesa({});
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.responder(() => Promise.reject(new Error('não é JSON')));
        t.MesaOffline.finalizar({ preventDefault() { } }, 1);
        await assentar(); await assentar();
        conferir('sem resposta de verdade, o cartão fica', !t.elementos.cartao_1.saiu);
        conferir('e o finalizar continua guardado', t.tarja().indexOf('1 mudança') !== -1);
    }

    // 12. O FINALIZAR ESPERA O PLACAR: com um toque novo na fila, ele não passa na frente.
    {
        const t = mesa({ tela: { gamesA_1: 8, gamesB_1: 8 } });
        t.MesaOffline.iniciar({ torneioId: 9, limiteGames: 9, partidas: [1] });
        t.chamadas.length = 0;
        let responderOPrimeiro;
        t.responder(() => t.chamadas.length > 1 ? { aplicado: true, finalizada: true }
            : new Promise((r) => { responderOPrimeiro = () => r({ aplicado: true }); }));
        t.MesaOffline.tocar(1, 'games2', -1);
        t.correrTimers();
        await assentar();
        t.MesaOffline.tocar(1, 'games1', 1);
        t.MesaOffline.finalizar({ preventDefault() { } }, 1);
        responderOPrimeiro();
        for (let i = 0; i < 4; i++) await assentar();
        conferir('placar, placar, finalizar — nessa ordem', t.chamadas.map((c) => c.url.split('/').pop()).join()
            === 'SincronizarPlacar,SincronizarPlacar,FinalizarPartida');
    }

    console.log('');
    console.log(falhas === 0 ? 'TUDO VERDE' : falhas + ' FALHA(S)');
    process.exit(falhas === 0 ? 0 : 1);
})();
