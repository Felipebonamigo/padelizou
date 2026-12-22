-- por quê: Felipe, 09/12/2026 — continuação da análise do Padelímetro: o PDZ separa as categorias?
-- (o histórico guarda a categoria só na campanha; aqui sai pela partida) e de onde vêm as categorias
-- de DTN/Módulo/Finalíssima que aparecem no filtro do ranking.
WITH ultimo AS (
  SELECT DISTINCT ON (h."JogadorId") h."JogadorId", c."Nome" AS categoria
  FROM "HistoricoDePadelimetro" h JOIN "Partida" p ON p."Id" = h."PartidaId" JOIN "Categoria" c ON c."Id" = p."CategoriaId"
  ORDER BY h."JogadorId", h."CriadoEm" DESC, h."Id" DESC)
SELECT u.categoria, COUNT(*) AS jogadores,
       MIN(j."Padelimetro") AS min, percentile_cont(0.25) WITHIN GROUP (ORDER BY j."Padelimetro") AS p25,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY j."Padelimetro") AS mediana,
       percentile_cont(0.75) WITHIN GROUP (ORDER BY j."Padelimetro") AS p75, MAX(j."Padelimetro") AS max,
       ROUND(AVG(j."JogosDePadelimetro"), 1) AS jogos_medio
FROM ultimo u JOIN "Jogador" j ON j."Id" = u."JogadorId"
GROUP BY u.categoria HAVING COUNT(*) >= 3 ORDER BY mediana DESC;

-- Campanha: quanto entra de bônus e quanto sai de pena.
SELECT h."Motivo", COUNT(*) AS linhas, SUM(h."Delta") AS soma
FROM "HistoricoDePadelimetro" h WHERE h."PartidaId" IS NULL AND h."Motivo" NOT LIKE 'Entrou%'
GROUP BY h."Motivo" ORDER BY linhas DESC;

-- As categorias do Treta: de que torneio, e se ele conta.
SELECT t."Id", t."Nome", t."Status", t."Restrito", t."Formato", c."Nome" AS categoria, c."PapelDaChave", c."DuplasNoDtnPorGrupo", c."ForaDoRanking"
FROM "Categoria" c JOIN "Torneio" t ON t."Id" = c."TorneioId"
WHERE c."Nome" LIKE '%DTN%' OR c."Nome" LIKE '%Módulo%' OR c."Nome" LIKE '%Finalíssima%' ORDER BY t."Id", c."Id";
