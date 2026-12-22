using Padelizou.Models;

namespace Padelizou.Services;

// "SEU PRÓXIMO PASSO" — o cartão que diz ao organizador o que fazer agora (22/12/2026).
// 🗣️ Felipe: *"a minha ideia é que futuramente as pessoas criem seus torneios sem precisar de mim"*.
//
// Um passo por vez, e só as pendências que atrapalham AQUELE passo.
//
// ⚠️ NÃO DECIDE REGRA NENHUMA: lê as que existem (PortaDaInscricao, AprovacaoDeChaves,
// ForaDoSorteio, PublicacaoDaChave…) e LEVA ao botão de verdade, no painel. O cartão não tem
// formulário próprio de propósito — uma segunda cópia do "Sortear" perderia as confirmações.
public static class ProximoPasso
{
    // Pra onde o toque leva. `Aba` = abre a aba do torneio e rola até `Rolar` (seletor CSS);
    // `Modal` = abre o modal; `Acao` = outra página.
    public sealed record Destino(string? Aba = null, string? Rolar = null, string? Modal = null,
        string? Controller = null, string? Acao = null, int? Id = null);

    public sealed record Botao(string Texto, string Icone, Destino Destino);

    // Destino nulo = só informa (não há o que apertar).
    public sealed record Pendencia(string Texto, string Icone, bool Urgente, string? Acao = null, Destino? Destino = null);

    // `Etapa` conta a partir de 1; maior que `Etapas.Count` = concluído.
    public sealed record Cartao(int Etapa, IReadOnlyList<string> Etapas, string Titulo, string Frase,
        IReadOnlyList<Botao> Acoes, string TituloDasPendencias, IReadOnlyList<Pendencia> Pendencias)
    {
        public bool Concluido => Etapa > Etapas.Count;
    }

    // O que o torneio sozinho não sabe dizer — quem monta é o TorneiosController.Details.
    public sealed record Fatos
    {
        public bool NuncaAbriu { get; init; }
        public bool PodeVerPagamento { get; init; }
        public bool PodeVerDinheiro { get; init; }
        public bool TaxaPendente { get; init; }
        public bool TaxaDevendo { get; init; }
        public int JogosQueNaoCabem { get; init; }
        public int JogosSemHorario { get; init; }
        public int JogosNoImpedimento { get; init; }
        public int PessoasEmDoisJogos { get; init; }
        public string? PorQueNaoFechaOAmericano { get; init; }
        public IReadOnlyCollection<InscricaoAmericana> Americanas { get; init; } = [];
        public IReadOnlyCollection<Partida> Partidas { get; init; } = [];
    }

    private const string Montar1 = "Montar o torneio", Receber = "Receber inscrições", Encerrar = "Encerrar as inscrições",
        Sortear = "Sortear", Liberar = "Conferir e liberar as chaves", Jogar = "Jogos e placares", Fim = "Encerramento";

    // Categoria com menos que isto não tem disputa: ou não sorteia, ou é um jogo só.
    private const int MinimoDeDuplas = 3;

    private static Destino Painel(string acao) => new(Aba: "#admin", Rolar: $"#admin form[action*='/{acao}']");

