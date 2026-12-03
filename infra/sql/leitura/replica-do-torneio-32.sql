-- por quê: Felipe, 03/12/2026: no torneio 32 refeito, sábado 20:30 e 21:20 com uma quadra parada
-- e semifinal antes de jogo de grupo. Montar uma réplica EXATA num teste (só ids, flags e horários
-- — nenhum dado pessoal) pra reproduzir e travar a correção.
SELECT "ClubeId", "TempoPrevistoPartidaMinutos", "TempoMataMataMinutos", "TempoSemifinalMinutos",
       "TempoFinalMinutos", "MinutosParaTrocarDeClube", "EvitarDoisJogosNaSedeExtra", "TamanhoGrupo",
       "ClassificadosPorGrupo", "Formato"
FROM "Torneio" WHERE "Id" = 32;

SELECT c."Id", c."ClassificadosPorGrupo", c."PassamPorGrupo", c."ChaveDireta", c."CruzamentoDoMataMata"
FROM "Categoria" c WHERE c."TorneioId" = 32 ORDER BY c."Id";

SELECT d."Id", d."CategoriaId", d."ImpedimentoSextaNoite", d."ImpedimentoSabadoManha",
       d."ImpedimentoSabadoTarde", d."ConcentrarJogosEm"
FROM "Dupla" d JOIN "Categoria" c ON c."Id" = d."CategoriaId"
WHERE c."TorneioId" = 32 ORDER BY d."Id";

SELECT h."DuplaId", h."PodeJogar", h."Inicio", h."Fim"
FROM "HorarioDaDupla" h JOIN "Dupla" d ON d."Id" = h."DuplaId" JOIN "Categoria" c ON c."Id" = d."CategoriaId"
WHERE c."TorneioId" = 32 ORDER BY h."DuplaId", h."Inicio";

SELECT p."Id", p."CategoriaId", p."Fase", p."Dupla1Id", p."Dupla2Id"
FROM "Partida" p WHERE p."TorneioId" = 32 ORDER BY p."Id";
