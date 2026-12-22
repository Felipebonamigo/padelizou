-- por quê: Felipe, 02/12/2026: no torneio 32 os jogos de grupo foram pro domingo 08:00 com o
-- sábado 22:10 e 23:00 vazios. Ver as restrições de cada dupla dos jogos de grupo do domingo.
WITH dom AS (
  SELECT p."Id" AS partida, to_char(p."HorarioPrevisto", 'Dy HH24:MI') AS hora, c."Nome" AS categoria,
         p."Fase", unnest(ARRAY[p."Dupla1Id", p."Dupla2Id"]) AS dupla
  FROM "Partida" p JOIN "Categoria" c ON c."Id" = p."CategoriaId"
  WHERE p."TorneioId" = 32 AND p."HorarioPrevisto" >= '2026-12-06'
)
SELECT dom.hora, dom.categoria, dom."Fase", d."Id" AS dupla,
       j1."Nome" AS jogador1, j2."Nome" AS jogador2,
       d."ImpedimentoSextaNoite" AS imp_sex_noite, d."ImpedimentoSabadoManha" AS imp_sab_manha,
       d."ImpedimentoSabadoTarde" AS imp_sab_tarde, d."ConcentrarJogosEm" AS concentrar,
       (SELECT string_agg(c2."Nome", ', ') FROM "Dupla" d2 JOIN "Categoria" c2 ON c2."Id" = d2."CategoriaId"
         WHERE c2."TorneioId" = 32 AND d2."Id" <> d."Id"
           AND (d2."Jogador1Id" IN (d."Jogador1Id", d."Jogador2Id") OR d2."Jogador2Id" IN (d."Jogador1Id", d."Jogador2Id"))) AS outra_categoria,
       (SELECT string_agg(to_char(h."Inicio", 'Dy HH24:MI') || '-' || to_char(h."Fim", 'HH24:MI') || CASE WHEN h."PodeJogar" THEN ' pode' ELSE ' nao' END, '; ')
          FROM "HorarioDaDupla" h WHERE h."DuplaId" = d."Id") AS horarios_do_organizador
FROM dom JOIN "Dupla" d ON d."Id" = dom.dupla
LEFT JOIN "Jogador" j1 ON j1."Id" = d."Jogador1Id" LEFT JOIN "Jogador" j2 ON j2."Id" = d."Jogador2Id"
ORDER BY dom.hora, dom.partida;
