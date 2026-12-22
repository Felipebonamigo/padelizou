-- por quê: Felipe, 02/12/2026, print da 3ª Etapa EPT (torneio 32): sábado para às 21:20 com só
-- duas finais e o resto cai no domingo. Ver a janela do torneio, as quadras, as categorias e a grade.
SELECT "Id", "Nome", "DataInicio", "DataFim", "HoraInicioDoDia", "HoraInicioDiasSeguintes",
       "HoraFimDoDia", "HorariosPorDia", "QuantidadeQuadras", "SemHorarioPrevisto"
FROM "Torneio" WHERE "Id" = 32;

SELECT "Id", "Nome", "ClubeId", "DisponivelDe", "DisponivelAte" FROM "Quadra" WHERE "TorneioId" = 32 ORDER BY "Id";

SELECT c."Id", c."Nome", c."ClubeId", c."EliminatoriaNoSabadoANoite", c."PodeJogarNaSedeExtra",
       c."HorariosPreferidos", c."TodosContraTodos", c."QuantidadeGrupos",
       (SELECT COUNT(*) FROM "Dupla" d WHERE d."CategoriaId" = c."Id") AS duplas
FROM "Categoria" c WHERE c."TorneioId" = 32 ORDER BY c."Id";

SELECT to_char(p."HorarioPrevisto", 'Dy DD/MM HH24:MI') AS hora, c."Nome" AS categoria, p."Fase",
       p."NomeQuadra", p."ClubeId", p."Status"
FROM "Partida" p JOIN "Categoria" c ON c."Id" = p."CategoriaId"
WHERE p."TorneioId" = 32 ORDER BY p."HorarioPrevisto", c."Nome";

-- reservas da prévia (mata-mata previsto) e a ocupação por horário
SELECT to_char(r."Horario", 'Dy DD/MM HH24:MI') AS hora, c."Nome" AS categoria, r."Fase", r."Numero", r."NomeQuadra"
FROM "ReservaDeHorario" r JOIN "Categoria" c ON c."Id" = r."CategoriaId"
WHERE c."TorneioId" = 32 ORDER BY r."Horario", c."Nome";
