using Padelizou.Models;

namespace Padelizou.Services;

// Quantos sets e quantos games vale CADA partida, conforme a fase em que ela é jogada.
//
// O torneio guarda três formatos desde sempre (grupos, mata-mata, final) e a tela de criação
// pergunta os três — mas ninguém lia: a Mesa de Controle tinha `limiteGames: 9` cravado no
// JavaScript. O organizador escolhia "4 games" no cadastro e a Mesa deixava marcar até 9,
// calada. Este é o único lugar que traduz fase → formato; se aparecer uma segunda cópia,
// volta o mesmo bug com outro número.
//
// A régua das fases:
//   • grupos e Americano  → o formato "geral" (é a maioria esmagadora dos jogos);
//   • Semifinal e Final   → o formato de decisão. Semifinal entra aqui de propósito: quem
//     escreve "as semis e a final são mais longas" está descrevendo as duas, e ninguém
//     configura uma semifinal com regra de oitavas;
//   • Final, quando o torneio configurou a regra PRÓPRIA dela (`GamesSoDaFinal > 0`) → esse
//     desvio ganha da linha acima, e só ele: a semifinal continua no formato de decisão;
//   • o resto do mata-mata (Primeira Rodada, Oitavas, Quartas) → o formato eliminatório.
public static class FormatoDaPartida
{
    public const int GamesPadrao = 9;
    public const int SetsPadrao = 1;

    // `Contagem` diz o que o número de Games significa: "Ate" (quem chegar primeiro) ou
    // "Soma" (joga-se esse total e acabou). Ver ContagemDeGamesDoTorneio.
    //
    // `PontosTieBreak` é o alvo da CONTAGEM DE PONTOS do 8x8 — 7, 10, ou zero pra desligado
    // (ver TieBreakDoJogo). Entra aqui, e não num segundo tradutor de fase, porque "até quantos
    // pontos vai o tie-break desta partida?" é a mesma pergunta que "até quantos games?": a
    // resposta sai da FASE, e este é o único lugar do projeto que traduz fase → formato.
    public record Formato(int Sets, int Games, string Contagem = ContagemDeGamesDoTorneio.Ate,
                          int PontosTieBreak = TieBreakDoJogo.Desligado,
                          // Ver Torneio.TieBreakNaPenultima: o limite par para de estender.
                          bool TieBreakNaPenultima = false)
    {
        public bool EhSoma => ContagemDeGamesDoTorneio.EhSoma(Contagem);
    }

    public static Formato De(Torneio? torneio, string? fase)
    {
        if (torneio == null) return new Formato(SetsPadrao, GamesPadrao);

        // A contagem é do TORNEIO inteiro: o número de games muda por fase, o significado
        // dele não. "Grupos na soma e final no até" seria uma regra por fase, e ninguém
        // pediu isso — quando pedirem, vira coluna por fase como Sets e Games já são.
        var contagem = ContagemDeGamesDoTorneio.Valido(torneio.ContagemDeGames);

        // A FINAL PODE TER REGRA PRÓPRIA (Felipe, 12/09/2026): decisão em 3 sets, ou com super
        // tie-break, enquanto as semifinais seguem curtas. Quem decide se existe desvio é o
        // GAMES da final — zero é "não configurado", a mesma leitura que o `Valido` logo abaixo
        // faz das colunas antigas, e é o que está gravado em todo torneio anterior a isto.
        //
        // ⚠️ Lido CRU, e não pelo `Formato` já validado: é o `Valido` que transforma zero em 9,
        // então perguntar depois dele nunca acharia uma final "não configurada".
        //
        // ⚠️ E a checagem é do games, não do sets nem do tie-break: zero no tie-break é um valor
        // que o organizador escolhe de propósito ("sem contagem"), e zero em sets sem zero em
        // games seria uma linha meio configurada. Um interruptor só. Ver Torneio.GamesSoDaFinal.
        if (fase == "Final" && torneio.GamesSoDaFinal > 0)
            return Valido(torneio.SetsSoDaFinal, torneio.GamesSoDaFinal, contagem, torneio.PontosTieBreakSoDaFinal)
                with { TieBreakNaPenultima = torneio.TieBreakNaPenultima };

        // Sem desvio, a final volta pro bloco das semis — que é como o torneio inteiro sempre
        // funcionou, e continua sendo o caso da esmagadora maioria.
        if (fase is "Semifinal" or "Final")
            return Valido(torneio.SetsFaseFinal, torneio.GamesFaseFinal, contagem, torneio.PontosTieBreakFinal)
                with { TieBreakNaPenultima = torneio.TieBreakNaPenultima };

        if (FasesTorneio.EhFaseDeGrupos(fase) || (fase?.StartsWith("Americano") ?? false))
            return Valido(torneio.SetsFaseGrupos, torneio.GamesFaseGrupos, contagem, torneio.PontosTieBreakGrupos)
                with { TieBreakNaPenultima = torneio.TieBreakNaPenultima };

        return Valido(torneio.SetsFaseMataMata, torneio.GamesFaseMataMata, contagem, torneio.PontosTieBreakMataMata)
                with { TieBreakNaPenultima = torneio.TieBreakNaPenultima };
    }

