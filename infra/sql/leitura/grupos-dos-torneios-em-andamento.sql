-- por quê: Felipe, 06/12/2026 — antes de publicar a régua nova de desempate (confronto direto antes
-- dos games a favor quando sobram duas), conferir com os dados reais quais grupos de torneios em
-- andamento mudariam de ordem. Só ids e placares.
SELECT concat_ws(';', 'D', c."TorneioId", d."CategoriaId", d."Id", d."Grupo") AS linha
FROM "Dupla" d JOIN "Categoria" c ON c."Id" = d."CategoriaId" JOIN "Torneio" t ON t."Id" = c."TorneioId"
WHERE d."Grupo" IS NOT NULL AND t."Status" NOT IN ('Finalizado', 'Cancelado')
ORDER BY 1;

SELECT concat_ws(';', 'P', p."TorneioId", p."CategoriaId", p."Id", p."Fase", p."Dupla1Id", p."Dupla2Id",
       coalesce(p."GamesDupla1"::text, ''), coalesce(p."GamesDupla2"::text, ''),
       coalesce(p."SetsDupla1"::text, ''), coalesce(p."SetsDupla2"::text, ''), p."Status") AS linha
FROM "Partida" p JOIN "Torneio" t ON t."Id" = p."TorneioId"
WHERE p."Fase" LIKE 'Grupo%' AND t."Status" NOT IN ('Finalizado', 'Cancelado')
ORDER BY 1;

SELECT concat_ws(';', 'T', t."Id", t."Nome", t."Status") AS linha
FROM "Torneio" t
WHERE t."Status" NOT IN ('Finalizado', 'Cancelado')
  AND EXISTS (SELECT 1 FROM "Partida" p WHERE p."TorneioId" = t."Id" AND p."Fase" LIKE 'Grupo%')
ORDER BY 1;
