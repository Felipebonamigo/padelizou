# DESAFIOS.md — a espec oficial dos Desafios

> Desenhada com o Felipe em 11/08/2026.
> Este arquivo é a fonte da verdade. Mudou a regra? Muda **AQUI** primeiro — e só depois no código.
>
> 🔓 **Aberto em 16/09/2026.** Até então nasceu fechado atrás de `Desafios__Habilitado` (só o
> admin do Padelizou enxergava — mesmo mecanismo do Bar, ver `Services/DesafiosSettings`). A chave
> continua existindo: `false` fecha o módulo inteiro de novo, incluindo o resumo semanal.

## A ideia numa frase

Uma **dupla** anuncia que quer jogar nesta semana, diz **onde** aceita e **contra que
categorias**; outra dupla clica em **Desafiar**; o jogo acontece; os dois lados confirmam o
placar; isso alimenta um **ranking próprio** de duplas e de jogadores.

## Por que existe

O Padelizou só sabia juntar gente por **evento**: torneio precisa de organizador, aula precisa
de professor, raquete livre precisa do clube abrir, grupo privado precisa você já ser da
panelinha. Não havia nada para quem **tem parceiro, quer jogar sábado e não sabe contra quem**
— que é o padel de 90% das semanas do ano.

Três efeitos pretendidos, nesta ordem de importância:

1. **Retenção entre torneios.** Hoje quem joga um torneio some por 30 dias.
2. **Quadra vazia.** Clube com `MarcacaoHorariosAtiva` ganha demanda de terça à noite — que é
   o que ele mais quer, e é a isca do plano do clube.
3. **Volume de dado medido.** Mais jogos por mês do que o calendário de torneios jamais dará.

## O que Desafio NÃO é (a fronteira com o que já existe)

Esta seção existe porque **regra duplicada é a origem dos bugs graves deste sistema**. Antes de
escrever qualquer coisa aqui, confira se não é uma das quatro abaixo:

| Já existe | O que é | Diferença |
|---|---|---|
| `AvisoJogo` ("Buscar jogo") | **Uma pessoa** avisa que vai jogar em tal clube e procura quem complete | Não tem dupla, não tem adversário definido, não tem placar nem ranking |
| `Parceiros` | Procura **parceiro** | Desafio pressupõe a dupla já formada |
| `RaqueteLivre` | Rodízio do **clube**, sem dupla fixa | Quem abre é o clube; não há confronto |
| `GrupoPrivado` / `JogoSemanal` | Panelinha fechada, ranking interno | Desafio é entre **desconhecidos**, e é essa a graça |

Desafio é a única coisa do sistema em que **duas duplas que não se conhecem marcam um jogo com
placar que vale ranking**.

---

## 1. O fluxo

```
[dupla A publica anúncio da semana]
        │  (o parceiro precisa confirmar por link — o anúncio fica em rascunho até lá)
        ▼
   MURAL  ── dupla B abre o cartão e escolhe categoria + clube + data/hora
        │       entre os que AQUELE anúncio aceita
        ▼
    Proposto ──48h sem resposta──▶ Expirado (some do mural; ninguém pontua)
        ├── Recusado
        └── Aceito ──▶ [qualquer um dos 4 lança o placar]
                          ├── a outra dupla CONFIRMA ─────▶ Confirmado  ✅ pontua
                          ├── 72h sem resposta ──────────▶ Confirmado  ✅ pontua
                          └── a outra dupla CONTESTA ────▶ Em disputa   ❌ ninguém pontua
```

**Não existe negociação dentro do sistema.** Contraproposta = recusar e mandar um desafio novo.
Um chat de negociação dobraria o tamanho da feature, e o WhatsApp já faz isso melhor do que
nós faríamos.

---

## 2. As regras duras

### 🤝 Duas formas de fechar a dupla

**① Escolher o parceiro na tela** (decisão do Felipe, 12/08/2026). O anúncio nasce **publicado**,
sem pedir licença — e o parceiro **pode sair da dupla**, o que tira o anúncio do mural.

