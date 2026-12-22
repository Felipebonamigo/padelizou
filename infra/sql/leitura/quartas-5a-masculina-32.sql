-- por quê: Felipe, 05/12/2026 — a Mila (Er) apontou que no grupo de Leonardo/Vicente, Jonas/Fabiano
-- e Gilberto/Maickel quem passou em 2º deveria ser Jonas/Fabiano (confronto direto). Antes de trocar
-- a dupla no mata-mata, ver o jogo, as duplas, os palpites e as reações dele.
SELECT c."Id" AS categoria, c."Nome", c."ClassificadosPorGrupo", c."CruzamentoDoMataMata"
FROM "Categoria" c WHERE c."TorneioId" = 32 AND c."Nome" = '5ª Categoria Masculina';

SELECT d."Id", d."Grupo", d."GrupoTorneioId", j1."Nome" AS j1, j2."Nome" AS j2
FROM "Dupla" d JOIN "Categoria" c ON c."Id" = d."CategoriaId"
LEFT JOIN "Jogador" j1 ON j1."Id" = d."Jogador1Id" LEFT JOIN "Jogador" j2 ON j2."Id" = d."Jogador2Id"
WHERE c."TorneioId" = 32 AND c."Nome" = '5ª Categoria Masculina' ORDER BY d."Grupo", d."Id";

SELECT p."Id", p."Codigo", p."Fase", p."NumeroNaFase", p."Status", to_char(p."HorarioPrevisto", 'DD/MM HH24:MI') AS hora,
       p."NomeQuadra", p."Dupla1Id", p."Dupla2Id", p."GamesDupla1", p."GamesDupla2", p."VencedorId"
FROM "Partida" p JOIN "Categoria" c ON c."Id" = p."CategoriaId"
WHERE c."TorneioId" = 32 AND c."Nome" = '5ª Categoria Masculina'
ORDER BY p."Fase", p."Id";

SELECT v."PartidaId", v."DuplaEscolhidaId", COUNT(*) AS palpites
FROM "PalpitePartida" v JOIN "Partida" p ON p."Id" = v."PartidaId" JOIN "Categoria" c ON c."Id" = p."CategoriaId"
WHERE c."TorneioId" = 32 AND c."Nome" = '5ª Categoria Masculina' AND p."Fase" NOT LIKE 'Grupo%'
GROUP BY v."PartidaId", v."DuplaEscolhidaId" ORDER BY v."PartidaId";
