-- por quê: Felipe, 02/12/2026: "ajuste então com o que está publicado" — antes de refazer a grade
-- do torneio 32 com o #516, ver o status (chave publicada trava o Refazer grade) e a grade atual.
SELECT "Id", "Status", "SemHorarioPrevisto" FROM "Torneio" WHERE "Id" = 32;

SELECT to_char(p."HorarioPrevisto", 'Dy DD/MM') AS dia, p."Status", COUNT(p."Id") AS jogos,
       to_char(MAX(p."HorarioPrevisto"), 'HH24:MI') AS ultimo
FROM "Partida" p WHERE p."TorneioId" = 32
GROUP BY 1, 2 ORDER BY 1;

SELECT to_char(r."Horario", 'Dy DD/MM') AS dia, COUNT(r."Horario") AS previstos,
       to_char(MAX(r."Horario"), 'HH24:MI') AS ultimo
FROM "ReservaDeHorario" r JOIN "Categoria" c ON c."Id" = r."CategoriaId"
WHERE c."TorneioId" = 32 GROUP BY 1 ORDER BY 1;
