-- por quê: Felipe, 06/12/2026 — a Quartas 3 da 5ª masculina (jogo 1203, torneio 32) foi posta à mão
-- no domingo 12:30 no Radar 1 por um impedimento de última hora. Conferir se ela cruza com outro
-- jogo dos mesmos jogadores, com a janela da quadra e com a semifinal que depende dela.
SELECT p."Id", p."Fase", p."Status", to_char(p."HorarioPrevisto", 'Dy DD/MM HH24:MI') AS hora,
       p."NomeQuadra", p."ClubeId", p."Dupla1Id", p."Dupla2Id"
FROM "Partida" p WHERE p."Id" = 1203;

SELECT "Nome", "ClubeId", "DisponivelDe", "DisponivelAte" FROM "Quadra" WHERE "TorneioId" = 32 AND "Nome" LIKE 'Radar%';

-- Todo jogo de domingo de qualquer um dos 4 jogadores (em qualquer categoria do torneio).
WITH pessoas AS (
  SELECT d."Jogador1Id" AS j FROM "Dupla" d WHERE d."Id" IN (1263, 1121)
  UNION SELECT d."Jogador2Id" FROM "Dupla" d WHERE d."Id" IN (1263, 1121)
)
SELECT p."Id", c."Nome" AS categoria, p."Fase", p."Status", to_char(p."HorarioPrevisto", 'Dy DD/MM HH24:MI') AS hora,
       p."NomeQuadra", jx."Nome" AS jogador
FROM "Partida" p JOIN "Categoria" c ON c."Id" = p."CategoriaId"
JOIN "Dupla" d ON d."Id" IN (p."Dupla1Id", p."Dupla2Id")
JOIN "Jogador" jx ON jx."Id" IN (d."Jogador1Id", d."Jogador2Id")
WHERE p."TorneioId" = 32 AND jx."Id" IN (SELECT j FROM pessoas)
  AND p."HorarioPrevisto" >= '2026-12-06' ORDER BY p."HorarioPrevisto";

-- Quem mais está no Radar 1 no domingo, e a semifinal da 5ª masculina (reservas).
SELECT p."Id", to_char(p."HorarioPrevisto", 'Dy DD/MM HH24:MI') AS hora, p."NomeQuadra", p."Fase"
FROM "Partida" p WHERE p."TorneioId" = 32 AND p."NomeQuadra" = 'Radar 1' AND p."HorarioPrevisto" >= '2026-12-06';
SELECT r."Fase", r."Numero", to_char(r."Horario", 'Dy DD/MM HH24:MI') AS hora, r."NomeQuadra"
FROM "ReservaDeHorario" r WHERE r."CategoriaId" = 133 ORDER BY r."Horario";
