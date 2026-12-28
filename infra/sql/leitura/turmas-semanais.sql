-- As ações do card da turma (concluir, cancelar, apagar, editar, dar baixa) filtravam só pela
-- turma, que é a MESMA em todas as semanas: uma ação de hoje valia pra série inteira.
-- Quanto disso já aconteceu? O log é público: só contagem, sem nome e sem valor.

\echo '== 1. Turmas (alunos cobrados à parte) e quantas têm mais de uma data'
WITH t AS (
  SELECT "TurmaId" AS turma, count(DISTINCT "DataHora") AS datas, count(*) AS linhas,
         max("DataHora") AS ultima
  FROM "Aula" WHERE "TurmaId" IS NOT NULL GROUP BY 1
)
SELECT count(*) AS turmas, count(*) FILTER (WHERE datas > 1) AS com_varias_datas,
       count(*) FILTER (WHERE datas > 1 AND ultima > now()::timestamp) AS semanais_com_aula_futura,
       coalesce(max(datas), 0) AS mais_datas_numa_turma
FROM t;

\echo '== 2. Marcas do defeito nas turmas de várias datas'
WITH t AS (
  SELECT "TurmaId" AS turma FROM "Aula" WHERE "TurmaId" IS NOT NULL
  GROUP BY 1 HAVING count(DISTINCT "DataHora") > 1
), a AS (SELECT x."Status", x."DataHora", x."PagaEm" FROM "Aula" x JOIN t ON t.turma = x."TurmaId")
SELECT count(*) FILTER (WHERE "Status" = 'Realizada' AND "DataHora" > now()::timestamp) AS dadas_no_futuro,
       count(*) FILTER (WHERE "PagaEm" IS NOT NULL AND "DataHora" > now()::timestamp) AS recebidas_no_futuro,
       count(*) FILTER (WHERE "PagaEm" IS NOT NULL) AS recebidas,
       count(*) FILTER (WHERE "Status" = 'Cancelada') AS canceladas,
       count(*) FILTER (WHERE "Status" = 'Cancelada' AND "DataHora" > now()::timestamp) AS canceladas_no_futuro
FROM a;

\echo '== 3. Mesmo instante de baixa ou de cancelamento em mais de uma data da turma'
SELECT 'baixa' AS o_que, count(*) AS vezes FROM (
  SELECT 1 FROM "Aula" WHERE "TurmaId" IS NOT NULL AND "PagaEm" IS NOT NULL
  GROUP BY "TurmaId", "PagaEm" HAVING count(DISTINCT "DataHora") > 1) b
UNION ALL
SELECT 'cancelamento', count(*) FROM (
  SELECT 1 FROM "Aula" WHERE "TurmaId" IS NOT NULL AND "CanceladaEm" IS NOT NULL
  GROUP BY "TurmaId", date_trunc('second', "CanceladaEm") HAVING count(DISTINCT "DataHora") > 1) c
UNION ALL
SELECT 'mesmo aluno duas vezes no mesmo horario', count(*) FROM (
  SELECT 1 FROM "Aula" WHERE "TurmaId" IS NOT NULL
  GROUP BY "TurmaId", "DataHora", coalesce("AlunoId"::text, "NomeAlunoAvulso") HAVING count(*) > 1) d;

\echo '== 4. Aula fixa sem prazo e Google Agenda'
WITH s AS (
  SELECT "RecorrenciaId" AS serie, bool_or("GoogleEventId" IS NOT NULL) AS no_google,
         count(*) FILTER (WHERE "DataHora" > now()::timestamp AND "Status" = 'Confirmada' AND "GoogleEventId" IS NULL) AS futuras_fora
  FROM "Aula" WHERE "RecorrenciaId" IS NOT NULL AND "RecorrenciaSemFim" GROUP BY 1
)
SELECT count(*) AS series_sem_prazo, count(*) FILTER (WHERE no_google) AS no_google,
       count(*) FILTER (WHERE no_google AND futuras_fora > 0) AS no_google_com_aula_fora,
       coalesce(sum(futuras_fora) FILTER (WHERE no_google), 0) AS aulas_fora
FROM s;

\echo '== 5. Data cancelada que voltou: mesma serie, mesmo horario, uma cancelada e outra de pe'
SELECT count(*) AS vezes FROM (
  SELECT 1 FROM "Aula" WHERE "RecorrenciaId" IS NOT NULL
  GROUP BY "RecorrenciaId", "DataHora"
  HAVING count(*) FILTER (WHERE "Status" = 'Cancelada') > 0
     AND count(*) FILTER (WHERE "Status" IN ('Pendente', 'Confirmada', 'Realizada')) > 0) x;
