namespace Padelizou.Services;

// QUEM VÊ OS NOMES DE QUEM PALPITOU (05/12/2026). 🗣️ Felipe: *"No palpitômetro, para os jogadores,
// só vai mostrar quem votou em quem quando começar os jogos, antes disso, somente eu vejo"*.
//
// Antes do jogo começar: só o admin da plataforma (nem o organizador — "somente eu"). Depois: a
// regra que já existia — todo mundo, a não ser que o organizador tenha ligado "ocultar quem
// votou" (Torneio.OcultarQuemPalpitou), e aí só quem organiza. A contagem de votos e a barra não
// são nome de ninguém e continuam pra todos; o que se guarda é a lista de nomes.
public static class QuemVotouNoPalpitometro
{
    public static bool JogoJaComecou(string? status) => status != "Agendada";

    public static bool PodeVer(bool admin, string? statusDoJogo, bool ocultarDoTorneio, bool organiza)
    {
        if (admin) return true;
        if (!JogoJaComecou(statusDoJogo)) return false;
        return !ocultarDoTorneio || organiza;
    }
}
