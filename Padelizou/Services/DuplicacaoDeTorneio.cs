using System.Text.RegularExpressions;
using Padelizou.Models;

namespace Padelizou.Services;

// Duplicar torneio: o organizador que faz o mesmo torneio todo mês recriava tudo à mão —
// categorias, preços, formato, quadras. Um clique copia a ESTRUTURA e nada do que aconteceu.
//
// A decisão central mora nas duas listas abaixo: TODA propriedade do Torneio está em uma das
// duas, e um teste de reflexão recusa propriedade nova que não escolheu lado. Sem isso, o
// campo que alguém criar ano que vem entraria na cópia (ou ficaria de fora) em silêncio —
// e é assim que carimbo de aviso viaja pra edição nova e reenvia push, ou que uma
// configuração some entre edições sem ninguém decidir.
public static class DuplicacaoDeTorneio
{
    // O que É estrutura: viaja pra edição nova.
    public static readonly string[] Copiadas =
    {
        // O jeito do torneio
        nameof(Torneio.Formato),
        nameof(Torneio.FormatoUnico),
        nameof(Torneio.SetsFaseGrupos),
        nameof(Torneio.GamesFaseGrupos),
        nameof(Torneio.SetsFaseMataMata),
        nameof(Torneio.GamesFaseMataMata),
        nameof(Torneio.SetsFaseFinal),
        nameof(Torneio.GamesFaseFinal),
        // A regra própria da final é formato, como sets e games das outras fases: a 2ª edição
        // do mesmo torneio joga a decisão do mesmo jeito. Ver Torneio.GamesSoDaFinal.
        nameof(Torneio.SetsSoDaFinal),
        nameof(Torneio.GamesSoDaFinal),
        nameof(Torneio.PontosTieBreakSoDaFinal),
        nameof(Torneio.ContagemDeGames),
        nameof(Torneio.TieBreakNaPenultima),
        // Até quantos pontos vai o tie-break do 8x8, por fase: é formato, como sets e games —
        // a 2ª edição do mesmo torneio joga com a mesma regra de desempate.
        nameof(Torneio.PontosTieBreakGrupos),
        nameof(Torneio.PontosTieBreakMataMata),
        nameof(Torneio.PontosTieBreakFinal),
        nameof(Torneio.TamanhoGrupo),
        nameof(Torneio.ClassificadosPorGrupo),
        nameof(Torneio.DesempateAmericano),
        nameof(Torneio.PontuaNoRankingAmericano),

        // O @ de divulgação do evento: a 2ª etapa do circuito é anunciada no MESMO perfil. É
        // estrutura como o clube — e o oposto do `LinkDasFotos`, que é o álbum daquele fim de
        // semana e fica com a edição que passou.
        nameof(Torneio.InstagramDoOrganizador),

        // A camiseta de brinde e os tamanhos: a próxima etapa do circuito costuma ter a mesma.
        // A data limite NÃO (ver a outra lista) — é da etapa que passou.
        nameof(Torneio.OfereceCamiseta),
        nameof(Torneio.TamanhosDeCamiseta),

        // Onde e como acontece
        nameof(Torneio.ClubeId),
        nameof(Torneio.LocalTorneio),
        nameof(Torneio.QuantidadeQuadras),
        nameof(Torneio.TempoPrevistoPartidaMinutos),
        nameof(Torneio.OcultarQuemPalpitou),   // escolha do organizador sobre o palpitômetro
        // A duração por fase (19/11/2026, Services/DuracaoDaPartida) — é formato do torneio, como os sets.
        nameof(Torneio.TempoMataMataMinutos),
        nameof(Torneio.TempoSemifinalMinutos),
        nameof(Torneio.TempoFinalMinutos),
        // A folga pra atravessar a cidade viaja junto pelo mesmo motivo do clube e da
        // quantidade de quadras: a 2ª edição do torneio acontece nos mesmos lugares, e a
        // distância entre eles não mudou. Ver Services/SedesDoTorneio.
        nameof(Torneio.MinutosParaTrocarDeClube),
        // "Que a dupla jogue apenas um jogo no local externo" viaja junto pelo mesmo motivo da
        // folga acima: é uma combinação com o dono do lugar alugado, e a 2ª etapa do circuito
        // acontece no mesmo arranjo. Ver Services/SedesDoTorneio.
        nameof(Torneio.EvitarDoisJogosNaSedeExtra),
        nameof(Torneio.SemHorarioPrevisto),
        nameof(Torneio.HoraInicioDoDia),
        nameof(Torneio.HoraInicioDiasSeguintes),
        nameof(Torneio.HoraFimDoDia),

        // Dinheiro
        nameof(Torneio.PrecoInscricao),
        nameof(Torneio.PrecoSegundaInscricao),
        nameof(Torneio.FormaPagamento),
        nameof(Torneio.ModoComissao),
        nameof(Torneio.PagamentoObrigatorioNaInscricao),
        nameof(Torneio.ExcluirSeNaoPagar),
        nameof(Torneio.ChavePixOrganizador),
        nameof(Torneio.TaxaPorImpedimento),

        // Impedimentos
        nameof(Torneio.PermiteImpedimentos),
        nameof(Torneio.PermiteImpedimentoQuintaNoite),
        nameof(Torneio.PermiteImpedimentoSextaNoite),
        nameof(Torneio.PermiteImpedimentoSabadoManha),
        nameof(Torneio.PermiteImpedimentoSabadoTarde),

        // Quem pode entrar
        nameof(Torneio.RestricaoCategoria),
        nameof(Torneio.BloquearCategoriaInferior),
        nameof(Torneio.PermiteMultiplasCategorias),
        nameof(Torneio.LimiteDuplasTotal),
        nameof(Torneio.Restrito),
        // O time que tranca a inscrição segue pra próxima edição: quem faz o interno do time
        // em março faz o de abril pro mesmo time, e a etapa que nascesse ABERTA por omissão
        // seria descoberta com gente de fora já inscrita. ⚠️ Ao contrário da CHAVE logo acima
        // (que é sorteada de novo em TorneiosController.Duplicacao, porque a velha já circulou),
        // aqui não há nada a renovar: a camisa não vaza de uma edição pra outra.
        nameof(Torneio.TimeExclusivoId),
        // Torneio-festa (o Treta) é festa na próxima edição também.
        nameof(Torneio.ForaDoRanking),
        nameof(Torneio.ValidarPeloRankingRs),
        nameof(Torneio.Oculto),

        // Recursos ligados
        nameof(Torneio.UsaCheckIn),
        nameof(Torneio.UsaVotacaoDeMvp),
        // Onde o palpitômetro vale: é configuração do torneio, como os dois de cima. Quem
        // desligou (ou restringiu a um lado) numa etapa do circuito quer o mesmo na seguinte,
        // e é editável na gestão de qualquer forma. Ver Services/AlcanceDoPalpitometro.
        nameof(Torneio.PalpitometroEm),
        // Quem marca placar é jeito de operar o dia — quem abriu pros jogadores numa edição
        // quer o mesmo na seguinte, e é editável na gestão de qualquer forma.
        nameof(Torneio.QuemMarcaPlacar),

        // O grupo do WhatsApp costuma ser o mesmo entre edições — e é editável na gestão.
        nameof(Torneio.LinkGrupoWhatsApp),
    };

