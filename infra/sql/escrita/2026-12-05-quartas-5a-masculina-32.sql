-- por quê: Felipe, 05/12/2026 — grupo D da 5ª Categoria Masculina da 3ª Etapa EPT (torneio 32).
-- Três duplas com 1 vitória; o saldo pôs Leonardo/Vicente (1120) em 1º e empatou Jonas/Fabiano (1112)
-- e Gilberto/Maickel (1256) em −1. A régua da época decidiu nos games a favor (16 × 15) e mandou
-- Gilberto/Maickel; a Mila (Er) apontou o confronto direto (Jonas/Fabiano 9 × 7), e o Felipe mandou
-- corrigir a régua (ConfrontoDiretoAntesDosGamesTests) e a chave de hoje.
-- O 2º do grupo D joga a Quartas 2 (jogo 1213, 06/12 08:50, Arena Nclass) contra Bruno/Matheus (1117).
-- Lido antes em produção (leitura/quartas-5a-masculina-32.sql): jogo Agendada, nenhum palpite.
-- Só troca se o jogo ainda estiver exatamente como foi lido; senão o UPDATE não pega nada e a
-- transação inteira é desfeita.
DO $$
DECLARE trocados int;
BEGIN
  UPDATE "Partida"
     SET "Dupla2Id" = 1112, "DuplaSacandoId" = NULL
   WHERE "Id" = 1213 AND "TorneioId" = 32 AND "Fase" = 'Quartas de Final'
     AND "Dupla1Id" = 1117 AND "Dupla2Id" = 1256 AND "Status" = 'Agendada';
  GET DIAGNOSTICS trocados = ROW_COUNT;
  IF trocados <> 1 THEN
    RAISE EXCEPTION 'esperava trocar 1 jogo e troquei %', trocados;
  END IF;
END $$;

SELECT p."Id", p."Fase", p."NumeroNaFase", p."Status", to_char(p."HorarioPrevisto", 'DD/MM HH24:MI') AS hora,
       p."NomeQuadra", p."Dupla1Id", p."Dupla2Id"
FROM "Partida" p WHERE p."Id" = 1213;
