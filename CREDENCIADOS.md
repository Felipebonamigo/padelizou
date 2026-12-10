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

Um jogador **pode jogar** a categoria quando é credenciado `Aprovado` **ou** quando tem
liberação "só neste torneio" para ela.

| Caso | Resultado |
|---|---|
| Os dois podem jogar | Inscrição normal |
| Alguém da dupla não pode (quem convida ou quem é convidado) | A dupla **é criada e ocupa a vaga**, marcada "aguardando avaliador". Nasce uma pendência para cada jogador que não pode, e o avaliador recebe push |
| Avaliador **aceita** | Abre a pergunta: **"Credenciar de vez"** (vira `Credenciado Aprovado`) ou **"Só neste torneio"** (vira liberação daquela categoria). Em qualquer das duas, a dupla sai de "aguardando" |
| Avaliador **recusa** | Ver pergunta E |
| Credenciado removido depois de inscrito | A inscrição já feita continua valendo. A checagem é só na hora de inscrever |

Tabela a mais: `PendenciaDeCredenciamento` (DuplaId, CategoriaId, JogadorId, Situacao
`Pendente`/`CredenciadoDeVez`/`SoNesteTorneio`/`Recusado`, DecididoPorId, DecididoEm,
Motivo). A liberação "só neste torneio" **é** a linha `SoNesteTorneio`, então não precisa de
outra tabela.

### Dinheiro (decisão A = b, dupla ocupa a vaga)

Para a dupla poder ocupar a vaga **sem** abrir a porta do estorno:

- **A cobrança só é gerada depois do aceite.** Enquanto houver pendência, a dupla não vê o
  botão de pagar, e o prazo de pagamento e o `ExcluirSeNaoPagar` não correm contra ela.
- Recusa antes do pagamento não tem o que devolver. Fica longe de `ESTORNO.md`/`RECEBIMENTO.md`.
- Pagamento manual (organizador marca "pago" na mão) segue igual. É responsabilidade dele.

### Sorteio

Com pendência aberta, o **Sortear chaves daquela categoria fica bloqueado** e diz quantas
duplas estão esperando o avaliador. Sem isso, uma dupla poderia entrar na chave e depois ser
recusada.

## Onde o organizador liga (decisão C)

Em **Gerenciar torneio** (Criar/Editar), a opção **"2ª categoria só para credenciados"**
aparece **somente se o torneio tiver uma 2ª categoria**. Quem reconhece a 2ª é o mesmo
palpite de nome que o Ranking RS já usa (`CategoriaDoRankingRs.Adivinhar` → 2ª Masc/2ª Fem).
O valor é gravado em cada categoria (`Categoria.CredenciamentoExigidoId`), então o modelo
continua genérico.

A API de torneios **não muda** nesta fase.

## Telas

1. **Painel do Avaliador:** fila de pendentes, pedidos do perfil e de inscrição (aceitar com a
   pergunta "de vez ou só neste torneio", recusar com motivo opcional), lista de
   credenciados (remover) e "Adicionar jogador", que reaproveita `_BuscaOrganizador`.
2. **Perfil do jogador:** o selo "Credenciado da 2ª" e o botão "Pedir credenciamento".
3. **Admin:** grupos e avaliadores.
4. **Gerenciar torneio:** a caixa "2ª categoria só para credenciados" (ver acima).
5. **Ranking dos Credenciados:** fase 2. Usa os pontos da Trilha B, contando só as
   categorias com `CredenciamentoExigidoId`, separado em masc/fem.
6. **Avisos:** push para o avaliador quando chega um pedido, e para o jogador quando ele é
   decidido.

## Fases

- **Fase 1:** tabelas, régua, painel do avaliador, pedido pelo perfil e filtro na
  inscrição.
- **Fase 2:** Ranking dos Credenciados. Só tem dado depois dos primeiros torneios.

## Decisões da 2ª rodada (10/12/2026)

- **A = (b):** a dupla com jogador não credenciado é criada e ocupa a vaga.
- **B:** ao aceitar, o avaliador escolhe entre "credenciar de vez" e "só neste torneio".
- **C:** a opção fica em Gerenciar torneio e só aparece se houver 2ª categoria.

## Perguntas em aberto

**D. Cobrança segurada até o aceite** (ver "Dinheiro"). Sugestão: sim. É o que mantém a
decisão A sem estorno.

**E. Avaliador recusa: o que acontece com a dupla?**
- Sugestão: **sai só o jogador recusado**. A dupla fica incompleta, com a vaga mantida, e o
  outro recebe aviso para escolher outro parceiro. Se o recusado for quem criou a dupla, ela
  é desfeita.

**F. Mesma regra para os dois lados?** Sugestão: sim. Não importa se o não credenciado é
quem convida ou quem é convidado: vira pendência, com uma regra só. A fila do avaliador
pode ter pedidos de gente que claramente não é de 2ª, e ele recusa.

**G. Sorteio bloqueado com pendência aberta.** Sugestão: sim.

**H. Um grupo só para 2ª Masc e 2ª Fem** ("Credenciados da 2ª"), com o ranking separado
por sexo? Ou dois grupos? Sugestão: um grupo.
