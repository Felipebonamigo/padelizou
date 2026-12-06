-- por quê: Felipe, 06/12/2026 — no jogo 1213 (Quartas 2 da 5ª masculina, torneio 32) a dupla 1256
-- (Gilberto/Maickel) foi trocada pela 1112 (Jonas/Fabiano) por escrita/2026-12-05-quartas-5a-masculina-32.sql.
-- Entre a leitura e a troca, entrou 1 palpite na 1256, que não joga mais esse jogo: ele contaria como
-- erro no ranking de palpiteiros sem a pessoa ter tido como acertar. Apagado, a pessoa vota de novo.
DO $$
DECLARE apagados int;
BEGIN
  DELETE FROM "PalpitePartida"
   WHERE "PartidaId" = 1213 AND "DuplaEscolhidaId" = 1256
     AND EXISTS (SELECT 1 FROM "Partida" p WHERE p."Id" = 1213 AND p."Status" = 'Agendada'
                 AND p."Dupla1Id" = 1117 AND p."Dupla2Id" = 1112);
  GET DIAGNOSTICS apagados = ROW_COUNT;
  IF apagados <> 1 THEN
    RAISE EXCEPTION 'esperava apagar 1 palpite e apaguei %', apagados;
  END IF;
END $$;

SELECT v."PartidaId", v."DuplaEscolhidaId", COUNT(*) AS palpites
FROM "PalpitePartida" v WHERE v."PartidaId" = 1213 GROUP BY v."PartidaId", v."DuplaEscolhidaId";
