-- Jogos de grupo que terminaram com mais de um set guardado, por torneio: mudam de saldo se a conta somar todos os sets.
SELECT p."TorneioId" AS torneio, t."Status" AS status, count(1) AS jogos,
       min(p."PlacarDosSets") AS exemplo_menor, max(p."PlacarDosSets") AS exemplo_maior
FROM "Partida" p JOIN "Torneio" t ON t."Id" = p."TorneioId"
WHERE (p."Fase" LIKE 'Grupo %' OR p."Fase" = 'Fase de Grupos') AND p."PlacarDosSets" LIKE '% %'
GROUP BY p."TorneioId", t."Status" ORDER BY p."TorneioId";
-- Jogos com sets marcados sem o placar de cada set (jeito antigo): nesses so existe o ultimo.
SELECT p."TorneioId" AS torneio, count(1) AS jogos
FROM "Partida" p WHERE (p."Fase" LIKE 'Grupo %' OR p."Fase" = 'Fase de Grupos') AND p."PlacarDosSets" IS NULL
  AND coalesce(p."SetsDupla1", 0) + coalesce(p."SetsDupla2", 0) > 1
GROUP BY p."TorneioId" ORDER BY p."TorneioId";
