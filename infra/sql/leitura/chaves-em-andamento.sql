-- A varredura da chave passou a completar também a abertura que nasceu pela metade. Antes de publicar:
-- ela criaria jogo em algum torneio antigo que ficou aberto? Só contagem e ids.

\echo '== 1. Torneios que a varredura olha, por situacao'
SELECT "Status", count(*) AS torneios, min("DataInicio")::date AS mais_antigo, max("DataInicio")::date AS mais_novo
FROM "Torneio"
WHERE "Status" NOT IN ('Chaves em Aprovação', 'Finalizado', 'Inscrições Abertas') AND "Status" NOT LIKE 'Cancelado%'
GROUP BY 1 ORDER BY 1;

\echo '== 2. Categorias com os grupos fechados e menos jogos de mata-mata do que o desenho pede'
WITH c AS (
  SELECT c."Id", c."TorneioId", c."TodosContraTodos", c."CruzamentoDoMataMata" AS d
  FROM "Categoria" c JOIN "Torneio" t ON t."Id" = c."TorneioId"
  WHERE t."Status" NOT IN ('Chaves em Aprovação', 'Finalizado', 'Inscrições Abertas') AND t."Status" NOT LIKE 'Cancelado%'
), j AS (
  SELECT "CategoriaId",
         count(*) FILTER (WHERE "Fase" LIKE 'Grupo %' OR "Fase" = 'Fase de Grupos') AS de_grupo,
         count(*) FILTER (WHERE ("Fase" LIKE 'Grupo %' OR "Fase" = 'Fase de Grupos') AND "Status" <> 'Finalizada') AS por_jogar,
         count(*) FILTER (WHERE "Fase" NOT LIKE 'Grupo %' AND "Fase" <> 'Fase de Grupos') AS mata_mata
  FROM "Partida" GROUP BY 1
)
SELECT c."TorneioId", c."Id" AS categoria, j.de_grupo, j.mata_mata,
       length(coalesce(c.d, '')) - length(replace(coalesce(c.d, ''), '×', '')) AS jogos_da_abertura
FROM c JOIN j ON j."CategoriaId" = c."Id"
WHERE NOT c."TodosContraTodos" AND j.de_grupo > 0 AND j.por_jogar = 0
  AND j.mata_mata < greatest(1, length(coalesce(c.d, '')) - length(replace(coalesce(c.d, ''), '×', '')))
ORDER BY 1, 2;

\echo '== 3. Desenhos gravados: quantos nao fecham, e quantos tem 2 ou mais passando direto'
WITH d AS (
  SELECT t."Status" <> 'Finalizado' AS aberto, c."CruzamentoDoMataMata" AS d
  FROM "Categoria" c JOIN "Torneio" t ON t."Id" = c."TorneioId" WHERE c."CruzamentoDoMataMata" LIKE '%×%'
), n AS (
  SELECT aberto, length(d) - length(replace(d, '×', '')) AS jogos,
         CASE WHEN d LIKE '%bye:%' THEN 1 + length(split_part(d, 'bye:', 2)) - length(replace(split_part(d, 'bye:', 2), ',', '')) ELSE 0 END AS folgas
  FROM d
)
SELECT aberto, count(*) AS desenhos,
       count(*) FILTER (WHERE (jogos + folgas)*2 <> power(2, ceil(log(2, (2*jogos + folgas)::numeric)))) AS nao_fecham,
       count(*) FILTER (WHERE folgas >= 2) AS com_duas_folgas_ou_mais
FROM n GROUP BY 1 ORDER BY 1;
