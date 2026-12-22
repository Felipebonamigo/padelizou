// A confirmação (wwwroot/js/confirmar.js) pergunta também quando o `data-confirmar` está no BOTÃO.
// Até 22/12/2026 só <form> e <a> eram ouvidos: o W.O. da tela do placar, o "Anular" do desafio e a
// varredura do push tinham o aviso no HTML e agiam sem perguntar.
const fs = require("fs"), path = require("path"), vm = require("vm"), assert = require("assert");
const fonte = fs.readFileSync(path.join(__dirname, "../../Padelizou/wwwroot/js/confirmar.js"), "utf8");

function rodar(naForm, noBotao, resposta) {
    const ouvintes = {}, perguntas = [], enviados = [];
    const form = {
        tagName: "FORM", dataset: naForm ? { confirmar: naForm } : {},
        closest(s) { return s === "form" || (s === "form[data-confirmar]" && naForm) ? form : null; },
        requestSubmit(b) { enviar(b || null); }
    };
    const botao = { tagName: "BUTTON", form, dataset: noBotao ? { confirmar: noBotao } : {} };
    function enviar(submitter) {
        let barrado = false;
        ouvintes.submit({ target: form, submitter, preventDefault() { barrado = true; } });
        if (!barrado) enviados.push(submitter);
    }
    vm.runInNewContext(fonte, {
        document: { addEventListener: (t, f) => { ouvintes[t] = f; }, getElementById: () => null },
        window: { confirm: t => { perguntas.push(t); return resposta; } }
    });
    enviar(botao);
    return { perguntas, enviados, botao };
}

let r = rodar(null, "W.O.?", false);
assert.deepStrictEqual(r.perguntas, ["W.O.?"], "botão com data-confirmar tem que perguntar");
assert.strictEqual(r.enviados.length, 0, "respondeu não: nada é enviado");

r = rodar(null, "W.O.?", true);
assert.strictEqual(r.perguntas.length, 1, "pergunta uma vez só");
assert.deepStrictEqual(r.enviados, [r.botao], "o botão vai junto: é o name/value dele que diz o que fazer");

r = rodar("Sortear?", null, true);
assert.deepStrictEqual(r.perguntas, ["Sortear?"]);
assert.strictEqual(r.enviados.length, 1);

r = rodar(null, null, true);
assert.strictEqual(r.perguntas.length, 0, "sem data-confirmar não pergunta");
assert.strictEqual(r.enviados.length, 1);
console.log("ok: confirmação");
