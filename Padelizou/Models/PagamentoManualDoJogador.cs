using System.ComponentModel.DataAnnotations.Schema;

namespace Padelizou.Models;

// "ESTE JOGADOR PAGOU" — a marca do organizador por PESSOA dentro de uma inscrição de dupla.
//
// 🗣️ Felipe, 11/11/2026: "temos que pôr o pago/não pago e cobrar para jogador
// individualmente também [...] porque normalmente a cobrança é individual".
//
// ⚠️ POR JOGADOR, E NÃO POR POSIÇÃO (1/2): trocar parceiro, aceitar convite e juntar
// inscrições mexem em Jogador1Id/Jogador2Id. Uma coluna "Jogador2Pago" passaria a marca de quem
// saiu pra quem entrou, calada. Aqui a marca fica com a pessoa — quem saiu da dupla deixa de
// contar porque a leitura só olha os dois jogadores ATUAIS.
//
// A chave composta (DuplaId, JogadorId) é o que segura o clique duplo no "Marcar pago": não há
// C# checando duplicata.
//
// Desde 26/12/2026 "a dupla pagou" também grava a marca, de quem não tinha acertado: as marcas mais o
// que entrou pelo app são a conta da inscrição (Services/ContaDaDupla), e `Dupla.Pago` é o resultado
// dela, que as consultas do banco (chaves, relatório, lembrete) leem.
[Table("PagamentoManualDoJogador")]
public class PagamentoManualDoJogador
{
    public int DuplaId { get; set; }
    public int JogadorId { get; set; }
    public DateTime MarcadoEm { get; set; } = DateTime.Now;

    [ForeignKey("DuplaId")]
    public virtual Dupla Dupla { get; set; } = null!;
}
