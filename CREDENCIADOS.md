# Credenciados — design (rascunho para aprovação)

> Escrito em 10/12/2026. **Nada implementado ainda.** É `architectural` pela régua do
> CLAUDE.md: papel de acesso novo (Avaliador) + migration. Código só depois do "aprovado".

## O que é

Um grupo de jogadores **avaliados um a um**. Quem decide quem entra é o **Avaliador**. Um
torneio pode exigir, numa categoria, que só **Credenciados** se inscrevam. Os resultados
dessas categorias formam um **ranking separado**, o Ranking dos Credenciados.

Primeiro uso: a 2ª categoria. O avaliador confere se o jogador é mesmo de 2ª.

## Decisões do Felipe (10/12/2026)

1. **Genérico.** O modelo aceita vários grupos, mas no começo só existe o da 2ª.
2. **Na dupla, os dois precisam ser credenciados.** Se um credenciado convidar alguém que
   não é, o avaliador aceita ou recusa esse parceiro.
3. **Os dois caminhos de entrada:** o jogador pede, ou o avaliador adiciona direto. A busca
   para adicionar é a mesma de procurar parceiro no torneio.
4. **Conta nos dois lugares:** Padelímetro e ranking geral continuam iguais, e existe um
   ranking separado só dos credenciados.
5. **Permanente**, até o avaliador remover.
6. **Sem taxa** nesta primeira fase. Por isso não envolve dinheiro.
7. **Um ou mais avaliadores por grupo.** Só o Felipe nomeia. O Admin já tem o poder de
   avaliador em todo grupo.

## Modelo

| Tabela | Campos | Trava no banco |
|---|---|---|
| `GrupoDeCredenciados` | Id, Nome ("Credenciados da 2ª"), Ativo | — |
| `AvaliadorDosCredenciados` | GrupoId, JogadorId, NomeadoEm | PK composta (segura o clique duplo) |
| `Credenciado` | GrupoId, JogadorId, Situacao, PedidoEm, DecididoPorId, DecididoEm, Motivo | único (GrupoId, JogadorId) |
| `Categoria.CredenciamentoExigidoId` | int? → GrupoDeCredenciados | nulo = inscrição aberta |

Situações possíveis: `Pendente` · `Aprovado` · `Recusado` · `Removido`. Só `Aprovado`
conta como credenciado.

## Autorização (Regra 0)

- **Uma régua só:** `EhAvaliadorAsync(jogadorId, grupoId)`, que é avaliador do grupo **ou**
  Admin. Fica num serviço, e nenhuma tela reimplementa a checagem.
- Nomear e remover avaliador: só Admin.
- Aprovar, recusar, adicionar e remover credenciado: só avaliador daquele grupo.
- Pedir credenciamento: o próprio jogador, logado.
- Marcar a categoria como exigida: o organizador do torneio, pela régua que já existe
  (`EhOrganizadorAsync`). Ele **não** decide quem é credenciado.
- Todo POST: `[HttpPost]` + `[Authorize]` + a checagem acima, com teste de dono.

## Inscrição

A regra mora num serviço, `ValidacaoDeCredenciamento`, chamado nos dois lugares que
inscrevem gente: `DuplasController.Create` e `TrocarParceiro`. É o mesmo desenho do
`ValidacaoPeloRankingRs`, para a regra não existir em duas cópias.

| Caso | Resultado |
|---|---|
| Os dois aprovados | Inscrição normal |
| Quem se inscreve não é credenciado | Recusa, com o link "Pedir credenciamento" |
| Credenciado convida um parceiro que não é | ver pergunta A |
| Credenciado removido depois de inscrito | A inscrição já feita continua valendo. A checagem é só na hora de inscrever |

## Telas

1. **Painel do Avaliador:** fila de pendentes (aceitar/recusar com motivo opcional), lista de
   credenciados (remover) e "Adicionar jogador", que reaproveita `_BuscaOrganizador`.
2. **Perfil do jogador:** o selo "Credenciado da 2ª" e o botão "Pedir credenciamento".
3. **Admin:** grupos e avaliadores.
4. **Criar/Editar torneio:** em cada categoria, o select "Exigir credenciamento: nenhum /
   Credenciados da 2ª".
5. **Ranking dos Credenciados:** fase 2. Usa os pontos da Trilha B, contando só as
   categorias com `CredenciamentoExigidoId`, separado em masc/fem.
6. **Avisos:** push para o avaliador quando chega um pedido, e para o jogador quando ele é
   decidido.

## Fases

- **Fase 1:** tabelas, régua, painel do avaliador, pedido pelo perfil e filtro na
  inscrição.
- **Fase 2:** Ranking dos Credenciados. Só tem dado depois dos primeiros torneios.

## Perguntas em aberto

**A. Parceiro não credenciado convidado: o que acontece com a dupla enquanto o avaliador
não decide?**
- (a) **Sugestão:** a dupla não é criada. O parceiro vira um pedido `Pendente` e o
  credenciado recebe o aviso "seu parceiro precisa ser aprovado antes". Quando o avaliador
  aprova, os dois se inscrevem normalmente. Assim não existe vaga presa, não existe
  pagamento de dupla que pode ser recusada, e o sorteio não precisa esperar ninguém.
- (b) A dupla é criada como "aguardando avaliador" e ocupa a vaga. Se o pagamento vier antes
  e o avaliador recusar, vira estorno. Nesse caso entra dinheiro e o desenho cresce.

**B. Quando o avaliador aceita esse parceiro, ele fica credenciado de vez (decisão 5), ou o
aceite vale só para aquela inscrição?**
- **Sugestão:** fica credenciado de vez. O avaliador avalia o jogador, não a dupla.

**C. API de torneios:** o parceiro externo precisa saber que a categoria é restrita?
- **Sugestão:** não nesta fase. O contrato não muda.