    public static Cartao? Montar(Torneio torneio, Fatos fatos, DateTime agora)
    {
        if (CancelamentoDoTorneio.EstaCancelado(torneio.Status)) return null;

        // No Americano as rodadas saem públicas no sorteio: não existe "conferir e liberar".
        IReadOnlyList<string> etapas = PublicacaoDaChave.SaiPublicaNaHora(torneio)
            ? [Montar1, Receber, Encerrar, Sortear, Jogar, Fim]
            : [Montar1, Receber, Encerrar, Sortear, Liberar, Jogar, Fim];
        int N(string etapa) => etapas.ToList().IndexOf(etapa) + 1;

        // Time não paga nem tem parceiro; chave direta repete quem já está em outra categoria.
        var categorias = torneio.Categorias.Where(c => !c.DeTimes && !c.ChaveDireta).ToList();
        var duplas = categorias.SelectMany(c => c.Duplas).Where(d => !d.EhTime && !d.EmListaDeEspera).ToList();
        bool individual = torneio.Formato == FormatoDoTorneio.Americano;
        int inscritos = individual ? fatos.Americanas.Count(i => !i.EmListaDeEspera) : duplas.Count;
        bool chavePublicada = AprovacaoDeChaves.ChavePublicada(torneio);

        var pendencias = new List<Pendencia>();

        void QuemNaoPagou()
        {
            if (!fatos.PodeVerPagamento || torneio.PrecoInscricao <= 0) return;
            int n = individual ? fatos.Americanas.Count(i => !i.EmListaDeEspera && !i.Pago) : duplas.Count(d => !d.Pago);
            if (n == 0) return;
            var quem = individual ? Plural(n, "jogador ainda não pagou", "jogadores ainda não pagaram")
                                  : Plural(n, "dupla ainda não pagou", "duplas ainda não pagaram");
            // O Americano individual não aparece na aba de pagamentos (ela lista duplas).
            pendencias.Add(new(quem, "cash-coin", false, individual ? "Ver quem" : "Cobrar",
                new(Aba: individual ? "#inscritos" : "#pagamentos")));
        }

        void TaxaEmAberto(bool aberta)
        {
            if (aberta && fatos.PodeVerDinheiro)
                pendencias.Add(new("A taxa do Padelizou está em aberto", "credit-card", true, "Ver a taxa",
                    new(Controller: "Torneios", Acao: "TaxaPlataforma", Id: torneio.Id)));
        }

        if (!chavePublicada && torneio.Status != AprovacaoDeChaves.Pendente && (torneio.Oculto || fatos.NuncaAbriu))
        {
            var rever = new Botao("Rever os dados", "pencil", new(Aba: "#admin", Rolar: "#editarTorneioForm"));
            return fatos.NuncaAbriu
                ? new(N(Montar1), etapas, "Confira os dados e abra as inscrições",
                    "Enquanto estiver fechado, ninguém consegue se inscrever."
                    + (torneio.Oculto ? " O torneio também está oculto: só você e a organização veem esta página." : ""),
                    [new("Abrir as inscrições", "unlock-fill", Painel("ReabrirInscricoes")),
                     rever],
                    "", [])
                : new(N(Montar1), etapas, "Confira os dados e publique",
                    "O torneio está oculto: quem receber o link ainda não consegue abrir.",
                    [new("Publicar o torneio", "megaphone-fill", Painel("AlternarVisibilidade")), rever], "", []);
        }

        if (PortaDaInscricao.EstaAberta(torneio))
        {
            bool chegouODia = torneio.PrevisaoEncerramentoInscricoes is DateTime previsto && previsto.Date <= agora.Date;

            QuemNaoPagou();
            int sozinhos = individual ? 0 : ForaDoSorteio.ComVagaEmAberto(duplas).Count;
            if (sozinhos > 0)
                pendencias.Add(new(Plural(sozinhos, "inscrito está sem parceiro", "inscritos estão sem parceiro"),
                    "person-plus", false, "Ver quem", new(Aba: "#inscritos")));
            if (torneio.Formato == FormatoDoTorneio.Padrao && CategoriasFracas(categorias) is { } fracas)
                pendencias.Add(new(fracas, "exclamation-triangle-fill", true, "Ver categorias",
                    new(Aba: "#admin", Rolar: "#categoriasDoTorneio")));
            if (torneio.AprovadoEm == null && PermissaoDeOrganizador.SeAnuncia(torneio))
                pendencias.Add(new("Ainda não está na lista de torneios: falta a aprovação do Padelizou. O link já funciona.",
                    "hourglass-split", false));

            var quantos = individual
                ? Plural(inscritos, "jogador inscrito", "jogadores inscritos")
                : Plural(inscritos, "dupla inscrita", "duplas inscritas");
            if (inscritos == 0) quantos = "Ninguém se inscreveu ainda";

            var compartilhar = new Botao("Compartilhar o torneio", "share-fill", new(Modal: "#modalConvidarPraOTorneio"));
            var encerrar = new Botao("Encerrar inscrições", "lock-fill", Painel("EncerrarInscricoes"));

            return chegouODia
                ? new(N(Encerrar), etapas, "Encerre as inscrições",
                    $"{quantos}. Chegou a data que você previu para encerrar.", [encerrar, compartilhar],
                    "Vale olhar antes", pendencias)
                : new(N(Receber), etapas, individual ? "Traga os jogadores" : "Traga as duplas",
                    torneio.PrevisaoEncerramentoInscricoes is DateTime dia
                        ? $"{quantos}. Você previu encerrar as inscrições em {dia:dd/MM}." : $"{quantos}.",
                    [compartilhar, encerrar], "Vale olhar", pendencias);
        }

        if (torneio.Status == PortaDaInscricao.Fechada)
        {
            if (fatos.JogosQueNaoCabem > 0)
                pendencias.Add(new(Plural(fatos.JogosQueNaoCabem, "jogo não cabe nos horários", "jogos não cabem nos horários"),
                    "clock-fill", true, "Ajustar horários", new(Controller: "Torneios", Acao: "Planejamento", Id: torneio.Id)));
            if (fatos.PorQueNaoFechaOAmericano != null)
                pendencias.Add(new($"Com {inscritos} jogadores o rodízio não fecha", "exclamation-triangle-fill", true,
                    "Ver por quê", Painel("GerarRodadasAmericano")));
            int naEspera = individual ? fatos.Americanas.Count(i => i.EmListaDeEspera)
                : ForaDoSorteio.Listar(categorias.SelectMany(c => c.Duplas)).Count;
            if (naEspera > 0)
                pendencias.Add(new(Plural(naEspera, "inscrição na lista de espera fica fora do sorteio",
                    "inscrições na lista de espera ficam fora do sorteio"), "person-x-fill", true, "Ver quem", new(Aba: "#inscritos")));
            // ⚠️ Sem parceiro ENTRA no sorteio (ver ForaDoSorteio): o risco é o W.O., não a porta.
            int sozinhos = individual ? 0 : ForaDoSorteio.ComVagaEmAberto(duplas).Count;
            if (sozinhos > 0)
                pendencias.Add(new(Plural(sozinhos, "inscrito entra sem parceiro e pode levar W.O.",
                    "inscritos entram sem parceiro e podem levar W.O."), "person-plus-fill", true, "Definir parceiro", new(Aba: "#inscritos")));
            TaxaEmAberto(fatos.TaxaPendente);
            QuemNaoPagou();

            var frase = fatos.TaxaPendente && !fatos.PodeVerDinheiro
                ? "Quem criou o torneio precisa acertar a taxa do Padelizou para liberar o sorteio."
                : PublicacaoDaChave.SaiPublicaNaHora(torneio)
                    ? "Neste formato as rodadas aparecem para todo mundo na hora em que você sortear."
                    : "Depois do sorteio, só a organização vê o resultado. Nada é publicado sem o seu ok.";
            // Com a taxa em aberto o painel troca o "Sortear" pelo bloco da taxa, que tem o
            // "Sortear agora, pagar depois".
            var destino = fatos.TaxaPendente ? Painel("AdiarTaxaExterno")
                : PublicacaoDaChave.SaiPublicaNaHora(torneio) ? Painel("GerarRodadasAmericano") : Painel("GerarChaves");

            return new(N(Sortear), etapas, PublicacaoDaChave.SaiPublicaNaHora(torneio) ? "Sorteie as rodadas" : "Sorteie os grupos",
                frase, [new("Ir para o sorteio", "diagram-3-fill", destino)], "Vale resolver antes de sortear", pendencias);
        }

        if (torneio.Status == AprovacaoDeChaves.Pendente)
        {
            var conferir = new Destino(Controller: "Torneios", Acao: "ConferirGrade", Id: torneio.Id);
            if (fatos.PessoasEmDoisJogos > 0)
                pendencias.Add(new(Plural(fatos.PessoasEmDoisJogos, "caso de jogador em dois jogos ao mesmo tempo",
                    "casos de jogador em dois jogos ao mesmo tempo"), "exclamation-triangle-fill", true, "Ver", conferir));
            if (fatos.JogosNoImpedimento > 0)
                pendencias.Add(new(Plural(fatos.JogosNoImpedimento, "jogo caiu no horário que a dupla pediu para evitar",
                    "jogos caíram no horário que a dupla pediu para evitar"), "calendar-x", true, "Ver", conferir));
            if (fatos.JogosSemHorario > 0)
                pendencias.Add(new(Plural(fatos.JogosSemHorario, "jogo ficou sem horário dentro do prazo",
                    "jogos ficaram sem horário dentro do prazo"), "clock-fill", true, "Ajustar horários",
                    new(Controller: "Torneios", Acao: "Planejamento", Id: torneio.Id)));
            TaxaEmAberto(fatos.TaxaDevendo);

            return new(N(Liberar), etapas, "Confira e libere as chaves",
                "Só a organização está vendo os jogos. Ao liberar, todo mundo vê e os jogadores podem ser avisados.",
                [new("Conferir os jogos", "eye-fill", new(Aba: "#jogosDoTorneio")),
                 new("Liberar as chaves", "check-circle-fill", Painel("AprovarChaves"))], "Vale olhar", pendencias);
        }

        if (torneio.Status == DivulgacaoDoTorneio.StatusFinalizado)
        {
            QuemNaoPagou();
            TaxaEmAberto(fatos.TaxaDevendo);
            bool temCampeao = CampeoesDoTorneio.TemCampeao(torneio);
            return new(etapas.Count + 1, etapas, "Torneio concluído",
                temCampeao ? "Todos os jogos terminaram e os campeões já aparecem na página." : "Todos os jogos terminaram.",
                [temCampeao
                    ? new("Compartilhar os campeões", "trophy-fill", new(Controller: "Cartoes", Acao: "Campeoes", Id: torneio.Id))
                    : new("Ver os jogos", "calendar-week", new(Aba: "#jogosDoTorneio")),
                 new("Criar a próxima edição", "copy", Painel("Duplicar"))], "Ficou em aberto", pendencias);
        }

        return DiaDeJogo();

        Cartao DiaDeJogo()
        {
            var aoVivo = fatos.Partidas.Where(p => p.Status == "AoVivo").ToList();
            var agendadas = fatos.Partidas.Where(p => p.Status == "Agendada").ToList();
            var jogos = new Destino(Aba: "#jogosDoTorneio", Rolar: "#jogosTabs");

            var problema = new Botao("Deu problema?", "life-preserver", new(Controller: "Torneios", Acao: "DeuProblema", Id: torneio.Id));

            // Torneio "por ordem" não promete hora: nele nada atrasa.
            var atrasados = torneio.SemHorarioPrevisto ? []
                : agendadas.Where(p => QuadraAtrasada.PassouDaHora(p, agora)).OrderBy(p => p.HorarioPrevisto).ToList();
            if (atrasados is [{ HorarioPrevisto: DateTime hora } so])
                pendencias.Add(new($"O jogo das {hora:HH:mm}{(string.IsNullOrWhiteSpace(so.NomeQuadra) ? "" : $" na {so.NomeQuadra}")} ainda não começou",
                    "alarm-fill", true, "Ver jogo", jogos));
            else if (atrasados.Count > 1)
                pendencias.Add(new($"{atrasados.Count} jogos passaram da hora e não começaram", "alarm-fill", true, "Ver jogos", jogos));

            // Só em torneio que transmite: quem nunca pôs link não quer ser cobrado disso.
            if (fatos.Partidas.Any(p => !string.IsNullOrWhiteSpace(p.LinkTransmissao)))
                foreach (var p in aoVivo.Where(p => string.IsNullOrWhiteSpace(p.LinkTransmissao)))
                    pendencias.Add(new(string.IsNullOrWhiteSpace(p.NomeQuadra)
                            ? "Um jogo ao vivo está sem link de transmissão" : $"A {p.NomeQuadra} está sem link de transmissão",
                        "youtube", false, "Colocar link", new(Controller: "Partidas", Acao: "ControlePlacar", Id: p.Id)));
            TaxaEmAberto(fatos.TaxaDevendo);

            bool naoComecou = aoVivo.Count == 0 && fatos.Partidas.All(p => p.Status == "Agendada");
            var primeiro = agendadas.Min(p => p.HorarioPrevisto);
            if (naoComecou && !torneio.SemHorarioPrevisto && primeiro > agora)
                return new(N(Jogar), etapas, "Tudo pronto para os jogos",
                    $"O primeiro jogo é dia {primeiro:dd/MM} às {primeiro:HH:mm}. No dia, comece os jogos e marque os placares na aba Jogos.",
                    [new("Ver os jogos", "calendar-week", jogos), problema], "Vale olhar", pendencias);

            return new(N(Jogar), etapas, "Marque os placares",
                aoVivo.Count + agendadas.Count == 0 ? "Todos os jogos marcados já terminaram."
                    : $"{Plural(aoVivo.Count, "jogo", "jogos")} em quadra e {agendadas.Count} {(agendadas.Count == 1 ? "marcado" : "marcados")} para jogar.",
                [new("Ir para os jogos", "play-circle-fill", jogos),
                 new("Abrir o telão", "tv", new(Controller: "Torneios", Acao: "Telao", Id: torneio.Id)), problema],
                "Precisa de você agora", pendencias);
        }
    }

    // Categoria sem ninguém fica calada: no começo das inscrições são todas, e o sorteio só pula.
    private static string? CategoriasFracas(IEnumerable<Categoria> categorias)
    {
        var fracas = categorias.Select(c => (c.Nome, Total: c.Duplas.Count(d => !d.EmListaDeEspera)))
            .Where(c => c.Total > 0 && c.Total < MinimoDeDuplas).ToList();
        return fracas.Count switch
        {
            0 => null,
            1 => $"A {fracas[0].Nome} tem só {Plural(fracas[0].Total, "dupla", "duplas")}",
            _ => $"{fracas.Count} categorias têm só 1 ou 2 duplas",
        };
    }

    private static string Plural(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";
}