    // O formato de UM JOGO: o próprio, quando o organizador trocou na hora (Partida.GamesDoJogo),
    // ou o da fase dele. ⚠️ Quem tem o jogo em mãos chama ESTE, e não `De(torneio, partida.Fase)` —
    // senão a Mesa deixaria marcar até 6 numa final trocada pra set de 9 (FormatoDoJogoTests guarda
    // isso). Contagem ("até" ou "soma") continua sendo do torneio, como em toda fase.
    public static Formato De(Torneio? torneio, Partida? partida)
    {
        if (partida?.GamesDoJogo is int games && games > 0)
        {
            var contagem = torneio == null
                ? ContagemDeGamesDoTorneio.Ate
                : ContagemDeGamesDoTorneio.Valido(torneio.ContagemDeGames);
            return Valido(partida.SetsDoJogo ?? 0, games, contagem, partida.PontosTieBreakDoJogo ?? TieBreakDoJogo.Desligado)
                with { TieBreakNaPenultima = torneio?.TieBreakNaPenultima ?? false };
        }

        // A CATEGORIA COM REGRA PRÓPRIA (01/12/2026, Models/Categoria): o bloco da fase dela, quando o
        // organizador configurou — senão o torneio, como sempre. A categoria vem do próprio jogo
        // (Partida.Categoria tem AutoInclude no DbPadelContext) ou da lista do torneio.
        var categoria = partida?.Categoria
            ?? torneio?.Categorias.FirstOrDefault(c => partida != null && c.Id == partida.CategoriaId);
        if (categoria != null && DaCategoria(torneio, categoria, partida?.Fase) is { } proprio)
            return proprio;

        return De(torneio, partida?.Fase);
    }

    // Grupos (e Americano) → bloco de grupos; Final → bloco da final; o resto do mata-mata,
    // semifinal incluída → bloco de mata-mata. Nulo = o bloco não está configurado.
    private static Formato? DaCategoria(Torneio? torneio, Categoria categoria, string? fase)
    {
        var (sets, games, tieBreak) = fase == "Final"
            ? (categoria.SetsFinalProprio, categoria.GamesFinalProprio, categoria.PontosTieBreakFinalProprio)
            : FasesTorneio.EhFaseDeGrupos(fase) || (fase?.StartsWith("Americano") ?? false)
                ? (categoria.SetsGruposProprio, categoria.GamesGruposProprio, categoria.PontosTieBreakGruposProprio)
                : (categoria.SetsMataMataProprio, categoria.GamesMataMataProprio, categoria.PontosTieBreakMataMataProprio);

        if (games is not int g || g <= 0) return null;

        var contagem = torneio == null
            ? ContagemDeGamesDoTorneio.Ate
            : ContagemDeGamesDoTorneio.Valido(torneio.ContagemDeGames);
        return Valido(sets ?? 0, g, contagem, tieBreak ?? TieBreakDoJogo.Desligado)
            with { TieBreakNaPenultima = torneio?.TieBreakNaPenultima ?? false };
    }

    // Torneio antigo (ou criado por formulário incompleto) tem zero gravado nessas colunas.
    // Zero viraria uma Mesa onde não dá pra marcar nem um game — melhor cair no padrão do
    // que travar a quadra.
    private static Formato Valido(int sets, int games, string contagem, int pontosDoTieBreak) =>
        new(sets > 0 ? sets : SetsPadrao, games > 0 ? games : GamesPadrao, contagem,
            // Coluna negativa ou absurda cai em "desligado" — ver TieBreakDoJogo.AlvoValido.
            TieBreakDoJogo.AlvoValido(pontosDoTieBreak));

