-- por quê: Felipe, 03/12/2026, chave do 32 publicada: "só verifique se o chaveamento e organização
-- estão ok". A grade real com ids (pra conferir numa réplica: ordem, quadra parada, impedimento,
-- pessoa em dois jogos) e o cruzamento congelado de cada categoria. Só leitura.
SELECT "Id", "Status" FROM "Torneio" WHERE "Id" = 32;

SELECT c."Id", c."CruzamentoDoMataMata" FROM "Categoria" c WHERE c."TorneioId" = 32 ORDER BY c."Id";

SELECT p."Id", p."CategoriaId", p."Fase", p."Dupla1Id", p."Dupla2Id",
       to_char(p."HorarioPrevisto", 'YYYY-MM-DD HH24:MI') AS hora, p."NomeQuadra", p."Status"
FROM "Partida" p WHERE p."TorneioId" = 32 ORDER BY p."Id";

SELECT r."CategoriaId", r."Fase", r."Numero", to_char(r."Horario", 'YYYY-MM-DD HH24:MI') AS hora, r."NomeQuadra"
FROM "ReservaDeHorario" r JOIN "Categoria" c ON c."Id" = r."CategoriaId"
WHERE c."TorneioId" = 32 ORDER BY r."Horario", r."CategoriaId";
