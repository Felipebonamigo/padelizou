namespace Padelizou.Models;

// CREDENCIADOS (Felipe, 10/12/2026 — ver CREDENCIADOS.md).
//
// Um grupo de jogadores avaliados um a um: quem decide quem entra é o AVALIADOR do grupo. Um
// torneio pode exigir, numa categoria, que só credenciados se inscrevam. O primeiro grupo é o
// "Credenciados da 2ª Masculina" — o avaliador confere se a pessoa é mesmo de 2ª.
//
// Genérico de propósito: um grupo por sexo e categoria, e outros podem nascer sem migration.
public class GrupoDeCredenciados
{
    public int Id { get; set; }
    public string Nome { get; set; } = null!;

    // A categoria do catálogo que este grupo cobre. É por ela que a caixa "só para
    // credenciados" aparece no torneio certo (entrega 1b). Nulo = ainda não amarrado.
    public int? CategoriaPadraoId { get; set; }
    public virtual padelizou.Models.CategoriaPadrao? CategoriaPadrao { get; set; }

    // Desligado não aceita pedido novo. Não apaga ninguém: desligar não é expulsar.
    public bool Ativo { get; set; } = true;
    public DateTime CriadoEm { get; set; } = DateTime.Now;
}

// Quem avalia um grupo. Vários por grupo; só o admin nomeia (Felipe: "apenas eu adiciono os
// avaliadores"). O admin, por sua vez, avalia em todo grupo sem precisar de linha aqui.
public class AvaliadorDosCredenciados
{
    public int GrupoId { get; set; }
    public virtual GrupoDeCredenciados Grupo { get; set; } = null!;

    public int JogadorId { get; set; }
    public virtual Jogador Jogador { get; set; } = null!;

    // "Quem te colocou aí?" — a primeira pergunta quando alguém reclama de acesso.
    public int? NomeadoPorId { get; set; }
    public DateTime NomeadoEm { get; set; }
}

// Uma pessoa num grupo. UMA linha por (grupo, jogador), reaproveitada a cada pedido novo — o
// índice único é o que segura o clique duplo no "Pedir credenciamento".
public class Credenciado
{
    public int Id { get; set; }

    public int GrupoId { get; set; }
    public virtual GrupoDeCredenciados Grupo { get; set; } = null!;

    public int JogadorId { get; set; }
    public virtual Jogador Jogador { get; set; } = null!;

    public string Situacao { get; set; } = SituacaoDoCredenciado.Pendente;

    public DateTime PedidoEm { get; set; } = DateTime.Now;

    public int? DecididoPorId { get; set; }
    public virtual Jogador? DecididoPor { get; set; }
    public DateTime? DecididoEm { get; set; }

    // Motivo da recusa ou da remoção, opcional. Vai pro aviso do jogador.
    public string? Motivo { get; set; }
}

public static class SituacaoDoCredenciado
{
    public const string Pendente = "Pendente";
    // Só esta conta como credenciado.
    public const string Aprovado = "Aprovado";
    public const string Recusado = "Recusado";
    // Era credenciado e o avaliador tirou. Permanente até ele remover (decisão 5).
    public const string Removido = "Removido";
}
