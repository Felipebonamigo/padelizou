using Padelizou.Models;

namespace Padelizou.ViewModels;

// A tela do avaliador: os grupos que ele avalia, e do grupo escolhido a fila de pedidos, quem
// já é credenciado e (pro admin) quem avalia.
public class PainelDosCredenciadosVM
{
    public List<GrupoDeCredenciados> Grupos { get; set; } = new();
    public GrupoDeCredenciados? Grupo { get; set; }
    public List<LinhaDeCredenciado> Pendentes { get; set; } = new();
    public List<LinhaDeCredenciado> Credenciados { get; set; } = new();
    public List<LinhaDeCredenciado> Avaliadores { get; set; } = new();
    public bool EhAdmin { get; set; }
    // Pro admin criar grupo: as categorias do catálogo.
    public List<(int Id, string Nome)> CategoriasPadrao { get; set; } = new();
}

public record LinhaDeCredenciado(int JogadorId, string Nome, string? Foto, DateTime Quando, string? Motivo);
