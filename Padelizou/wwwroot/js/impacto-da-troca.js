// O QUE ESTA TROCA FAZ COM O CONFERIR GRADE — mostrado no modal, antes do Trocar.
//
// 🗣️ Felipe, 10/09/2026: *"veja para avisar se o jogo q eu trocar altera algo do 'conferir grade',
// por exemplo, se vai atrapalhar o impedimento, restrição ou jogos seguidos"*.
//
// A conta é do servidor (Services/ImpactoDaTroca, a mesma régua do Conferir grade e do reparo).
// Aqui só se pergunta e se pinta. ⚠️ NÃO BLOQUEIA o botão de propósito: quem decide é o
// organizador — às vezes ele troca sabendo que piora, porque combinou com a dupla no telefone.
//
// 🕳️ 03/12/2026 — 🗣️ *"as vezes nao aparece nada e deveria, nessa de trocar horario"*. O
// js/jogos-ao-vivo-atualiza.js troca o MIOLO do #modalTrocarHorario de 20 em 20 segundos (a lista
// de candidatos envelhece). Este arquivo guardava o select e a caixa do aviso ao carregar a página
// — depois do primeiro tique eram nós soltos, e o select da tela não tinha ouvinte nenhum. Por isso
// tudo aqui é achado PELO ID NA HORA, e os ouvintes moram no `document`, que nenhum tique troca.
// Quem prende: Padelizou.Tests/js/conferir-impacto-da-troca.js.
(function () {
    "use strict";

    var CORES = {
        perigo: { classe: "alert-danger", icone: "bi-exclamation-octagon-fill" },
        atencao: { classe: "alert-warning", icone: "bi-exclamation-triangle-fill" },
        igual: { classe: "alert-secondary", icone: "bi-check2" },
        melhora: { classe: "alert-success", icone: "bi-stars" },
        previa: { classe: "alert-secondary", icone: "bi-hourglass-split" },
        impossivel: { classe: "alert-danger", icone: "bi-slash-circle" },
        falhou: { classe: "alert-warning", icone: "bi-wifi-off" },
    };

    // A última consulta manda: escolher rápido duas vezes não pode deixar a resposta velha na tela.
    var consulta = 0;

    function el(id) { return document.getElementById(id); }

    // Nome de jogador é digitado por gente: o texto da auditoria entra escapado, nunca como HTML.
    function escapar(texto) {
        return String(texto).replace(/&/g, "&amp;").replace(/</g, "&lt;")
            .replace(/>/g, "&gt;").replace(/"/g, "&quot;");
    }

    function esconder() {
        var aviso = el("trocaImpacto");
        if (!aviso) return;
        aviso.className = "alert py-2 px-3 mt-2 mb-0 small d-none";
        aviso.textContent = "";
    }

    // 🗣️ *"coloca a explicação do que piorou e por causa de quem"* — cada item é o texto do
    // Conferir grade, que já diz quem e onde.
    function lista(titulo, itens) {
        if (!itens || !itens.length) return "";
        return '<div class="mt-2 fw-semibold">' + titulo + '</div><ul class="mb-0 ps-3">'
            + itens.map(function (item) { return "<li>" + escapar(item) + "</li>"; }).join("")
            + "</ul>";
    }

    function mostrar(grau, texto, piorou, melhorou) {
        var aviso = el("trocaImpacto");
        if (!aviso) return;
        var cor = CORES[grau] || CORES.igual;
        aviso.className = "alert py-2 px-3 mt-2 mb-0 small " + cor.classe;
        aviso.innerHTML = '<i class="bi ' + cor.icone + '"></i> ' + escapar(texto)
            + lista("O que piora:", piorou)
            + lista("O que melhora:", melhorou);
    }

    function conferir() {
        var select = el("trocaJogoB");
        var jogoA = el("trocaJogoA");
        var meu = ++consulta;
        if (!select || !jogoA || !select.value || !jogoA.value) return esconder();

        var url = select.dataset.impactoUrl;
        if (!url) return esconder();

        mostrar("igual", "Conferindo o que muda…");

        var separador = url.indexOf("?") >= 0 ? "&" : "?";
        fetch(url + separador + "jogoA=" + encodeURIComponent(jogoA.value)
                  + "&jogoB=" + encodeURIComponent(select.value), { credentials: "same-origin" })
            .then(function (r) { return r.ok ? r.json() : Promise.reject(r.status); })
            .then(function (d) {
                if (meu !== consulta) return;              // chegou depois de outra escolha
                if (!d || !d.texto) return Promise.reject("vazio");
                mostrar(d.grau, d.texto, d.piorou, d.melhorou);
            })
            // ⚠️ FALHA APARECE. Até 03/12 a falha escondia a caixa — e a tela calada era
            // exatamente o "às vezes não aparece nada". Não é "tudo certo" falso: é "não sei".
            .catch(function () {
                if (meu === consulta)
                    mostrar("falhou", "Não consegui conferir o que muda agora. Escolha o jogo de novo "
                        + "pra tentar outra vez, ou confira depois no Conferir grade.");
            });
    }

    function doModal(evento) {
        return evento.target && evento.target.id === "modalTrocarHorario";
    }

    document.addEventListener("change", function (evento) {
        if (evento.target && evento.target.id === "trocaJogoB") conferir();
    });

    // Modal reaberto em outro jogo: a resposta do anterior não vale mais (e a que ainda está no
    // ar também não — por isso a consulta avança).
    document.addEventListener("show.bs.modal", function (evento) {
        if (!doModal(evento)) return;
        consulta++;
        esconder();
    });

    // E o modal que já abre com um jogo escolhido é conferido na hora, sem esperar um `change`.
    document.addEventListener("shown.bs.modal", function (evento) {
        if (doModal(evento)) conferir();
    });
})();
