namespace Padelizou.Services;

// CÉLULA DE PLANILHA É TEXTO (25/12/2026). O Excel e o Google Planilhas leem como CONTA a célula
// que começa com = + - @ — e nome, time e recado são digitados por gente. O apóstrofo na frente é
// o jeito da própria planilha de dizer "isto é texto".
//
// Vale pros três CSV do site: a lista de duplas, a de jogos e o extrato.
public static class CelulaDePlanilha
{
    // Um "-" sozinho é a célula "não se aplica" das nossas planilhas: não é conta nenhuma.
    public static string ComoTexto(string valor) =>
        valor.Length > 1 && valor[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + valor : valor;
}
