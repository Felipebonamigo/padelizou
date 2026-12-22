// O AVISO DO "TROCAR HORÁRIO", conferido contra um DOM falso no Node.
//
//     node Padelizou.Tests/js/conferir-impacto-da-troca.js
//
// ⚠️ O `dotnet test` NÃO enxerga este arquivo — quem roda é o CI, no passo que varre
// `Padelizou.Tests/js/conferir-*.js`, e ele reprova o build. Rode à mão antes de commitar.
//
// ── O QUE ELE GUARDA ──────────────────────────────────────────────────────────────────────
//
// 🗣️ Felipe, 03/12/2026, no torneio 32: *"as vezes nao aparece se melhora, ou piora ou nada"* e,
// insistindo, *"mas as vezes nao aparece nada e deveria, nessa de trocar horario"*.
//
// 🕳️ A CAUSA: o js/jogos-ao-vivo-atualiza.js troca o `innerHTML` do #modalTrocarHorario de 20 em
// 20 segundos (a lista de candidatos envelhece). O select e a caixa do aviso que este arquivo
// guardou ao carregar a página viravam nós SOLTOS — o select novo, que é o que a pessoa toca,
// não tinha ouvinte nenhum. Funcionava só nos primeiros 20 segundos da página: o "às vezes".
//
// ⚠️ O QUE MAIS ELE PRENDE:
//   1. O modal que ABRE com um jogo já escolhido é conferido na hora, sem esperar um `change`.
//   2. Falha de rede ou de servidor APARECE ("não consegui conferir") — a tela calada era
//      justamente o sintoma relatado.
//   3. O que piora e o que melhora vêm em lista, com o texto do Conferir grade (quem e onde),
//      e o texto é ESCAPADO: nome de jogador é digitado por gente.
//   4. A resposta velha não sobrescreve a nova.
const fs = require('fs');
const vm = require('vm');

const fonte = fs.readFileSync(process.argv[2] || 'Padelizou/wwwroot/js/impacto-da-troca.js', 'utf8');

// ── O DOM FALSO ───────────────────────────────────────────────────────────────────────────

class Elemento {
    constructor(doc, id, tag) {
        this.doc = doc; this.id = id; this.tagName = tag; this.value = '';
        this.dataset = {}; this.className = ''; this._texto = ''; this._html = '';
        this.ouvintes = {}; this.solto = false;
    }
    set textContent(v) { this._texto = String(v); this._html = String(v); }
    get textContent() { return this._texto; }
    set innerHTML(v) { this._html = String(v); this._texto = String(v).replace(/<[^>]*>/g, ''); }
    get innerHTML() { return this._html; }
    getAttribute(n) { return n === 'id' ? this.id : null; }
    addEventListener(tipo, fn) { (this.ouvintes[tipo] = this.ouvintes[tipo] || []).push(fn); }
    dispatchEvent(evento) {
        evento.target = evento.target || this;
        (this.ouvintes[evento.type] || []).forEach((fn) => fn.call(this, evento));
        // Borbulha até o document, mas só de quem ainda está na página.
        if (evento.bubbles && !this.solto) this.doc.disparar(evento);
    }
}

function novoDocumento() {
    const porId = {};
    const ouvintes = {};
    const doc = {
        readyState: 'complete',
        getElementById: (id) => porId[id] || null,
        addEventListener: (tipo, fn) => { (ouvintes[tipo] = ouvintes[tipo] || []).push(fn); },
        disparar: (evento) => (ouvintes[evento.type] || []).forEach((fn) => fn.call(doc, evento)),
        criar(id, tag) { const e = new Elemento(doc, id, tag); porId[id] = e; return e; },
        porId,
    };
    return doc;
}

// O conteúdo do modal, como o Razor entrega: o jogo A escondido, o select e a caixa do aviso.
function montarConteudo(doc) {
    const jogoA = doc.criar('trocaJogoA', 'INPUT');
    const select = doc.criar('trocaJogoB', 'SELECT');
    select.dataset.impactoUrl = '/Torneios/ImpactoDaTroca/32';
    const aviso = doc.criar('trocaImpacto', 'DIV');
    aviso.className = 'alert py-2 px-3 mt-2 mb-0 small d-none';
    return { jogoA, select, aviso };
}

// O que o js/jogos-ao-vivo-atualiza.js faz de 20 em 20 segundos: o modal fica, o miolo é outro.
function atualizarOModal(doc, antigo) {
    Object.values(antigo).forEach((e) => { e.solto = true; });
    return montarConteudo(doc);
}

function cenario(respostas) {
    const doc = novoDocumento();
    const modal = doc.criar('modalTrocarHorario', 'DIV');
    const conteudo = montarConteudo(doc);
    const pedidos = [];
    const fila = respostas.slice();
    const fetch = (url) => {
        pedidos.push(url);
        const r = fila.length ? fila.shift() : { ok: true, json: { grau: 'igual', texto: 'Nada muda no Conferir grade.' } };
        if (r.rede) return Promise.reject(new Error('rede'));
        return new Promise((ok) => setTimeout(() => ok({ ok: r.ok, json: () => Promise.resolve(r.json) }), r.atraso || 0));
    };
    const janela = { document: doc, fetch };
    vm.runInNewContext(fonte, { window: janela, document: doc, fetch, console });
    return { doc, modal, conteudo, pedidos };
}

function trocarPara(select, valor) {
    select.value = valor;
    select.dispatchEvent({ type: 'change', bubbles: true });
}