    // O que NÃO viaja: identidade, datas, carimbos e tudo que pertence à edição que já
    // aconteceu. Cada um é resolvido de propósito (novo valor, ou fica no padrão do modelo).
    public static readonly string[] NaoViajam =
    {
        nameof(Torneio.Id),                             // novo
        nameof(Torneio.Nome),                           // NomeParaEdicaoNova decide
        nameof(Torneio.Codigo),                         // sorteado de novo
        nameof(Torneio.Status),                         // nasce com inscrições FECHADAS
        nameof(Torneio.GestaoPadelizou),                // contrato POR torneio: o raiz liga de novo (e a cópia pode nascer por fora)
        nameof(Torneio.TorneioOrigemId),                // RaizDaSerie decide
        nameof(Torneio.ChaveAcesso),                    // torneio restrito ganha chave NOVA
        nameof(Torneio.ImagemCapa),                     // o ARQUIVO é copiado no controller

        // Datas são da edição — a nova ainda não tem nenhuma.
        nameof(Torneio.DataInicio),
        nameof(Torneio.DataFim),
        nameof(Torneio.PrazoPagamento),
        nameof(Torneio.PrevisaoEncerramentoInscricoes),
        nameof(Torneio.PrevisaoChaveamento),

        // Aprovação é POR torneio: a edição nova volta pra fila do admin.
        nameof(Torneio.AprovadoEm),
        nameof(Torneio.AprovadoPorId),

        // Carimbos de coisas que JÁ aconteceram — viajar reenviaria (ou calaria) avisos.
        nameof(Torneio.PerguntaDeNaoPagosEm),
        nameof(Torneio.AvisoDeMvpEnviadoEm),
        nameof(Torneio.LembreteDeMvpEnviadoEm),
        // ⚠️ Este é do tipo que CALA: herdado, a nova edição já nasceria "avisada" e o
        // "Novo torneio aberto" dela nunca sairia — o circuito que roda todo mês seria
        // anunciado uma vez só, na primeira edição, e ninguém descobriria por quê.
        nameof(Torneio.AvisoDeTorneioNovoEm),
        // ⚠️ Do MESMO tipo que o de cima — cala. Herdado, a edição nova nasceria "já avisada" e a
        // caixinha do Aprovar viria DESMARCADA na primeira liberação dela: as chaves sairiam e
        // ninguém receberia o "as chaves saíram". No circuito que repete toda etapa, só a
        // primeira edição avisaria.
        nameof(Torneio.ChavesAvisadasEm),
        nameof(Torneio.RankingAmericanoPagoEm),
        nameof(Torneio.TaxaExternoPagaEm),
        nameof(Torneio.TaxaExternoNegociadaEm),
        nameof(Torneio.TaxaExternoNegociadaObs),
        // ⚠️ Fiado NÃO se herda. Copiado, a edição nova nasceria com as chaves já liberadas —
        // e liberadas por uma dívida da edição PASSADA, que ninguém veria. A taxa desta edição
        // é dela, e a trava precisa valer de novo do zero.
        nameof(Torneio.TaxaExternoAdiadaEm),

        // Da edição que passou.
        nameof(Torneio.RecadoAosInscritos),
        // A faixa de cada dia tem DATA: a de 13/11 não diz nada sobre a edição de dezembro.
        nameof(Torneio.HorariosPorDia),
        nameof(Torneio.CamisetaEscolhaAte),
        nameof(Torneio.LinkDasFotos),
        nameof(Torneio.MotivoCancelamento),
        nameof(Torneio.CanceladoEm),
    };

