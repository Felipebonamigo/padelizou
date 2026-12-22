-- por quê: conferir, depois do deploy do build-1816 (01/12/2026), que a migration
-- CategoriaComRegraPropria entrou e que as categorias existentes ficaram como estavam
-- (nenhuma com regra própria ligada).
SELECT "MigrationId" FROM "__EFMigrationsHistory" WHERE "MigrationId" LIKE '%CategoriaComRegraPropria';

SELECT column_name, data_type, is_nullable
FROM information_schema.columns
WHERE table_name = 'Categoria'
  AND column_name IN ('ForaDoRanking', 'TodosContraTodos', 'HorariosPreferidos',
                      'GamesGruposProprio', 'GamesMataMataProprio', 'GamesFinalProprio')
ORDER BY column_name;

SELECT COUNT(*) AS categorias,
       COUNT(*) FILTER (WHERE "ForaDoRanking") AS fora_do_ranking,
       COUNT(*) FILTER (WHERE "TodosContraTodos") AS todos_contra_todos,
       COUNT(*) FILTER (WHERE "GamesGruposProprio" IS NOT NULL OR "GamesMataMataProprio" IS NOT NULL
                          OR "GamesFinalProprio" IS NOT NULL) AS com_pontuacao_propria,
       COUNT(*) FILTER (WHERE "HorariosPreferidos" IS NOT NULL) AS com_horario_preferido
FROM "Categoria";