const esperar = (ms = 5) => new Promise((r) => setTimeout(r, ms));

let falhas = 0;
function conferir(nome, condicao, detalhe) {
    if (condicao) { console.log('  ok  ' + nome); return; }
    falhas++;
    console.log('FALHOU ' + nome + (detalhe ? '\n       ' + detalhe : ''));
}

(async () => {
    // 1. O caminho de sempre.
    {
        const { conteudo, pedidos } = cenario([{ ok: true, json: { grau: 'perigo', texto: 'piora: Impedimento (+1)' } }]);
        conteudo.jogoA.value = '101';
        trocarPara(conteudo.select, '202');
        await esperar();
        conferir('escolher um jogo pergunta ao servidor', pedidos.length === 1 && /jogoA=101/.test(pedidos[0]) && /jogoB=202/.test(pedidos[0]), JSON.stringify(pedidos));
        conferir('e mostra a resposta', /Impedimento/.test(conteudo.aviso.textContent) && !/d-none/.test(conteudo.aviso.className), conteudo.aviso.className + ' | ' + conteudo.aviso.textContent);
    }

    // 2. A CAUSA DO "ÀS VEZES": o miolo do modal foi trocado pela atualização automática.
    {
        const c = cenario([{ ok: true, json: { grau: 'atencao', texto: 'piora: Jogos seguidos (+1)' } }]);
        const novo = atualizarOModal(c.doc, c.conteudo);
        novo.jogoA.value = '101';
        trocarPara(novo.select, '202');
        await esperar();
        conferir('depois da atualização automática, escolher ainda pergunta ao servidor', c.pedidos.length === 1, 'pedidos: ' + c.pedidos.length);
        conferir('e a resposta aparece na caixa NOVA, que é a da tela', /Jogos seguidos/.test(novo.aviso.textContent), 'caixa nova: "' + novo.aviso.textContent + '"');
    }

    // 3. O modal que abre com o jogo já escolhido é conferido sem esperar o `change`.
    {
        const c = cenario([{ ok: true, json: { grau: 'melhora', texto: 'melhora: Impedimento (-1)' } }]);
        c.conteudo.jogoA.value = '101';
        c.conteudo.select.value = '202';
        c.modal.dispatchEvent({ type: 'shown.bs.modal', bubbles: true });
        await esperar();
        conferir('abrir o modal com um jogo escolhido já confere', c.pedidos.length === 1 && /Impedimento/.test(c.conteudo.aviso.textContent), 'pedidos: ' + c.pedidos.length + ' | "' + c.conteudo.aviso.textContent + '"');
    }

    // 4. Falha aparece — nunca a tela calada.
    for (const [nome, resposta] of [['servidor recusou', { ok: false }], ['rede caiu', { rede: true }]]) {
        const c = cenario([resposta]);
        c.conteudo.jogoA.value = '101';
        trocarPara(c.conteudo.select, '202');
        await esperar();
        conferir(nome + ': a tela diz que não conseguiu conferir', /n[ãa]o consegui conferir/i.test(c.conteudo.aviso.textContent) && !/d-none/.test(c.conteudo.aviso.className), c.conteudo.aviso.className + ' | "' + c.conteudo.aviso.textContent + '"');
    }

    // 5. Quem piora e quem melhora, em lista, escapado.
    {
        const c = cenario([{ ok: true, json: {
            grau: 'perigo', texto: 'piora: Impedimento (+1) · melhora: Jogos seguidos (-1)',
            piorou: ['Impedimento: Bruno <b>Batista</b> & Matheus joga 05/12 às 19:40, dentro do impedimento "Sábado à tarde".'],
            melhorou: ['Jogos seguidos: Ana Souza: Grupo A às 09:00 e de novo às 09:50.'],
        } }]);
        c.conteudo.jogoA.value = '101';
        trocarPara(c.conteudo.select, '202');
        await esperar();
        const html = c.conteudo.aviso.innerHTML;
        conferir('a lista diz quem piora e onde', /Bruno/.test(html) && /19:40/.test(html), html);
        conferir('e quem melhora', /Ana Souza/.test(html), html);
        conferir('o nome digitado é escapado', html.includes('&lt;b&gt;') && !html.includes('<b>Batista'), html);
    }

    // 6. Resposta velha não ganha da nova.
    {
        const c = cenario([
            { ok: true, atraso: 30, json: { grau: 'perigo', texto: 'VELHA' } },
            { ok: true, atraso: 0, json: { grau: 'igual', texto: 'NOVA' } },
        ]);
        c.conteudo.jogoA.value = '101';
        trocarPara(c.conteudo.select, '202');
        trocarPara(c.conteudo.select, '303');
        await esperar(50);
        conferir('a última escolha manda', /NOVA/.test(c.conteudo.aviso.textContent), '"' + c.conteudo.aviso.textContent + '"');
    }

    // 7. Sem escolha, nada a dizer.
    {
        const c = cenario([]);
        c.conteudo.jogoA.value = '101';
        trocarPara(c.conteudo.select, '');
        await esperar();
        conferir('voltar pro "Escolha o outro jogo..." esconde o aviso', c.pedidos.length === 0 && /d-none/.test(c.conteudo.aviso.className), c.conteudo.aviso.className);
    }

    if (falhas) { console.log('\n' + falhas + ' conferência(s) falharam.'); process.exit(1); }
    console.log('\nImpacto da troca: tudo certo.');
})();