> ⚠️ **O que sustenta essa regra é o AVISO, não o botão.** O anúncio é público e diz a categoria,
> os clubes e a semana em que aquela pessoa vai jogar. "Poder sair" só existe se ela souber que
> entrou: por isso o aviso vai por **WhatsApp** (pessoal + acionável + perde valor amanhã) e diz,
> na mesma frase, o que aconteceu **e** como desfazer.
>
> **`AceitaConvitesJogo` é respeitado** — quem desligou o interruptor não entra na lista de
> escolha. Não é regra nova: é o mesmo filtro que o Marcar Jogo e o Grupo já usam. Quem fechou
> essa porta não pode ser puxado por ela; para essa pessoa, sobra o link.
>
> `ParceiroConfirmouEm` distingue **escolhido** de **aceitou**. Sem essa coluna, a tela não teria
> como cobrar a coisa certa de cada lado — e ofereceria "sair da dupla" a quem já disse sim.

**② Mandar o link** (o caminho original, para quem ainda não sabe com quem vai jogar). O anúncio
fica **rascunho** e não aparece no mural até o parceiro entrar com a **própria conta** e aceitar.
Mesmo mecanismo do `Services/ConviteDeParceiro` (token de 32 bytes base64url, comparado em tempo
fixo). Quem entra por aqui já entra **confirmado**.

### 📅 O prazo — e expirar não mata nada junto

Três opções em "quando vocês querem jogar" (`Services/PrazoDoAnuncio`): **esta semana**, **semana
que vem** ou **até alguém aceitar**.

**"Até alguém aceitar"** (pedido do Felipe, 12/08/2026) grava `ValeAte` **nulo**: o anúncio não
vence no relógio. Quem o tira do mural é o **primeiro desafio aceito**, que o vira `Fechado`.
Existe porque a semana é um prazo bom para quem tem agenda e péssimo para quem só quer jogar
quando aparecer alguém — essa pessoa republicaria o mesmo anúncio todo domingo, ou desistiria na
segunda vez.

> ⚠️ **Coluna nulável cria uma armadilha em toda consulta**: `ValeAte >= agora` é **falso** para o
> anúncio sem prazo, e o defeito é mudo — o anúncio existe, publicado, e simplesmente não aparece.
> Toda pergunta de "ainda está de pé?" precisa do `ValeAte == null ||`. Um teste pegou isso.
>
> ⚠️ E o **jogo** ainda tem teto: 30 dias quando nenhum dos dois anúncios tem prazo
> (`SemanaDoDesafio.TetoSemPrazo`). "Aceito desafio quando aparecer" não é "aceito jogar em
> abril".

O anúncio com data vale até **domingo 23:59**. Renovar é um clique.

Duas travas, e nenhuma é detalhe:

- **`Expirado` é LIDO do relógio, nunca gravado.** É a lição literal de
  o antigo caderno de indicações (removido em 22/12/2026): um job que vira a chave à meia-noite e falha calado transforma
  anúncio vivo em anúncio morto sem ninguém saber.
- **Anúncio expirado NÃO cancela desafio já aceito.** Um desafio aceito na sexta para jogar na
  terça é compromisso entre quatro pessoas; ele sobrevive ao anúncio que o gerou. (A memória
  das *8 inscrições que sumiram* é sobre exatamente isto: perguntar **o que mais morre junto**
  antes de expirar qualquer coisa.)

### ✅ O silêncio confirma; a contestação para tudo

Exigir o "sim" do perdedor faria com que **sumir** fosse a jogada ótima: bastaria não responder
para congelar o ranking de quem te ganhou. Por isso 72h sem resposta confirmam sozinhas.

**Contestar, porém, zera os dois lados** e a linha vai para **`/Admin/DesafiosEmDisputa`**. Duas
duplas que discordam do placar são um problema humano; o sistema não escolhe um lado sozinho.

Nessa tela o admin tem duas saídas, e as duas exigem **justificativa escrita**:

- **Validar o placar** — o que estava lançado, ou corrigido ali mesmo. Fecha pelo
  `FechamentoDoDesafio`, o mesmo caminho do botão da outra dupla e do relógio: pontua, congela e
  move o cinturão.
