-- por quê: Felipe, 09/12/2026 — "temos q analisar nosso ranking, pro ano que vem será muito
-- importante [...] ele está funcionando bem? faça uma boa análise". Só agregados e nomes.

-- 1) Quem tem número, e quantos já saíram da calibração (10 jogos).
SELECT COUNT(*) AS com_pdz,
       COUNT(*) FILTER (WHERE "JogosDePadelimetro" >= 10) AS fora_da_calibracao,
       COUNT(*) FILTER (WHERE "JogosDePadelimetro" < 5) AS menos_de_5_jogos,
       ROUND(AVG("Padelimetro")) AS media, MIN("Padelimetro") AS minimo, MAX("Padelimetro") AS maximo,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY "JogosDePadelimetro") AS mediana_de_jogos
FROM "Jogador" WHERE "Padelimetro" IS NOT NULL;

-- 2) Distribuição de jogos por jogador.
SELECT CASE WHEN "JogosDePadelimetro" < 3 THEN '0-2' WHEN "JogosDePadelimetro" < 5 THEN '3-4'
            WHEN "JogosDePadelimetro" < 10 THEN '5-9' WHEN "JogosDePadelimetro" < 20 THEN '10-19' ELSE '20+' END AS jogos,
       COUNT(*) AS jogadores
FROM "Jogador" WHERE "Padelimetro" IS NOT NULL GROUP BY 1 ORDER BY MIN("JogosDePadelimetro");

-- 3) PDZ de hoje pela categoria do ÚLTIMO jogo de cada um (separa as categorias?).
WITH ultimo AS (
  SELECT DISTINCT ON (h."JogadorId") h."JogadorId", c."Nome" AS categoria
  FROM "HistoricoDePadelimetro" h JOIN "Categoria" c ON c."Id" = h."CategoriaId"
  WHERE h."PartidaId" IS NOT NULL ORDER BY h."JogadorId", h."CriadoEm" DESC, h."Id" DESC)
SELECT u.categoria, COUNT(*) AS jogadores,
       MIN(j."Padelimetro") AS min, percentile_cont(0.25) WITHIN GROUP (ORDER BY j."Padelimetro") AS p25,
       percentile_cont(0.5) WITHIN GROUP (ORDER BY j."Padelimetro") AS mediana,
       percentile_cont(0.75) WITHIN GROUP (ORDER BY j."Padelimetro") AS p75, MAX(j."Padelimetro") AS max,
       ROUND(AVG(j."JogosDePadelimetro"), 1) AS jogos_medio
FROM ultimo u JOIN "Jogador" j ON j."Id" = u."JogadorId"
GROUP BY u.categoria HAVING COUNT(*) >= 4 ORDER BY mediana DESC;

-- 4) O número prevê o jogo? Média ANTES do jogo de quem venceu × de quem perdeu, por diferença.
WITH lados AS (
  SELECT h."PartidaId", (h."Delta" > 0) AS venceu, AVG(h."NivelAntes") AS media
  FROM "HistoricoDePadelimetro" h WHERE h."PartidaId" IS NOT NULL AND h."Delta" <> 0
  GROUP BY h."PartidaId", (h."Delta" > 0)),
jogos AS (
  SELECT v."PartidaId", v.media - p.media AS dif
  FROM lados v JOIN lados p ON p."PartidaId" = v."PartidaId" AND v.venceu AND NOT p.venceu)
SELECT CASE WHEN abs(dif) < 25 THEN '0-24' WHEN abs(dif) < 50 THEN '25-49' WHEN abs(dif) < 100 THEN '50-99'
            WHEN abs(dif) < 150 THEN '100-149' ELSE '150+' END AS diferenca,
       COUNT(*) AS jogos,
       ROUND(COUNT(*) FILTER (WHERE dif > 0)::numeric / COUNT(*) / 0.01, 1) AS favorito_venceu_pct,
       ROUND(AVG(1 / (1 + power(10, -abs(dif) / 400.0)))::numeric / 0.01, 1) AS elo_esperava_pct
FROM jogos WHERE dif <> 0 GROUP BY 1 ORDER BY MIN(abs(dif));

-- 5) Onde o número veio: entrada, jogos e campanha (inflação).
SELECT CASE WHEN h."PartidaId" IS NOT NULL THEN 'jogos' WHEN h."Motivo" LIKE 'Entrou%' THEN 'entrada'
            ELSE 'campanha' END AS origem,
       COUNT(*) AS linhas, SUM(h."Delta") AS soma_delta, ROUND(AVG(h."Delta"), 2) AS media_delta
FROM "HistoricoDePadelimetro" h GROUP BY 1 ORDER BY 1;

-- 6) Jogos que moveram o número, por mês, e torneios.
SELECT to_char(p."HorarioFimReal", 'YYYY-MM') AS mes, COUNT(DISTINCT h."PartidaId") AS jogos,
       COUNT(DISTINCT p."TorneioId") AS torneios, COUNT(DISTINCT h."JogadorId") AS jogadores
FROM "HistoricoDePadelimetro" h JOIN "Partida" p ON p."Id" = h."PartidaId"
GROUP BY 1 ORDER BY 1;

-- 7) O topo do ranking: os 30 primeiros com jogos e última categoria.
WITH ultimo AS (
  SELECT DISTINCT ON (h."JogadorId") h."JogadorId", c."Nome" AS categoria
  FROM "HistoricoDePadelimetro" h JOIN "Categoria" c ON c."Id" = h."CategoriaId"
  WHERE h."PartidaId" IS NOT NULL ORDER BY h."JogadorId", h."CriadoEm" DESC, h."Id" DESC)
SELECT j."Nome", j."Padelimetro", j."JogosDePadelimetro", u.categoria
FROM "Jogador" j LEFT JOIN ultimo u ON u."JogadorId" = j."Id"
WHERE j."Padelimetro" IS NOT NULL ORDER BY j."Padelimetro" DESC LIMIT 30;

-- 8) Torneios e clubes que alimentam o número (concentração).
SELECT t."Nome", COUNT(DISTINCT h."PartidaId") AS jogos, COUNT(DISTINCT h."JogadorId") AS jogadores
FROM "HistoricoDePadelimetro" h JOIN "Partida" p ON p."Id" = h."PartidaId" JOIN "Torneio" t ON t."Id" = p."TorneioId"
GROUP BY t."Nome" ORDER BY jogos DESC;