    // A raiz da série: duplicar uma duplicata herda a origem DELA, então toda edição aponta
    // pro mesmo torneio-raiz e "todas as edições" é uma consulta só.
    public static int RaizDaSerie(Torneio original) => original.TorneioOrigemId ?? original.Id;

    // "Copa do Clube 2026" duplicada em janeiro é a "Copa do Clube 2027". Só troca o número que é
    // mesmo o ano da edição copiada: o "Torneio dos 2026 pontos" não muda de nome.
    public static string ComOAnoNovo(string nome, DateTime? dataDaOriginal, DateTime hoje) =>
        dataDaOriginal is { } data && data.Year < hoje.Year
            ? Regex.Replace(nome, $@"\b{data.Year}\b", hoje.Year.ToString())
            : nome;

    // O nome da edição nova. O nome original serve quando está livre (o caso comum: a edição
    // anterior já acabou, e NomeDoTorneio libera nome de torneio finalizado). Preso, ganha
    // um número — "Copa do Clube 2", "Copa do Clube 3" — até achar um livre.
    public static string NomeParaEdicaoNova(
        string nomeOriginal, IEnumerable<(string Nome, string? Status)> torneiosDoOrganizador)
    {
        var torneios = torneiosDoOrganizador.ToList();

        if (NomeDoTorneio.JaExisteEntre(torneios, nomeOriginal) == null) return nomeOriginal;

        for (int n = 2; n <= 99; n++)
        {
            var candidato = $"{nomeOriginal} {n}";
            if (NomeDoTorneio.JaExisteEntre(torneios, candidato) == null) return candidato;
        }

        // 98 torneios de pé com o mesmo nome não é um cenário — é um teste de estresse. Mas
        // devolver algo é melhor que estourar: o Create recusaria o repetido com a mensagem
        // de sempre.
        return nomeOriginal;
    }

    // A MESMA cópia, mas para PRÉ-PREENCHER O FORMULÁRIO de criação ("copiar configurações do
    // último torneio"). A diferença com o `CopiarConfiguracao` é de INTENÇÃO, e ela importa:
    //
    // · "Criar a próxima edição" (botão dentro do torneio) diz *este torneio de novo* — a
    //   edição entra na SÉRIE, e o ranking do circuito soma as duas.
    // · "Copiar configurações" (tela de criar) diz *um torneio novo, do meu jeito de sempre* —
    //   o nome vai ser outro, e somar isso num circuito juntaria dois eventos diferentes num
    //   ranking só. Por isso aqui a série NÃO é herdada.
    //
    // O nome também não vem: o campo fica em branco de propósito, porque é a primeira coisa
    // que a pessoa vai escrever — e um nome já preenchido é o jeito mais fácil de publicar
    // "Copa de Agosto" em setembro sem perceber.
    public static Torneio ParaOFormularioDeCriacao(Torneio original)
    {
        var novo = CopiarConfiguracao(original);
        novo.TorneioOrigemId = null;
        novo.Nome = "";
        return novo;
    }

    // A cópia em si, guiada pela lista — a lista É o comportamento, não uma documentação dele.
    public static Torneio CopiarConfiguracao(Torneio original)
    {
        var novo = new Torneio
        {
            Nome = original.Nome,   // provisório; quem decide é NomeParaEdicaoNova
            Codigo = "",            // provisório; quem decide é o controller
            Status = PortaDaInscricao.Fechada,
            TorneioOrigemId = RaizDaSerie(original),
        };

        foreach (var nome in Copiadas)
        {
            var propriedade = typeof(Torneio).GetProperty(nome)!;
            propriedade.SetValue(novo, propriedade.GetValue(original));
        }

        return novo;
    }
}