- **Anular** — o jogo aconteceu, mas o placar não pôde ser estabelecido. Ninguém pontua.

> ⚠️ **`Anulado` não é `Cancelado`.** Cancelado é jogo que **não aconteceu** (alguém desmarcou);
> anulado é jogo que aconteceu e cujo placar não se estabeleceu. Misturar os dois faria o
> histórico do jogador dizer que ele furou um compromisso que na verdade ele jogou.
>
> ⚠️ **A justificativa é obrigatória e o que a dupla alegou não é apagado.** `MotivoDaDisputa`
> (o que ela disse) fica ao lado de `ResolucaoDaDisputa` + `ResolvidoPorId` (o que o admin
> decidiu, e quem). *"Por que meu placar virou 6x4?"* é a primeira pergunta que chega, e
> responder "o admin mudou" sem saber quem nem por quê é como se perde a confiança no ranking.
>
> ⚠️ **Só o que está `Em disputa` entra.** Desafio já confirmado não volta para a mesa por esta
> porta — reabrir jogo fechado é reescrever ranking sem ninguém ver.
>
> Os **quatro** envolvidos são avisados do desfecho, inclusive quem "ganhou" a disputa: decisão
> sobre briga que ninguém comunica é a próxima reclamação.
>
> A tela mora no **painel** (`/Admin`), e não em `/Desafios`, porque dentro de
> `admin.padelizou.com.br` o middleware serve só `/Admin` e `/Auth` — é a lição do `/Admin/Times`.

### 🚫 O anti-farm (obrigatório, não polimento)

O Americano já ensinou: *três amigos criavam um Americano, lançavam os placares que quisessem e
fabricavam ranking sem enfrentar ninguém de fora.* O Desafio tem o **mesmo furo, e maior** —
bastam quatro pessoas e nenhum organizador.

Três defesas, e as três precisam existir juntas:

1. **Desafio NÃO move o Padelímetro.** Trilha própria, exatamente como o Americano virou a
   Trilha C do `RANKING.md`. Um placar sem testemunha não pode mexer no número que decide em
   que categoria a pessoa pode se **inscrever**. Promover isso depois, com base histórica, é
   decisão do Felipe — mas não no dia 1.
2. **Confronto repetido vale menos.** Contra a **mesma dupla**, no mesmo mês: o 1º vale cheio,
   o 2º vale metade, o 3º em diante vale **só a presença**. Quatro amigos jogando entre si toda
   terça param de subir na terceira semana.
3. **Ponto só soma, nunca subtrai** — igual à trilha de pontos do `RANKING.md`. Perder não dói;
   farmar não paga.

### 👤 Privacidade

O cartão do mural mostra nome, apelido, categoria, cidade/clubes e retrospecto — sem foto.
**Nunca telefone, nunca Instagram** — nenhuma tela dos Desafios monta link de contato. O
WhatsApp só aparece como *canal de aviso* (dois avisos pessoais, ver §5), nunca na tela.

O mural inteiro exige login. Ele é uma lista de gente disponível com dia, hora e lugar: não é
material para o índice do Google.

**O que a Política de Privacidade promete (item 4, desde 16/09/2026)** — e que precisa
continuar verdade: o mural, o ranking e a linha do perfil só aparecem pra conta aberta;
quem é incluído numa dupla é avisado e pode sair; nenhuma tela mostra contato. Mudou uma
dessas, muda a política junto (`LancamentoDosDesafiosTests` segura o texto).

**Os dois interruptores das Preferências citam os Desafios pelo nome:** `AceitaConvitesJogo`
impede ser incluído numa dupla sem pedir, e `NotificarAvisoJogo` cala o resumo semanal. Um
rótulo que não diz o que o botão faz é botão que ninguém acha.

---

## 3. O ranking

### Pontuação de um desafio confirmado

| Situação | Pontos |
|---|---|
| Jogou (qualquer resultado) | **+1 de presença** |
| Venceu | **+10**, sempre |
| Perdeu | 0 (fica com a presença) |
| Não compareceu | 0, e leva o selo de falta |

