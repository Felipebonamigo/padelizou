namespace Padelizou.ViewModels;

// O QUE A TELA DO LÁPIS MOSTRAVA QUANDO FOI ABERTA — volta junto com o salvar (25/12/2026).
//
// Sem isto o servidor não distingue "a pessoa escreveu 3 x 2" de "a tela é de dez minutos atrás,
// quando estava 3 x 2". Campo igual ao que a tela mostrava é campo que ninguém mexeu, e fica com o
// que está gravado. Status nulo = a tela não mandou nada (aba aberta antes deste deploy).
public class PlacarVisto
{
    public string? Status { get; set; }
    public int? Games1 { get; set; }
    public int? Games2 { get; set; }
    public int? Pontos1 { get; set; }
    public int? Pontos2 { get; set; }
    public int? Sacando { get; set; }
    public string? Quadra { get; set; }
    public string? Link { get; set; }
}
