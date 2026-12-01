using System.Globalization;

namespace Padelizou.Services;

// AS FAIXAS EM QUE UMA CATEGORIA PREFERE JOGAR (01/12/2026, Categoria.HorariosPreferidos).
// 🗣️ Felipe: *"tentar colocar esses jogos entre os horários"* — a categoria "de zoeira" (Professor
// e Aluno) com os jogos mais ou menos na hora que o organizador quer.
//
// O formato é texto na própria categoria — `yyyy-MM-ddTHH:mm/yyyy-MM-ddTHH:mm;...` — pelo motivo de
// Torneio.HorariosPorDia: tabela filha pediria um Include em cada leitura da grade. Quem transforma
// isto em restrição é ConcentracaoDeJogos.Da (a mesma porta do "pode jogar entre" da dupla).
public static class HorariosPreferidosDaCategoria
{
    private const string Formato = "yyyy-MM-dd'T'HH:mm";

    public static List<(DateTime Inicio, DateTime Fim)> Ler(string? texto)
    {
        var faixas = new List<(DateTime, DateTime)>();
        if (string.IsNullOrWhiteSpace(texto)) return faixas;

        foreach (var parte in texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var lados = parte.Split('/');
            // Faixa torta (texto mexido à mão, fim antes do início) é ignorada: preferência que não
            // se entende não pode virar "proibido em toda parte".
            if (lados.Length == 2
                && DateTime.TryParseExact(lados[0], Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var de)
                && DateTime.TryParseExact(lados[1], Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out var ate)
                && ate > de)
                faixas.Add((de, ate));
        }
        return faixas.OrderBy(f => f.Item1).ToList();
    }

    public static string? Escrever(IEnumerable<(DateTime Inicio, DateTime Fim)> faixas)
    {
        var validas = faixas.Where(f => f.Fim > f.Inicio).OrderBy(f => f.Inicio)
            .Select(f => $"{f.Inicio.ToString(Formato, CultureInfo.InvariantCulture)}/{f.Fim.ToString(Formato, CultureInfo.InvariantCulture)}")
            .ToList();
        return validas.Count == 0 ? null : string.Join(';', validas);
    }
}