> 🔌 **A expectativa saiu em 17/08/2026** (decisão do Felipe). Até ali a vitória valia entre 5 e
> 20 conforme o nível do adversário, lendo `Padelimetro.Expectativa`. Duas razões derrubaram isso,
> e as duas apontam para o mesmo lugar:
>
> - **O Padelímetro nasce só de torneio.** Quem nunca jogou um não tem número e caía no valor
>   neutro — ou seja, boa parte das duplas já pontuava pelo fixo, e as outras não. A mesma
>   vitória valia 9 para uns e 10 para outros por um motivo que a tela não mostrava.
> - **Ler o Padelímetro aqui reamarrava as duas trilhas** que esta espec tinha separado de
>   propósito. Agora o Desafio não lê **nem** escreve o nível de ninguém.
>
> Os 10 são exatamente o valor que já era o neutro: a escala do ranking não mudou, ele só parou
> de tratar duas vitórias iguais de forma diferente. Há teste travando isso, para que voltar a
> diferenciar seja uma decisão e não o efeito colateral de alguém "melhorar" a conta.

**Os pontos são gravados no desafio no momento do encerramento**, não recalculados na leitura —
mesmo padrão do `PrecoPorJogoCotado`. Sem isso, mexer na fórmula em novembro reescreveria o
ranking de agosto inteiro, em silêncio.

### Duas tabelas — e elas NUNCA se somam

- **Duplas** — o par fixo, identificado pela chave canônica `min(id)-max(id)`
  (`Services/ChaveDaDupla`). É a tabela com alma: *"os Loberos são 14-3 nesta temporada"*.
- **Jogadores** — os pontos que a pessoa fez com **qualquer** parceiro. Existe porque troca-se
  de parceiro o tempo todo.

⚠️ São recortes diferentes das **mesmas** partidas. Somar as duas conta a mesma pessoa duas
vezes — que foi exatamente o erro do Ranking Americano individual × duplas.

Colunas: `Pos · Dupla · Desafios · V · D · % · Pontos`. Filtros por **categoria** e por **clube**.

> ⚠️ **O filtro do ranking é por CLUBE, e não por cidade** — ao contrário do mural. A razão é o
> buraco da seção 8: `Clube.CidadeId` existe e nada preenche, então um filtro por cidade aqui
> devolveria tabela vazia sem dizer por quê. O mural filtra por cidade porque lê a cidade que as
> **pessoas** digitaram (via `CidadesSemRepetir`); o desafio guarda o **clube** onde foi jogado.
> Quando a coluna do clube for preenchida, o filtro por cidade vira uma linha a mais aqui.
>
> E o `<select>` de clube só oferece clubes que **já receberam desafio contado**: um filtro que só
> sabe esvaziar a tela ensina a pessoa a não usar filtro.

**Expira em 12 meses**, igual ao ranking anual: mata o "campeão eterno" e dá motivo para voltar
todo ano. O corte é lido do relógio em `RankingDeDesafios.QueContam` — o **mesmo** método que o
retrospecto do cartão do mural e a linha do perfil usam. Três leituras discordando sobre o
retrospecto da mesma dupla é como se deixa de acreditar nas três.

**Onde ele aparece:** tela própria em `/Desafios/Ranking`; um **cartão** no hub
`/Jogadores/Ranking` (não uma nona aba — a frase do topo daquela tela promete que tudo ali sai de
resultados de **torneio**, e o desafio não é isso); e uma **linha no perfil**
(`🥊 8 desafio(s) · 6 V · 75% · 71 pts`), que só existe quando a porta do módulo está aberta para
quem está olhando.

---

## 4. 🥊 O Cinturão

Em cada **categoria** existe **um dono do cinturão**. Quem vencer o dono num desafio **leva o
cinturão**.

> 🔒 **O recorte é a categoria, e não "categoria × cidade"** como esta espec dizia no primeiro
> desenho (decisão do Felipe, 11/08/2026). Dois motivos, e o segundo é o que manda:
>
> 1. `Clube.CidadeId` existe e nada preenche (seção 8) — o cinturão por cidade nasceria vazio ou
>    errado, calado.
> 2. **Densidade.** Com a base de hoje, um cinturão por categoria é o único recorte em que ele
>    troca de mão com alguma frequência. Cinturão que ninguém disputa é enfeite.
>
> Virar categoria × cidade depois é **uma coluna a mais**, não uma tabela nova.

