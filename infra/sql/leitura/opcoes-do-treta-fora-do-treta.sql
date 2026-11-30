-- 30/11/2026: categorias de torneio comum (não Treta) que ficaram com alguma opção do Treta gravada
-- enquanto as opções apareciam em todo torneio (corrigido no #490). Vazio = nenhum torneio afetado.
-- A regra de Treta é a de TrocaDoTipoDoTorneio.EhTreta; aqui sem o "DTN ligado", que é justamente
-- o que se procura.
SELECT t."Id" AS torneio, t."Nome" AS torneio_nome, t."Status", c."Id" AS categoria, c."Nome" AS categoria_nome,
       c."DuplasNoDtnPorGrupo", c."ParDaFinalissimaId", c."QuantidadeGrupos", c."CruzamentoDoMataMata"
FROM "Categoria" c
JOIN "Torneio" t ON t."Id" = c."TorneioId"
WHERE c."PapelDaChave" IS NULL
  AND NOT (t."ForaDoRanking" AND t."TieBreakNaPenultima")
  AND NOT EXISTS (SELECT 1 FROM "Categoria" x WHERE x."TorneioId" = t."Id" AND x."PapelDaChave" IS NOT NULL)
  AND (c."DuplasNoDtnPorGrupo" > 0 OR c."ParDaFinalissimaId" IS NOT NULL
       OR c."QuantidadeGrupos" IS NOT NULL OR c."CruzamentoDoMataMata" = 'campanha')
ORDER BY t."Id", c."Id";