    // Até onde o placar pode ir NESTE momento — o limite não é um teto seco.
    //
    // A regra da quadra (Felipe, 05/08/2026): jogo até 4 que empata em 3x3 vai até 5; jogo
    // até 6 que empata em 5x5 vai até 7. É o "vencer por dois" do padel — empatou na
    // penúltima, joga o desempate.
    //
    // Já o jogo até 9 NÃO estende: 8x8 se resolve no tie-break, e o 9º game é ele. Quem
    // separa os dois casos é a PARIDADE: limite par pede desempate (o número ímpar de cima
    // é o game decisivo), limite ímpar já embute o desempate no próprio número.
    //
    // O teto sobe só DEPOIS de o empate acontecer. Sem essa condição, um jogo até 4 poderia
    // terminar 5x0 — e ninguém joga um quinto game numa partida decidida por 4x0.
    //
    // ⚠️ `tieBreakNaPenultima` (Torneio.TieBreakNaPenultima, 25/11/2026): ligado, o limite par
    // também NÃO estende — o empate a um game do fim vai pro tie-break e fecha no próprio limite
    // (até 6: 5x5 → 6x5). Obrigatório de propósito: sem valor padrão, quem chama decide.
    public static int TetoDeGames(int limite, int games1, int games2, bool tieBreakNaPenultima)
    {
        if (limite <= 1 || limite % 2 != 0 || tieBreakNaPenultima) return limite;

        bool empatouNaPenultima = games1 >= limite - 1 && games2 >= limite - 1;
        return empatouNaPenultima ? limite + 1 : limite;
    }

    // O placar já dá pra encerrar? Alguém chegou no número que vence — respeitando o
    // desempate: em 3x3 (jogo até 4) ninguém venceu ainda, apesar de o 3 ser "quase lá".
    public static bool PodeEncerrar(int limite, int games1, int games2, bool tieBreakNaPenultima)
    {
        int teto = TetoDeGames(limite, games1, games2, tieBreakNaPenultima);
        return games1 >= teto || games2 >= teto
            || (games1 >= limite && games1 > games2)
            || (games2 >= limite && games2 > games1);
    }

    // ── As duas perguntas acima, agora cientes da CONTAGEM ────────────────────────────────
    //
    // ⚠️ Na SOMA o teto é POR LADO, e é isso que a versão "até" não sabia fazer: numa soma de
    // 7 com o adversário em 3, eu só posso chegar a 4 — o meu teto depende do placar DELE. No
    // "até" o teto é simétrico (os dois miram o mesmo número), e foi por isso que um número só
    // bastou até aqui. Quem chama precisa pedir o teto de cada lado separadamente.

    // O máximo que ESTE lado pode marcar agora, dado o que o outro já tem.
    public static int TetoDoLado(Formato formato, int meusGames, int gamesDoOutro) =>
        formato.EhSoma
            ? Math.Max(0, formato.Games - gamesDoOutro)
            : TetoDeGames(formato.Games, meusGames, gamesDoOutro, formato.TieBreakNaPenultima);

    // Na soma o jogo fecha quando os games ACABAM (o total foi jogado), não quando alguém
    // chega num número — 5x2 e 4x3 fecham a mesma soma de 7. Já 6x0 numa soma de 7 ainda tem
    // um game pra jogar, e encerrar ali seria dar o jogo por acabado antes da hora.
    public static bool PodeEncerrar(Formato formato, int games1, int games2) =>
        formato.EhSoma
            ? games1 + games2 >= formato.Games
            : PodeEncerrar(formato.Games, games1, games2, formato.TieBreakNaPenultima);

    // Um placar inteiro ajustado ao formato. Existe pra Mesa, tela cheia e salvar-em-lote não
    // terem três versões da mesma conta — que é exatamente como o `limiteGames: 9` cravado no
    // JavaScript sobreviveu tanto tempo.
    //
    // ⚠️ Na soma os dois lados NÃO podem ser limitados pelo mesmo teto: 5x5 numa soma de 7
    // passaria, porque 5 "cabe" nos dois cálculos feitos em separado. O bolo é fixo — o
    // primeiro lado pega até o total e o segundo fica com o que sobrou.
    public static (int Games1, int Games2) PlacarValido(Formato formato, int games1, int games2)
    {
        games1 = Math.Max(0, games1);
        games2 = Math.Max(0, games2);

        if (formato.EhSoma)
        {
            int g1 = Math.Min(games1, formato.Games);
            return (g1, Math.Min(games2, formato.Games - g1));
        }

        int teto = TetoDeGames(formato.Games, games1, games2, formato.TieBreakNaPenultima);
        return (Math.Min(games1, teto), Math.Min(games2, teto));
    }
}