Três regras que impedem o cinturão de morrer no primeiro mês:

- **O dono é obrigado a defender.** Recusou ou ignorou **3 desafios em 14 dias** → perde o
  cinturão para o **primeiro** que desafiou e não foi atendido ("o primeiro", e não "o melhor
  colocado": quem tentou antes esperou mais). Sem isso, ganhar e sumir seria a estratégia ótima.
- **Perder para qualquer um vale.** Nada de "só o top 10 desafia": o cinturão é a porta de
  entrada do jogador novo, não o clube fechado dos veteranos.
- **É da DUPLA, não do jogador.** Trocou de parceiro, começa de novo — é o que torna a dupla um
  personagem.

**Detalhes que a implementação fixou:**

- **O cinturão vago vai para o vencedor do primeiro desafio confirmado da categoria.** Sem isso
  ele nunca nasceria: não há dono para alguém tomar.
- **Cancelar um jogo já aceito NÃO conta** como fuga de defesa. A regra fala em *recusou ou
  ignorou*, e desmarcar tem motivo legítimo demais (chuva, lesão) para custar um cinturão.
- **Recusa de antes do reinado não conta.** Recusar quando não se tinha o cinturão é uma dupla
  qualquer dizendo que não pode jogar — sem esse corte, quem ganhasse hoje poderia perder amanhã
  por recusas de ontem.
- **O dono vê que está em risco antes de perder** (*"mais 1 e o cinturão passa adiante"*), lido
  do relógio. Regra que só aparece depois de executada vira *"o site tirou meu cinturão"*.
- **Uma tabela só** (`ReinadoNoCinturao`): o dono de hoje é a linha com `TerminouEm` nulo, e as
  demais são o histórico. Duas tabelas obrigariam toda troca a escrever nas duas.

⚠️ **Não lançar em cidade com menos de ~15 duplas ativas.** Cinturão com dois participantes é
piada, e piada em produção não volta atrás. Quem segura isso é `Desafios__Habilitado`.

## 4b. 🎾 A quadra do desafio

Desafio **aceito** num clube com `MarcacaoHorariosAtiva` mostra **"Reservar a quadra"**, que cai
no fluxo do `MarcarJogo` já no dia e no clube certos, com o rateio sugerido (*"o normal é cada
dupla pagar metade"*).

É só um atalho, de propósito: quem reserva, cobra e confirma continua sendo o `MarcarJogo` — nada
aqui inventa preço nem horário. É o gancho que faz o desafio encher a terça vazia do clube, e é
o argumento concreto da conversa comercial (seção 6).

---

## 5. Avisos

Um mural é uma máquina de spam esperando para ser ligada, e a cota de e-mail já estourou duas
vezes. A régua (`Services/AlcanceDoAviso`):

| Evento | Alcance | Por quê |
|---|---|---|
| Recebi um desafio | `AppEWhatsApp` | Pessoal, urgente (48h) e acionável — passa nos três critérios |
| Meu desafio foi aceito / recusado | `SoApp` | Acionável, mas não urgente |
| Placar lançado, preciso confirmar | `SoApp` | Idem |
| Subiu no ranking, ganhou/perdeu cinturão | `AppSemEmail` | Bilhete social puro |
| **"Nova dupla aberta na sua cidade"** | ❌ **não existe** | É broadcast — exatamente o que a Meta chama de spam e o que queimou o número |

**O mural é pull, não push.** A única exceção é o **resumo semanal** — implementado em
17/08/2026, em `Services/ResumoSemanalDoMural` (regras) e
`ResumoSemanalDeDesafiosBackgroundService` (varredura).

> 🔔 **Ele existe porque o pull tem um custo:** mural que ninguém abre é mural vazio, e dupla que
> anuncia e não é desafiada não anuncia de novo. O resumo é o que quebra esse empate — e por isso
> é **um** aviso, por semana, para uma lista **estreita**.
>
> **Quando:** quinta-feira, a partir das 9h. Perto o bastante do fim de semana para dar tempo de
> marcar; longe o bastante para as 48h da proposta caberem antes do sábado.
>
> **Quem recebe** — todas as condições, e cada uma tira alguém de uma lista de e-mail:
>
> - **Já usou os Desafios** (publicou, foi parceiro, ou esteve num desafio). É a linha que separa
>   retenção de divulgação: mandar para quem nunca entrou é o broadcast proibido acima, só que uma
>   vez por semana.
> - **Não está no mural agora.** Quem já anunciou não precisa ser convidado a anunciar — para ela
>   o aviso é ruído, e ruído ensina a ignorar o remetente.
> - **Há pelo menos 2 duplas** que ela poderia desafiar, fora as dela. "1 dupla aberta" gasta o
>   único empurrão da semana com um convite fraco; zero ensina a ignorar os próximos.
> - `NotificarAvisoJogo` ligado, conta não excluída, e não é pré-cadastro (sem login o aviso
>   levaria a uma porta que não abre).
>
> **Canal `SoApp`** (app + e-mail, sem WhatsApp): o e-mail se justifica porque a lista é curta e é
> gente que já usou — mas nada aqui é urgente, então o WhatsApp fica de fora.
>
> ⚠️ **O aviso não sai com o módulo fechado.** Enquanto `Desafios__Habilitado` for false, o mural
> responde 404 para jogador comum: o aviso levaria a uma tela que não abre, e aviso que leva a
> lugar nenhum queima a permissão de notificação. Mesma trava do `HorarioVagoBackgroundService`.
>
> ⚠️ **A marca do último envio é gravada ANTES do laço**, em `ConfiguracaoDoSistema`. Se o
> processo morrer no meio, o pior caso vira "alguns não receberam esta semana" em vez de "a base
> recebeu duas vezes" — e aviso repetido é o que faz a pessoa desligar a notificação, levando
> junto o que importa. Ficar no banco, e não só em memória, é o que impede um deploy numa quinta
> às 10h de reenviar para todo mundo.
>
>
> 💥 **As consultas ficam em `ConsultasDoResumoSemanal`, e têm teste de tradução.** A primeira
> versão pedia os ids com `SelectMany(d => new[] { d.DesafianteJogador1Id, ... })` — que o Npgsql
> **recusa** (*"The LINQ expression could not be translated"*). Como o resto da suíte roda em EF
> InMemory, que não traduz nada, o defeito passou por 5.083 testes verdes e só estouraria na
> primeira quinta-feira em produção — dentro de um `catch` que vira `LogError`. Ninguém receberia
> o resumo, para sempre, com a suíte verde. `TraducaoDasConsultasDoResumoSemanalTests` compila
> cada consulta contra um provedor Npgsql de verdade.
> **A cidade casa por `NomeDeCidade.Chave`**, não por igualdade de texto: "Gravataí", "GRAVATAI" e
> "Gravatai" são a mesma cidade, e comparar na lata faria o resumo dizer "nenhuma dupla" para quem
> digitou o nome com acento diferente do catálogo — com o defeito mudo, porque o aviso
> simplesmente não sairia.
---

## 6. Dinheiro

**O MVP não cobra nada do jogador.** Cobrar por desafio mataria o volume, e o volume é o
produto. O valor aparece em três lugares:

1. **Reserva de quadra** — desafio aceito num clube com `MarcacaoHorariosAtiva` mostra
   *"Reservar a quadra"* e cai no `MarcarJogo`, com rateio sugerido (cada dupla paga metade).
   Aí sim nasce `Pagamento`, com a comissão de jogo (10%).
2. **Argumento de venda do clube** — *"o Padelizou traz jogo para a sua terça vazia"* é
   concreto, e o preço do plano do clube ainda está em aberto.
3. **Ranking de desafios por clube** — *"o clube onde mais se joga desafio em Gravataí"*.
   Vaidade de dono de clube é ativo comercial.

---

## 7. Modelo de dados

```
AnuncioDeDesafio
  Id, Jogador1Id, Jogador2Id?, ConviteToken?,
  CriadoEm, ValeAte, Status, Observacao

AnuncioDesafioCategoria (AnuncioId, CategoriaPadraoId)   ← espelha JogadorCategoria
AnuncioDesafioCidade    (AnuncioId, CidadeId)            ← espelha JogadorCidade
AnuncioDesafioClube     (AnuncioId, ClubeId)             ← espelha JogadorClube

Desafio
  Id, AnuncioId?,
  DesafianteJ1Id, DesafianteJ2Id, DesafiadoJ1Id, DesafiadoJ2Id,
  CategoriaPadraoId, ClubeId?, DataHora, Formato,
  Status, PropostoEm, RespondidoEm,
  SetsDesafiante, SetsDesafiado, GamesDesafiante, GamesDesafiado,
  LancadoPorId, LancadoEm, ConfirmadoPorId, ConfirmadoEm,
  PontosDesafiante, PontosDesafiado
```

Três decisões que precisam sobreviver a quem ler o código daqui a seis meses:

**① A dupla do desafio NÃO é `Dupla`.** `Dupla` é casada com `Torneio`, `Categoria`,
`GrupoTorneio` e o motor de mata-mata. Reusá-la aqui criaria a segunda cópia de meia dúzia de
regras de torneio. O Desafio guarda os quatro `JogadorId` diretamente, e a identidade da dupla
para o ranking é a chave canônica de `Services/ChaveDaDupla`.

**② As preferências são COPIADAS para o anúncio, não lidas do perfil.** O formulário nasce
marcado com o que a pessoa já respondeu (`JogadorCategoria` / `JogadorCidade` /
`JogadorClube`), mas grava no anúncio. Lendo do perfil, alguém mudando as preferências na
quinta faria o anúncio publicado na segunda passar a dizer outra coisa — e receberia desafio
para categoria que não aceitou.

**③ O placar guarda os pontos já calculados.** Ver a seção 3.

---

## 8. Buracos conhecidos

**`Clube.CidadeId` existe e nada preenche.** Filtrar o mural por "clubes da minha cidade"
devolveria **lista vazia**, e o defeito seria mudo: a tela abre e não vem ninguém. Enquanto
essa coluna não for preenchida, o casamento por cidade é feito pela cidade **do jogador**
(texto livre, via `NomeDeCidade` / `CidadesSemRepetir`).

**Densidade.** Mural vazio é pior do que mural nenhum: a pessoa entra uma vez, não vê nada e
não volta. O lançamento é **por cidade**, começando por onde já há base (Gravataí / Porto
Alegre), e a tela vazia precisa dizer *"seja o primeiro — publique e mande o link pro grupo"*,
com link compartilhável do anúncio. Nunca um "nenhum resultado encontrado".

---

## 9. Fases

| Fase | O que entra | Estado |
|---|---|---|
| **1 — O mural** | Anúncio com convite do parceiro, mural filtrado, desafiar/aceitar/recusar, placar com dupla confirmação, avisos | ✅ **feita** (11/08/2026) |
| **2 — O ranking** | As duas tabelas, filtros, cartão no hub, linha no perfil | ✅ **feita** (11/08/2026) |
| **3 — O cinturão** | Cinturão por categoria, defesa obrigatória, selo no perfil e no mural, reserva de quadra | ✅ **feita** (11/08/2026) |

A fase 1 é útil sozinha — é a que responde *"contra quem eu jogo sábado?"*. O ranking é o que
faz voltar; o cinturão é o que vicia.

**Aberto ao público em 16/09/2026.** O que decide se o mural vive não é mais código: é uma
cidade com densidade suficiente pra ele não nascer vazio.

> **A pontuação e o anti-farm entraram já na fase 1**, e não aqui. O motivo é que o ponto é
> **congelado** na linha do desafio no fechamento: deixá-lo para a fase 2 faria o ranking nascer
> sem histórico nenhum, com todos os desafios anteriores valendo nulo. A fase 2 é, por isso, só
> leitura — nada nela calcula ponto.
